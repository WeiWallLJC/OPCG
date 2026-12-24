namespace CardLab;

internal static class Pack31
{
    static Ability At(Timing when,EffectPlan plan)=>new(when,Operation.Sequence,1,Plan:plan);
    static Ability Play(params Instruction[] steps)=>At(Timing.Played,new(steps));
    static readonly Filter StrawHat=new(AnyTraits:["StrawHatCrew"]);
    static readonly Filter Kid=new(Names:["Eustass\"Captain\"Kid"],MinBasePower:5000);
    static readonly Instruction Discard=new(Operation.Discard);
    public static readonly string[] Ids=["ST31-004","ST32-003","ST33-003","ST33-004","ST34-004","ST36-005"];
    public static Card Define(Card c)=>c.Id switch{
        "ST31-004"=>c with {Modifiers=new(Rush:true,MinTotalAttached:3),Abilities=[
            Play(new Instruction(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:1000,PerFriendly:StrawHat))]},
        "ST32-003"=>c with {Abilities=[
            At(Timing.Rested,new([new(Operation.Draw),Discard],OwnTurnOnly:true)),
            At(Timing.Played,new([new(Operation.Deploy,Where:new(Kind:CardKind.Character,MaxCost:5,
                Names:["Perona"],OrAttribute:"Slash"))],LeaderMatches:new(Attribute:"Slash")))]},
        "ST33-003"=>c with {Abilities=[Play(new(Operation.DiscardCost),
            new(Operation.SendBottom,2,Aim.EnemyUnit,Where:new(MaxCost:2)))]},
        "ST33-004"=>c with {Keywords=Keyword.Blocker,Modifiers=new(Discount:new(3,AfterHandTrash:true))},
        "ST34-004"=>c with {Abilities=[Play(new(Operation.ReturnDonCost,4),Discard,
            new(Operation.Heal),new(Operation.ZeroBasePower,Aim:Aim.EnemyUnit))]},
        "ST36-005"=>c with {Abilities=[
            At(Timing.OpponentAttack,new([new(Operation.FlipEdgeDown),
                new(Operation.ChangeTarget,Aim:Aim.OwnField,Where:Kid)],Once:true)),
            At(Timing.Main,new([new(Operation.FlipEdgeUp),
                new(Operation.AttachRested,Where:new(Kind:CardKind.Leader))],Once:true))]},
        _=>throw new ArgumentException(c.Id)
    };
}

internal sealed partial class Referee
{
    string DiscardForEffect(int seat,int slot,string? source=null)
    {
        var side=s.Sides[seat];
        var id=LeaveHand(side,slot);
        side.Trash.Add(id);
        side.HandTrashed=true;
        if(source!=null)
            foreach(var unit in side.Board){
                var reaction=At(pool[unit.Id],Timing.OwnDiscard);
                if(reaction==null || s.Queue.Any(q=>q.Uid==unit.Uid && q.Ability.When==Timing.OwnDiscard))continue;
                if(reaction.Plan?.DiscardSource is {} test && !Effects.Matches(pool[source],null,test,pool[source].Power))continue;
                Enqueue(seat,unit,Timing.OwnDiscard);
            }
        if(source!=null && At(pool[side.Leader.Id],Timing.OwnDiscard)?.Plan?.DiscardSource is {} filter &&
            Effects.Matches(pool[source],null,filter,pool[source].Power))Enqueue(seat,side.Leader,Timing.OwnDiscard);
        return id;
    }
    void RestUnit(int seat,Piece unit,int? causedBy=null,string? source=null,bool redirected=false)
    {
        if(unit.Rested)return;
        if(!redirected && causedBy==1-seat && s.Owner!=seat && ActiveText(unit)?.RedirectRest==true &&
            s.Sides[seat].Board.Any(other=>other!=unit && CanRest(other))){
            s.RestWindows=[..s.RestWindows??[],new(seat,unit.Uid,source)];return;
        }
        unit.Rested=true;
        var onRest=At(pool[unit.Id],Timing.Rested)?.Plan;
        if((onRest?.EnemyEffectOnly!=true || causedBy==1-seat) && (onRest?.ByRivalCharacter!=true ||
            causedBy==1-seat && source!=null && pool[source].Kind==CardKind.Character))
            Enqueue(seat,unit,Timing.Rested);
        // Attacks and blocks use -1. A card effect can rest either side.
        int user=causedBy??seat;
        if(user>=0 && pool[unit.Id].Kind==CardKind.Character)
            foreach(var responder in s.Sides[user].Board)
                if(At(pool[responder.Id],Timing.OwnEffectRest)!=null && !s.Queue.Any(q=>q.Uid==responder.Uid && q.Ability.When==Timing.OwnEffectRest))
                    Enqueue(user,responder,Timing.OwnEffectRest);
    }
    static IEnumerable<int> LifeEdges(Side side,bool faceUp){
        int top=side.Life.Count-1;
        if(top>=0 && FaceUp(side,top)==faceUp)yield return top;
        if(top>0 && FaceUp(side,0)==faceUp)yield return 0;
    }
    int Reduction(Instruction ins,int seat)=>ins.Value!.Value*(ins.PerFriendly==null?1:
        s.Sides[seat].Field().Count(u=>OnBoard(u,seat,ins.PerFriendly)));
}
