namespace CardLab;

internal sealed partial class Referee(Dictionary<string,Card> cards,State state)
{
    readonly State s=state;
    readonly Dictionary<string,Card> pool=cards;
    Side Mine=>s.Sides[s.Actor];
    Piece Unit(int uid)=>s.Sides[0].Field().Concat(s.Sides[1].Field()).First(x=>x.Uid==uid);
    int Power(Piece u,int owner)=>BasePower(u)+u.ThroughPower+u.UntilOwnEnd+u.TurnPower+u.CombatPower+AuraPower(u,owner)+Passive(u,owner)+(s.Owner==owner?1000*u.Attached:0)
        +(s.Fight?.To==u.Uid?s.Fight.Boost:0);
    static Ability? At(Card c,Timing when)=>c.Abilities?.FirstOrDefault(a=>a.When==when);
    bool Enabled(int seat,Ability a,int attached=0)=>attached>=a.MinAttached &&
        s.Sides[seat].Hand.Count<=a.MaxHand && Gate(seat,a) && (s.Sides[seat].Active>=a.DonCost ||
            a.Plan?.AllowDiscardInstead==true && s.Sides[seat].Hand.Count>0);
    // Field activations can reserve a DON payment for the first effect window.
    // Check affordability here, but keep the physical DON selection in that window.
    // An alternative mode can be cheaper. Events and queued effects are separate.
    static bool CanStartFieldEffect(EffectPlan? plan,int activeAfterCost)
    {
        if(plan?.Steps[0] is not {Op:Operation.PayDon} fee || activeAfterCost>=fee.Count)return true;
        return plan.Alternative is {} other && (other[0].Op!=Operation.PayDon || activeAfterCost>=other[0].Count);
    }
    IEnumerable<int> Targets(int seat,Ability a,int uid)
    {
        switch(a.Aim){
            case Aim.None:yield return -1;break;
            case Aim.Self:yield return uid;break;
            case Aim.Defender:yield return s.Fight!.To;break;
            case Aim.Ally:
                foreach(var u in s.Sides[seat].Units())yield return u.Uid;
                break;
            case Aim.EnemyUnit:
                foreach(var u in s.Sides[1-seat].Board)
                    if(FieldCost(u)<=a.MaxCost && (a.Op!=Operation.Rest||CanRestByRival(u)))yield return u.Uid;
                break;
        }
    }
    string Name(int uid)=>uid<0?"":$"{Unit(uid).Id} #{uid}";
    public Choice[] Legal()=>Legal(false);
    // Only Game.Load may reconstruct an old unpaid activation, and only
    // when it is immediately followed by the forced cancellation.
    internal Choice? UnpaidActivationForReplay(string key)
    {
        if(s.Phase!="main" || !key.StartsWith("activate:",StringComparison.Ordinal))return null;
        var move=Legal(true).FirstOrDefault(m=>m.Key==key && m.Hand<0 && m.Cost==0);
        if(move==null || At(pool[Unit(move.Source).Id],Timing.Main)?.Plan is not
            {Alternative:null,Steps:[{Op:Operation.PayDon} fee,..]} || Mine.Active>=fee.Count)return null;
        return move;
    }
    Choice[] Legal(bool replayUnpaid)
    {
        List<Choice> moves=[];
        void Add(string kind,string text,int src=-1,int hand=-1,int target=-1,int amount=0,int cost=0)
            =>moves.Add(new($"{kind}:{src}:{hand}:{target}:{amount}",kind,text,src,hand,target,amount,cost));
        void EffectActions(string kind,string label,int uid,int slot,Ability a,int fee)
        {
            foreach(int id in Targets(s.Actor,a,uid))
                Add(kind,label+(id<0?"":" → "+Name(id)),uid,slot,id,a.Amount,fee);
        }
        if(s.Winner>=0)return [];
        var me=Mine;
        switch(s.Phase){
        case "mulligan":
            Add("keep","保留起手");Add("mulligan","整手重抽");break;
        case "main":
            Add("end","结束回合");
            for(int h=0;!me.PaidPlayLocked && h<me.Hand.Count;h++){
                var c=pool[me.Hand[h]];
                int fee=HandCost(c,s.Actor);
                if(fee>me.Active || c.Kind==CardKind.Character && PlayRestricted(me,c))continue;
                if(c.Kind==CardKind.Event){
                    if(At(c,Timing.Main) is {} a && Enabled(s.Actor,a) && fee+a.DonCost<=me.Active)
                        EffectActions("play","使用 "+c.Id,-1,h,a,fee+a.DonCost);
                }else if(c.Kind==CardKind.Character && me.Board.Count==5){
                    foreach(var u in me.Board)Add("replace","替换 "+Name(u.Uid)+"，登场 "+c.Id,-1,h,u.Uid,0,fee);
                }else Add("play","登场 "+c.Id,-1,h,-1,0,fee);
            }
            foreach(var u in me.Field()){
                var card=pool[u.Id];
                if(!u.Used && !u.Silenced && At(card,Timing.Main) is {} a && Enabled(s.Actor,a,u.Attached)
                    && (a.Plan?.Steps[0] is not {Op:Operation.RestCost,SourceOnly:true,Count:2} pair || CanRest(u) &&
                        me.Field().Any(ally=>ally!=u && CanRest(ally) && OnBoard(ally,s.Actor,pair.Where)))
                    && (a.Plan?.Steps[0] is not {Op:Operation.ReturnDonCost,Where:{} mustBottom} || me.Board.Any(v=>OnBoard(v,s.Actor,mustBottom)))
                    && !(me.Active<a.Plan?.Steps[0].Pay) && (a.Plan?.Steps[0].Op!=Operation.ReturnDonCost || (a.Plan.Steps[0].ActiveDonOnly==true?me.Active:me.Total)>=a.Plan.Steps[0].Count)
                    && (a.Plan?.EntryTurnOnly!=true || u.Born==s.Turn)
                    && (a.Plan?.Steps[0] is not {Op:Operation.DiscardCost,Where:{} handFilter,StageAlternative:null} discard ||
                        me.Hand.Count(id=>Effects.Matches(pool[id],null,handFilter,pool[id].Power))>=discard.Count)
                    && (a.Plan is not {Once:false,Steps:[{Op:Operation.DiscardCost} payment,..]} || me.Hand.Count>=payment.Count)
                    && (a.Plan?.Steps[0].Op!=Operation.FlipEdgeUp || LifeEdges(me,false).Any())
                    && (a.Plan?.Steps[0].Op!=Operation.ReadyAfterDuel || u.BattledCharacter)
                    && (a.Plan?.Steps[0].Op!=Operation.RivalDonCost || s.Sides[1-s.Actor].Rested>0 && s.Sides[1-s.Actor].Board.Count>0)
                    && (a.Plan?.Steps[0] is not {Op:Operation.FlipLifeCost,Pay:{} flipFee} || me.Active>=flipFee && me.Life.Count>0 && !FaceUp(me,me.Life.Count-1))
                    && (a.Plan?.Steps[0] is not {Op:Operation.ReturnPairCost} returnPair || me.Trash.Any(id=>Effects.Matches(pool[id],null,returnPair.Where,pool[id].Power)))
                    && (a.Plan?.Steps[0] is not {Op:Operation.DetachDonCost} detach || me.Units().Sum(x=>x.Attached)>=detach.Count)
                    && (a.Plan?.Steps[0] is not {Op:Operation.RestCost,SourceOnly:true} || CanRest(u))
                    && (a.Plan?.Steps[0] is not {Op:Operation.RestCost,Where:{} filter} rest ||
                        rest.SourceOnly==true || RestOptions(s.Actor,null).Count(x=>OnBoard(x,s.Actor,filter))>=rest.Count)
                    && (a.Plan?.Steps[0] is not {Op:Operation.HandBottom,RestSource:true} bottom || me.Hand.Count>=bottom.Count)
                    && (a.Plan?.Steps[0].Op!=Operation.StageWithHand || me.Hand.Count>0)
                    && (a.Plan?.Steps[0].Op!=Operation.HandTop || me.Hand.Count>0 || a.Plan.Steps[0].Mandatory==true)
                    && (a.Plan?.Steps[0] is not {Op:Operation.KnockOutCost} knockout || KnockOutCostTargets(s.Actor,knockout.Where).Any())
                    && (a.Plan?.Steps[0] is not {Op:Operation.TrashToBottomCost} recycle || me.Trash.Count(id=>Effects.Matches(pool[id],null,recycle.Where,pool[id].Power))>=recycle.Count)
                    && (a.Plan?.Steps[0] is not {Op:Operation.TrashAllyCost} trash || trash.OrDiscard==true && me.Hand.Count>0 || me.Board.Any(x=>(x!=u || trash.NotSelf==false) && OnBoard(x,s.Actor,trash.Where)))
                    && (a.Plan?.Steps[0] is not {Op:Operation.TakeLifeCost,Pay:not null} || me.Life.Count>0 && !me.NoOwnLifeToHand)
                    && (a.Plan?.Steps[0] is not {BothStages:true} price || s.Sides.Any(side=>side.Stage is {} st && Effects.Matches(pool[st.Id],st,price.Where)))
                    && (a.Plan?.Steps[0] is not {Op:Operation.DiscardBottomCost} compound || me.Hand.Any(id=>Effects.Matches(pool[id],null,compound.Where,pool[id].Power)) &&
                        s.Sides.Any(side=>side.Board.Any(u=>FieldCost(u)<=compound.Count)))
                    && (a.Plan?.Steps[0] is not {Op:Operation.TrashSelf,Where:{} ally} || TrashWithSource(s.Actor,u.Uid,ally).Any())
                    && (a.Plan?.Steps[0].RestSource!=true || CanRest(u))
                    && (a.Plan?.Steps[0].Op!=Operation.LeaderPowerCost || !me.Leader.Rested)
                    && (a.Plan?.UniqueName!=true || !me.Board.Any(x=>x!=u && pool[x.Id].SameName(card)))
                    && (a.Plan?.SourceMinPower==null || Power(u,s.Actor)>=a.Plan.SourceMinPower)
                    && !(FieldCost(u)<a.Plan?.SourceMinCost) && (a.Plan?.Steps[0].Op!=Operation.RestSelf || CanRest(u))){
                    if(a.Plan?.AllowDiscardInstead==true && CanStartFieldEffect(a.Plan,me.Active)){
                        for(int h=0;h<me.Hand.Count;h++)Add("activate",$"发动 {u.Id} · 丢弃 {me.Hand[h]}",u.Uid,h);
                    }
                    if(me.Active>=a.DonCost && (replayUnpaid || CanStartFieldEffect(a.Plan,me.Active-a.DonCost)))EffectActions("activate","发动 "+u.Id+
                        (a.DonCost>0?$" · 支付 {a.DonCost} 咚":""),u.Uid,-1,a,a.DonCost);
                }
                if(u==me.Stage)continue;
                if(me.Active>0) Add("attach","贴 1 咚给 "+Name(u.Uid),u.Uid,-1,u.Uid,1);
                var keywords=Keywords(u,s.Actor);
                bool fresh=u.Born==s.Turn && !u.Rush && !keywords.HasFlag(Keyword.Rush);
                if(s.Turn<=2 || ActiveText(u)?.CantAttack==true || !CanDeclareAttack(u,s.Sides[1-s.Owner]) || !CanRest(u) || u.NoAttackThrough>=s.Turn || fresh && !keywords.HasFlag(Keyword.RushCharacter)
                    || me.Hand.Count<u.AttackTax)continue;
                var other=s.Sides[1-s.Owner];
                foreach(var t in other.Units()){
                    if(!PermittedAttackTarget(other,t))continue;
                    if(t!=other.Leader && pool[t.Id].Cost<=u.BlockAttackThroughCost)continue;
                    if(t==other.Leader?me.LeaderTargetLocked || fresh || u.Born==s.Turn && ActiveText(u)?.CantAttackLeaderOnEntry==true:!t.Rested && !CanAttackActive(u))continue;
                    Add("attack",$"{Name(u.Uid)} {Power(u,s.Owner)} → {Name(t.Uid)} {Power(t,1-s.Owner)}",u.Uid,-1,t.Uid,Power(u,s.Owner));
                }
            }
            break;
        case "attackCost":
            for(int h=0;h<me.Hand.Count;h++)Add("discard","支付攻击费用，弃置 "+me.Hand[h],s.Declaring!.From,h);
            break;
        case "block":
            Add("pass","不阻挡");
            var attacker=Unit(s.Fight!.From);
            if(Mine.BlockersLocked || Unblockable(attacker))break;
            foreach(var u in me.Units())
                if(!u.NoBlock && CanRest(u) && u.Uid!=s.Fight!.To && Keywords(u,s.Actor).HasFlag(Keyword.Blocker)
                    && !BlockerForbidden(u,s.Actor,s.Fight.CannotBlock))
                    Add("block","用 "+Name(u.Uid)+" 阻挡",u.Uid,-1,u.Uid);
            break;
        case "counter":
            Add("resolve","结算攻击");
            for(int h=0;h<me.Hand.Count;h++){
                var c=pool[me.Hand[h]];
                int target=s.Fight!.To;
                int counter=HandCounter(c,s.Actor);
                if(counter>0)Add("counter",$"{c.Id} 反击 +{counter}",-1,h,target,counter);
                int fee=HandCost(c,s.Actor);
                if(At(c,Timing.Counter) is {} a && Enabled(s.Actor,a) && me.Active>=fee+a.DonCost){
                    if(a.Plan!=null)
                        Add("counterEvent",$"{c.Id} 反击事件（{fee+a.DonCost} 咚）",-1,h,-1,0,fee+a.DonCost);
                    else if(a.CounterTarget==null)
                        Add("counterEvent",$"{c.Id} 事件 +{a.Amount}（{fee+a.DonCost} 咚）",-1,h,target,a.Amount,fee+a.DonCost);
                    else{
                        foreach(var u in me.Units().Where(u=>Effects.Matches(pool[u.Id],u,a.CounterTarget,Power(u,s.Actor))))
                            Add("counterEvent",$"{c.Id} 事件 +{a.Amount} → {Name(u.Uid)}",-1,h,u.Uid,a.Amount,fee+a.DonCost);
                        Add("counterEvent",c.Id+" 事件 · 不选目标",-1,h,-1,0,fee+a.DonCost);
                    }
                }
            }
            break;
        case "trigger":
            Add("take","收入手牌");
            string top=s.RevealedToOwner!;
            var trigger=At(pool[top],Timing.Trigger);
            if(trigger?.Plan?.Steps[0].Op==Operation.PlaySelf){
                bool stage=pool[top].Kind==CardKind.Stage;
                if(PlayRestricted(me,pool[top]) && !stage || !Enabled(s.Actor,trigger) || me.Life.Count>trigger.Plan.MaxLife || me.Life.Count+s.Sides[1-s.Actor].Life.Count>trigger.Plan.Steps[0].MaxTotalLife || s.Sides[1-s.Actor].Life.Count>trigger.Plan.Steps[0].MaxOppLife)break;
                if(stage || me.Board.Count<5)Add("trigger","触发登场 "+top);
                else foreach(var u in me.Board)Add("trigger","触发登场 "+top+" 替换 "+Name(u.Uid),target:u.Uid);
            }else if(trigger!=null && Enabled(s.Actor,trigger))EffectActions("trigger","发动触发 "+top,-1,-1,trigger,trigger.DonCost);
            break;
        case "effect":
            if(s.DamageAttacker!=null){OfferDamageReplacement(moves);break;}
            if(s.LifeLook!=null){OfferLifeLook(moves);break;}
            if(s.LifeSort!=null){OfferLifeOrder(moves,s.LifeSort);break;}
            if(s.RestWindows!=null){OfferRestWindow(moves);break;}
            if(s.OtherDecision!=null){OfferOther(moves);break;}
            if(s.Loss!=null){OfferProtection(moves,s.Loss);break;}
            if(s.Look!=null){OfferTop(moves,s.Look);break;}
            if(s.Flow is {} flow){Offer(moves,flow.Effect,flow.Index);break;}
            foreach(var p in s.Queue.Where(p=>p.Owner==s.Actor && (s.Queue[0].Ability.When!=Timing.Trigger || p==s.Queue[0])).DistinctBy(q=>q.Uid)){
                if(p.Ability.Plan!=null){Offer(moves,p,0);continue;}
                int before=moves.Count;
                if(Enabled(p.Owner,p.Ability,FindSource(p)?.Attached??0))
                    EffectActions("effect","结算 "+p.Id,p.Uid,-1,p.Ability,p.Ability.DonCost);
                if(p.Ability.Optional || before==moves.Count)Add("skip","略过 "+p.Id,p.Uid);
            }
            break;
        default:throw new InvalidOperationException(s.Phase);
        }
        Annotate(moves);
        return moves.ToArray();
    }
}
