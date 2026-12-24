namespace CardLab;

internal sealed partial class Referee
{
    bool CanDeclareAttack(Piece unit,Side other){
        var text=ActiveText(unit);
        if(pool[unit.Id].Kind==CardKind.Character)
            foreach(var side in s.Sides)foreach(var source in side.Board)
                if(ActiveText(source) is {LockAttacks:{} filter,LockWithLeader:{} leader} &&
                    pool[side.Leader.Id].Named(leader) && OnBoard(unit,s.Owner,filter))return false;
        if(s.Sides[s.Owner].Hand.Count>=text?.AttackBlockedAtHand)return false;
        if(text?.MinEitherBase is int minBase && !s.Sides.Any(side=>side.Board.Any(u=>BasePower(u)>=minBase)))return false;
        return text is not {RequireEnemyBaseToAttack:int power,RequiredEnemies:int count} ||
        other.Board.Count(u=>BasePower(u)>=power)>=count;
    }

    bool SpecialBattleProtection(int owner,Piece u,Continuous? text)
    {
        if(text==null || u.Attached<text.MinAttached || s.Fight is not {} battle)return false;
        if(text.EnemyBaseForBattleImmunity is int minimum && s.Sides[1-owner].Units().Any(v=>BasePower(v)>=minimum))return true;
        var attacker=pool[Unit(battle.From).Id];
        return text.BattleAttributeImmunity is string attr && Effects.HasAttribute(attacker,Unit(battle.From),attr) ||
            text.VulnerableCharacterAttribute is string except && attacker.Kind==CardKind.Character &&
                !Effects.HasAttribute(attacker,Unit(battle.From),except);
    }

    bool ProtectedFromRemoval(int seat,Piece unit,bool knockout,Pending? source,bool ownEffect)
    {
        var text=ActiveText(unit);
        if(!ownEffect && source?.Owner!=seat && ActiveText(s.Sides[1-seat].Leader)?.CannotRemoveRivals==true)return true;
        if(source?.Owner!=seat && s.Sides[seat].Board.Any(u=>pool[u.Id].Modifiers?.ShieldRivalRemoval is {} filter &&
            ActiveText(u)!=null && OnBoard(unit,seat,filter)))return true;
        if(source?.Owner==seat && text?.VulnerableEffectAttribute==null)return false;
        if(!ownEffect && source?.Owner!=seat && text?.RivalRemovalImmune==true)return true;
        if(source?.Owner!=seat && text?.RemovalImmuneWhenDonRested==true && s.Sides[seat].Active==0 && s.Sides[seat].Units().All(u=>u.Attached==0))return true;
        if(source?.Owner!=seat && text?.RemovalImmuneAtEitherDon is int don && s.Sides.Any(side=>side.Total>=don))return true;
        if(knockout && text?.VulnerableEffectAttribute is string vulnerable && unit.Attached>=(text.MinAttached??0) &&
           source!=null && pool[source.Id].Kind==CardKind.Character &&
           !Effects.HasAttribute(pool[source.Id],FindSource(source),vulnerable))return true;
        if(!knockout || text?.ImmuneKOByCharacterBase is not int max || source==null ||
           seat==source.Owner || pool[source.Id].Kind!=CardKind.Character)return false;
        return (FindSource(source) is {} origin ? BasePower(origin) : pool[source.Id].Power)<=max;
    }
}
