namespace CardLab;

internal sealed partial class Referee
{
    void NotifyTrigger(int seat,int? entered){
        // The Trigger resolves first. The turn player's reactions then
        // precede the defender's Zero Life response (OP11-102 FAQ).
        // A Character that entered via this Trigger did not see it activate.
        int prior=s.Queue.Count;
        NotifyCharacters(s.Owner,Timing.EitherTrigger,entered);
        NotifyCharacters(seat,Timing.OwnTrigger,entered);
        NotifyCharacters(1-seat,Timing.EnemyEventOrTrigger);
        NotifyCharacters(1-s.Owner,Timing.EitherTrigger,entered);
        if(s.Queue.Count==prior)return;
        var reactions=s.Queue.Skip(prior).Where(q=>q.Owner==s.Owner).ToArray();
        if(reactions.Length==0)return;
        foreach(var reaction in reactions)s.Queue.Remove(reaction);
        int index=s.Queue.FindIndex(q=>q.Owner!=s.Owner && q.Ability.When!=Timing.Trigger);
        s.Queue.InsertRange(index<0?s.Queue.Count:index,reactions);
    }

    int[] Recyclable(Side owner,OppDecision decision)=>Enumerable.Range(0,owner.Trash.Count).Where(i=>{
        var c=pool[owner.Trash[i]];
        return Effects.Matches(c,null,decision.Where,c.Power);
    }).ToArray();

    // The target's field instance, not its card number, owns the delayed effect.
    void ScheduleEndFor(int seat,Piece unit,Operation op){
        var delayed=new Ability(Timing.End,Operation.Sequence,1,Plan:new([new(op,Aim:Aim.Self)]));
        (s.AtEnd??=[]).Add(new(seat,unit.Uid,unit.Id,delayed));
    }
}
