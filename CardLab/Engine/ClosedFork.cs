using System.Runtime.CompilerServices;

namespace CardLab;

public sealed partial class Game
{
    // Setup cards are private immutable snapshots. Validate a card only when
    // the actor can see it, then reuse the result on subsequent decisions.
    sealed record VerifiedCard(bool Standard);
    static readonly ConditionalWeakTable<Card,VerifiedCard> Definitions=new();
    static bool StandardDefinition(Card card)=>Definitions.GetValue(card,static c=>new(
        CardLibrary.Current.Value.Ready.TryGetValue(c.Id,out var standard) &&
        (ReferenceEquals(c,standard)||Wire.Digest(c)==Wire.Digest(standard)))).Standard;

    static bool PrivateSlots(Progress? step,int seat)=>step!=null && step.Effect.Owner!=seat &&
        (step.RevealedHand!=null || step.Chosen!=null);

    // No setup or actual deck of the opposing player is accepted here. Even
    // definitions of previously unseen cards come from the local catalogue.
    internal Game ClosedFork(int seat,int revision,int seed,string[] rivalDeck)
    {
        if(seat<0 || seat!=state.Actor || revision!=Revision)
            throw new RuleException("actor","仅能从当前决策方估计");
        if(rivalDeck is not {Length:50} || rivalDeck.Any(x=>x is not {Length:>0 and <=32}))
            throw new RuleException("knowledge","需要 50 个主牌卡号");
        if(closedPlan is {} old && old.Environment.Decks[1-seat].Cards.SequenceEqual(rivalDeck))
            return new(this,old,seed);
        if(state.Look is {} look && look.Effect.Owner!=seat || PrivateSlots(state.Flow,seat))
            throw new RuleException("knowledge","对方尚有未结算的私密选牌");
        for(var pending=state.Direct;pending!=null;pending=pending.Parent)
            if(PrivateSlots(pending.Flow,seat))throw new RuleException("knowledge","未完成的私密选牌不能重分配");
        var counts=state.Sides[seat].StartingDeck??throw new RuleException("knowledge","缺少己方起始构筑");
        var own=new Deck(state.Sides[seat].Leader.Id,counts.SelectMany(x=>Enumerable.Repeat(x.Key,x.Value)).ToArray());
        var rival=new Deck(state.Sides[1-seat].Leader.Id,[..rivalDeck]);
        Setup env;
        try{
            var lib=CardLibrary.Current.Value;
            env=seat==0?lib.Build(own,rival):lib.Build(rival,own);
        }catch(RuleException){
            throw new RuleException("knowledge","当前领袖、己方构筑或对方构筑假设不符合标准卡库");
        }
        var plan=MakePlan(seat,env,env.Cards.ToDictionary(c=>c.Id),false,true);
        return new(this,plan,seed);
    }
}
