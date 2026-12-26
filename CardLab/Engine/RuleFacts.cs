namespace CardLab;

internal sealed partial class Referee
{
    // Actor-only annotations. These do not run actions, sample cards, choose
    // targets, or affect replay hashes. An absent field is NOT a negative.
    Dictionary<string,object>? RuleFacts(Choice[] legal)
    {
        if(s.Actor<0 || s.Phase is not ("main" or "effect" or "trigger" or "counter"))return null;
        Dictionary<string,object>? all=null;
        foreach(var m in legal){
            Card c;
            Timing timing;
            switch(m.Kind){
            case "activate":
                c=pool[Unit(m.Source).Id];timing=Timing.Main;break;
            case "play":case "replace":case "deploy":case "deployPermanent":
                if(m.Hand<0)continue;
                c=pool[Mine.Hand[m.Hand]];
                timing=c.Kind==CardKind.Event?Timing.Main:Timing.Played;break;
            case "trigger":
                c=pool[s.RevealedToOwner!];
                timing=At(c,Timing.Trigger)?.Plan?.Steps[0].Op==Operation.PlaySelf?Timing.Played:Timing.Trigger;
                break;
            case "counterEvent":
                c=pool[Mine.Hand[m.Hand]];timing=Timing.Counter;break;
            default:continue;
            }
            var a=At(c,timing);
            if(a==null)continue;
            var projection=new State{Turn=s.Turn,Actor=s.Actor,Owner=s.Owner,Next=s.Next,Fight=s.Fight,
                Sides=[s.Sides[0].ForRules(s.Actor==0),s.Sides[1].ForRules(s.Actor==1)]};
            var forecast=new Referee(pool,projection);
            var carrier=m.Kind=="deploy" ? s.Flow?.Effect??s.Queue.FirstOrDefault(q=>q.Uid==m.Source) : null;
            (all??=[])[m.Key]=forecast.BeforeEffect(m,c,a,carrier,s.Flow?.Index??0);
        }
        return all;
    }

    // Only called on the isolated public projection above. Apply the known
    // payment and placement before asking the same predicates as the referee.
    Dictionary<string,object> BeforeEffect(Choice m,Card card,Ability a,Pending? carrier,int step)
    {
        int seat=s.Actor;
        var me=Mine;
        me.Active-=m.Cost;me.Rested+=m.Cost;
        if(m.Hand>=0){
            if(m.Kind=="activate"){me.Trash.Add(me.Hand[m.Hand]);me.HandTrashed=true;}
            me.Hand.RemoveAt(m.Hand);
        }
        var fact=new Dictionary<string,object>();
        int uid=m.Source;
        bool gate,unknown=false;
        bool stableField=true;
        if(a.When==Timing.Played){
            if(m.Target>=0 && m.Kind is "replace" or "deploy" or "deployPermanent" or "trigger")
                Remove(seat,m.Target,false);
            var steps=carrier?.Ability.Plan?.Steps;
            var entered=new Piece(s.Next++,card.Id,s.Turn){Rested=steps?[step].RestedEntry==true};
            uid=entered.Uid;
            if(card.Kind==CardKind.Stage){
                if(me.Stage!=null)me.Trash.Add(me.Stage.Id);
                me.Stage=entered;
            }else me.Board.Add(entered);
            UpdateSilence(me);
            if(card.Kind==CardKind.Character && ActiveText(me.Leader)?.CharactersEnterRested==true)
                entered.Rested=true;
            gate=CanQueue(seat,entered,a);
            // The parent effect finishes before this unit resolves its own
            // On Play. Account for an immediate lock without advancing the
            // game or assuming how other intervening choices will be made.
            if(steps!=null && step+1<steps.Length){
                if(step+2==steps.Length && steps[step+1].Op==Operation.LockHandDeploy){
                    if(!Unmet(carrier!,step+1))me.HandDeployLocked=true;
                }else if(gate){
                    fact["payDon"]=m.Cost;
                    fact["uncertain"]=true;
                    return fact;
                }
            }
        }else{
            if(m.Kind!="activate")me.Trash.Add(card.Id);
            gate=Gate(seat,a);
        }
        var pending=new Pending(seat,uid,card.Id,a);
        bool optional=a.Optional;
        int pay=m.Cost,discard=m.Kind=="activate" && m.Hand>=0?1:0;
        int draw=0,returned=0;
        void Board(Filter? filter,int required){
            int count=me.Board.Count(u=>OnBoard(u,seat,filter));
            fact["matchingBoard"]=count;
            fact["requiredBoard"]=required;
            fact["missingBoard"]=Math.Max(0,required-count);
        }
        if(a.Plan is not {} plan){
            if(gate && a.Op==Operation.Draw){draw=a.Amount;unknown=true;}
            if(gate && a.Aim is Aim.EnemyUnit or Aim.Ally){
                var targets=Targets(seat,a,uid).Where(x=>x>=0).ToArray();
                fact["eligibleTargets"]=targets;fact["targets"]=targets.Length;
            }
        }else{
            if(plan.MinBoard is int minimum)Board(plan.BoardFilter,minimum);
            if(plan.Alternative!=null){
                // A mode has not been chosen. Do not present either mode's
                // targets, fees or consequences as a single unconditional fact.
                optional=unknown=true;
            }else{
                bool first=gate && !Unmet(pending,0);
                optional|=plan.Once==true;
                bool knownHand=true;
                for(int index=0;index<plan.Steps.Length;index++){
                    var ins=plan.Steps[index];
                    optional|=ins.OptionalTarget==true;
                    if(ins.Op==Operation.SendBottom && ins.Aim==Aim.Self && ins.MaxMatchingBoard is int limit){
                        if(stableField && gate && a.When==Timing.Played){
                            Board(ins.BoardFilter,limit+1);
                            fact["selfBottom"]=!Unmet(pending,index);
                        }else unknown=true;
                    }
                    if(index==0 && ins.MinBoard is int floor)Board(ins.BoardFilter,floor);
                    if(!gate || (!first && index==0 && ins.ContinueIfUnmet!=true)){
                        if(plan.Steps.Any(i=>i.Op==Operation.SendBottom && i.Aim==Aim.Self))
                            fact["selfBottom"]=false;
                        break;
                    }
                    if(!first && index==0)continue;
                    if(index>0 && !stableField)unknown=true;
                    pay+=ins.Pay??0;
                    switch(ins.Op){
                    case Operation.Draw:
                        draw+=ins.Count;knownHand=false;unknown=true;break;
                    case Operation.Discard:case Operation.DiscardCost:
                        discard+=ins.Count;knownHand=false;unknown=true;
                        optional|=ins.Op==Operation.DiscardCost;
                        break;
                    case Operation.PayDon:
                        pay+=ins.Count;optional=true;break;
                    case Operation.ReturnDonCost:
                        returned+=ins.Count;optional=true;stableField=false;break;
                    case Operation.OppTrashLife:case Operation.OppLifeBottom:
                        // The effect removes a Life card, not an instance of
                        // damage. It cannot deal a final hit into zero Life.
                        if(index==0 || index==1 && plan.Steps[0] is {Op:Operation.ReturnDonCost,Where:null} &&
                           ins.MinDon==null && ins.MaxDon==null && ins.MinTotalAttached==null){
                            fact["removeLife"]=Unmet(pending,index)?0:Math.Min(1,s.Sides[1-seat].Life.Count);
                            fact["lethal"]=false;
                        }else unknown=true;
                        optional|=ins.Op==Operation.OppLifeBottom;
                        break;
                    case Operation.LockHandDeploy:fact["lockHandDeploy"]=true;break;
                    case Operation.Deploy:case Operation.DeployPermanent:
                        optional=true;
                        if(stableField && !fact.ContainsKey("eligibleHand") &&
                            ins.RevealedOnly!=true && ins.DifferentColor!=true){
                            int[] slots=DeploymentSlots(m.Hand,plan.Steps,index);
                            fact["deployLocked"]=me.HandDeployLocked;
                            fact["eligibleHand"]=slots;
                            fact["deployable"]=slots.Length;
                        }else unknown=true;
                        unknown|=!knownHand;
                        stableField=false;
                        break;
                    default:
                        if(ins.Aim is Aim.EnemyUnit or Aim.EnemyField or Aim.Ally or Aim.Leader or Aim.OwnField or Aim.BothCharacters
                            && stableField && !fact.ContainsKey("targets") && ins.ExcludePrior!=true &&
                            ins.MaxTotalCost==null && ins.MaxTotalPower==null){
                            int[] targets=Eligible(seat,ins,card.Id).Where(u=>ins.NotSelf!=true || u.Uid!=uid)
                                .Select(u=>u.Uid).ToArray();
                            fact["targets"]=targets.Length;
                            // A hypothetical newly entered unit has no visible
                            // UID yet. Keep it in the count but not the list.
                            fact["eligibleTargets"]=a.When==Timing.Played?targets.Where(id=>id!=uid).ToArray():targets;
                            optional|=!ins.All && ins.Mandatory!=true;
                        }
                        // Sending an opponent's character to the deck cannot
                        // change our board count. A rival cost aura on their
                        // turn may, however, change our qualifying costs.
                        stableField&=ins.Op==Operation.SendBottom && ins.Aim==Aim.EnemyUnit &&
                            (seat==s.Owner || !s.Sides[s.Owner].Units().Any(u=>pool[u.Id].Modifiers?.RivalCharacterCost!=null));
                        unknown|=ins.Op!=Operation.SendBottom;
                        break;
                    }
                }
                gate=first;
            }
        }
        fact["gate"]=gate;
        fact["payDon"]=pay;
        if(returned>0)fact["returnDon"]=returned;
        if(discard>0)fact["discard"]=discard;
        if(draw>0)fact["draw"]=me.OwnEffectDrawLocked?0:Math.Min(draw,me.Draw.Count);
        fact["optional"]=optional;
        fact["uncertain"]=unknown;
        return fact;
    }

    // The indices refer to the original hand, not to a future hand after a
    // draw. Keep a candidate only if another slot can pay an earlier cost.
    int[] DeploymentSlots(int spent,Instruction[] steps,int index)
    {
        var deploy=steps[index];
        var slots=new List<int>();
        for(int i=0;i<Mine.Hand.Count;i++){
            var c=pool[Mine.Hand[i]];
            if(!HandDeployment(c,deploy) ||
                HandCost(c,s.Actor,false)>deploy.MaxTotalCost)continue;
            bool possible=true;
            for(int k=0;k<index;k++){
                if(steps[k].Op==Operation.Draw)break;
                if(steps[k].Op is not (Operation.DiscardCost or Operation.Discard))continue;
                int n=0;
                for(int j=0;j<Mine.Hand.Count;j++){
                    if(i==j)continue;
                    var other=pool[Mine.Hand[j]];
                    if(Effects.Matches(other,null,steps[k].Where,other.Power))n++;
                }
                if(n<steps[k].Count && steps[k].StageAlternative==null){possible=false;break;}
            }
            if(possible)slots.Add(i+(spent>=0 && i>=spent?1:0));
        }
        return slots.ToArray();
    }
}
