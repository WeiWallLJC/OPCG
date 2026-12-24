namespace CardLab;

internal sealed partial class Referee
{
    // Unit IDs and DON!! IDs occupy independent spaces. Sign tags distinguish
    // them inside the private action, then each uses its normal move pipeline.
    void OfferMixedRest(List<Choice> moves,Pending q,int index,Instruction step){
        var rival=s.Sides[1-q.Owner];
        var targets=(step.IncludeLeaderStage==true?rival.Field():rival.Board).Where(u=>CanRestByRival(u,q.Id) && OnBoard(u,1-q.Owner,step.Where)).Select(u=>u.Uid)
            .Concat(rival.Don!.Ids("active").Select(id=>-1-id)).ToArray();
        void Add(params int[] picks){
            string label=picks.Length==0?"不横置":"横置 "+string.Join("、",picks.Select(i=>i>=0?Name(i):"咚 #"+(-i-1)));
            moves.Add(new($"restMixed:{q.Uid}:{index}:"+string.Join(",",picks),"restMixed",label,q.Uid,Targets:picks));
        }
        Add();
        for(int i=0;i<targets.Length;i++){
            Add(targets[i]);
            if(step.Count==2)for(int j=i+1;j<targets.Length;j++)Add(targets[i],targets[j]);
        }
    }
    void MixedRest(int seat,Choice action,string? source=null){
        int rival=1-seat;
        int[] dons=action.Targets!.Where(i=>i<0).Select(i=>-i-1).ToArray();
        if(dons.Length>0)s.Sides[rival].Don!.Move(s,rival,"active","rested",dons);
        foreach(int uid in action.Targets!.Where(i=>i>=0)){
            RestUnit(rival,Unit(uid),causedBy:1-rival,source:source);
            s.Emit("rest",seat,"横置 "+Name(uid),target:uid);
        }
    }
    void ResolveTimedTrash(Pending q,Instruction ins,Choice action){
        if(q.Ability.When!=Timing.End){
            // Delayed effects remain even when the original attacker leaves.
            (s.AtEnd??=[]).Add(q with {Ability=new(Timing.End,Operation.Sequence,1,Plan:new([ins]))});
            return;
        }
        if(action.Target>=0)Remove(q.Owner,action.Target,false,trashed:true);
    }
    void MirrorLeader(Pending q,bool thisTurn){
        if(FindSource(q) is not {} unit)return;
        int value=Power(s.Sides[1-q.Owner].Leader,1-q.Owner);
        if(thisTurn)unit.TurnBase=value;
        else {unit.TurnBase=null;unit.ThroughBase=value;unit.BaseUntilStart=true;}
        s.Emit("base",q.Owner,$"{q.Id} 基础力量变为 {value}",q.Id,q.Uid,q.Uid,value);
    }
    void BattleGuard(Pending q,Instruction step){
        foreach(var unit in s.Sides[q.Owner].Board){
            if(step.Where==null?unit.Uid!=q.Uid:!OnBoard(unit,q.Owner,step.Where))continue;
            if(step.ThisTurn!=true)unit.BattleShieldUntilStart=true;
            unit.BattleShieldThrough=Math.Max(unit.BattleShieldThrough,s.Turn+(step.ThisTurn!=true && s.Owner==q.Owner?1:0));
            s.Emit("protect",q.Owner,Name(unit.Uid)+" 不会被战斗击倒",q.Id,q.Uid,unit.Uid);
        }
    }

    // The opponent chooses their own card. Hand identities and indices stay
    // hidden when a face-down card goes to the bottom of the deck.
    bool OfferForcedChoice(List<Choice> moves,OppDecision decision){
        if(decision.Op==Operation.OpponentHandBottom){
            for(int i=0;i<Mine.Hand.Count;i++)
                moves.Add(new("handBottom:"+i,"handBottom","将 "+Mine.Hand[i]+" 放到牌库底",Hand:i));
        }else if(decision.Op==Operation.RestNextMain){
            moves.Add(new("restAtMain","restAtMain",$"主阶段开始，横置 {decision.Count} 张咚",Cost:decision.Count!.Value));
        }else if(decision.Op==Operation.OpponentBottomCharacter){
            foreach(var u in Mine.Board)moves.Add(new("bottomCharacter:"+u.Uid,"bottomCharacter","将 "+Name(u.Uid)+" 放回牌库底",Target:u.Uid));
        }else if(decision.Op==Operation.OpponentReturnCharacter){
            foreach(var u in Mine.Board.Where(u=>OnBoard(u,s.Actor,decision.Where)))
                moves.Add(new("returnCharacter:"+u.Uid,"returnCharacter","将 "+Name(u.Uid)+" 收回手牌",Target:u.Uid));
        }else return false;
        if(moves.Count==0)moves.Add(new("empty","empty","没有适用的牌"));
        return true;
    }
    void ResolveForcedChoice(Choice a){
        int seat=s.Actor;
        s.OtherDecision=null;
        if(a.Hand>=0){
            string id=ConcealFromHand(Mine,a.Hand);
            Mine.Draw.Insert(0,id);Mine.KnownBottom++;
            s.Emit("handBottom",seat,"将 1 张手牌放到牌库底");
        }else if(a.Kind=="bottomCharacter")RemoveBatch(seat,[a.Target],bottom:true);
        else if(a.Target>=0)RemoveBatch(seat,[a.Target],bounce:true);
        Continue(s.Resume);
    }
}
