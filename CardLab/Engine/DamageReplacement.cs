namespace CardLab;
internal sealed partial class Referee
{
    bool CanReplaceDamage(int seat)=>s.Sides[seat].Board.Any(u=>ActiveText(u)?.TrashInsteadOfDamage==true);
    // Replacement precedes the zero-Life loss and applies to an entire damage
    // event. Re-entering Damage() after a Trigger must not repeat this choice.
    void BeginDamage(Piece? attacker=null)
    {
        int seat=s.DamagedSeat;
        if(CanReplaceDamage(seat)){
            s.DamageAttacker=attacker?.Uid??-1;
            s.Actor=seat;s.Phase="effect";return;
        }
        ReceiveDamage(attacker);
    }
    void ReceiveDamage(Piece? attacker)
    {
        if(AcceptedDamageResult() is {} result){Win(result.Winner,result.Reason);return;}
        Damage(attacker);
    }
    void OfferDamageReplacement(List<Choice> moves){
        moves.Add(new("acceptDamage","acceptDamage","承受本次伤害"));
        foreach(var unit in Mine.Board.Where(u=>ActiveText(u)?.TrashInsteadOfDamage==true))
            moves.Add(new("avoidDamage:"+unit.Uid,"avoidDamage","弃置 "+Name(unit.Uid)+" 代替本次伤害",unit.Uid));
    }
    void ResolveDamageReplacement(Choice a){
        int attacker=s.DamageAttacker!.Value;s.DamageAttacker=null;
        if(a.Kind=="acceptDamage"){ReceiveDamage(attacker<0?null:Unit(attacker));return;}
        Remove(s.Actor,a.Source,false,trashed:true);
        s.Emit("damagePrevented",s.Actor,"本次伤害由弃置人物代替",source:a.Source);
        s.Damage=0;
        Damage();
    }
}
