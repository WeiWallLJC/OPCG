namespace CardLab;

internal sealed partial class Referee
{
    int BasePower(Piece u){
        if(u.CombatBase is int combat)return combat;
        if(u.TurnBase is int current)return current;
        if(u.ThroughBase is int persistent)return persistent;
        var defender=s.Sides[1-s.Owner];
        if(u==defender.Leader)
            foreach(var provider in defender.Board)
                if(!provider.Silenced && pool[provider.Id].Modifiers is {LeaderBaseAura:int amount} rule &&
                    defender.Trash.Count>=(rule.TrashLeaderAt??0) && Effects.Matches(pool[u.Id],u,rule.LeaderMatches))return amount;
        if(!u.Silenced && pool[u.Id].Modifiers is {TrashSelfBase:int selfBase} own &&
            s.Sides.Any(player=>player.Board.Contains(u) && player.Trash.Count>=own.MinTrash))return selfBase;
        if(pool[u.Id].Modifiers?.MatchLeaderBase==true && ActiveText(u)!=null){
            var side=s.Sides.FirstOrDefault(p=>p.Board.Contains(u));
            if(side!=null)return BasePower(side.Leader);
        }
        // The base-setting aura depends only on printed traits and trash size.
        // Avoid calling ActiveText from a base comparison for either participant.
        var opponent=s.Sides[1-s.Owner];
        if((opponent.Leader==u || opponent.Board.Contains(u)) && Partner(u,opponent) is {} partner)return partner.EnemyBase;
        var mine=s.Sides[s.Owner];
        if(mine.Board.Contains(u))
            foreach(var source in mine.Board)
                if(!source.Silenced && pool[source.Id].Modifiers is {FriendlyBase:int value} aura &&
                    mine.Trash.Count>=aura.BaseAtTrash && Effects.Matches(pool[u.Id],u,aura.SetBaseFor))return value;
        return pool[u.Id].Power;
    }
    int FieldCost(Piece u){
        var card=pool[u.Id];
        int cost=card.Cost+u.TurnCost+u.ThroughCost;
        if(card.Kind!=CardKind.Character)return Math.Max(0,cost);
        var owner=s.Sides[0].Board.Contains(u)?s.Sides[0]:s.Sides[1].Board.Contains(u)?s.Sides[1]:null;
        // Cost sources cannot depend on live cost. Read only their independent
        // conditions so a power or Rush threshold can safely query this layer.
        if(card.Modifiers is {} text && (text.FieldCost!=null || text.TrashPerCost!=null) && IndependentText(u) is {} m){
            if(u.Attached>=(m.MinAttached??0))cost+=m.FieldCost??0;
            if(m.TrashPerCost is int n && owner!=null)cost+=(owner.Trash.Count/n)*(m.TrashCostMultiplier??1);
        }
        if(owner!=null){
            bool conditional=pool[owner.Leader.Id].Modifiers?.FriendlyCostFilter?.MinCost!=null;
            if(!conditional)cost+=CostAura(owner.Leader,u);
            if(owner.Stage!=null)cost+=CostAura(owner.Stage,u);
            foreach(var source in owner.Board)cost+=CostAura(source,u);
            if(owner!=s.Sides[s.Owner])
                foreach(var source in s.Sides[s.Owner].Units())
                    if(pool[source.Id].Modifiers?.RivalCharacterCost is int delta && IndependentText(source) is {} active &&
                        source.Attached>=(active.MinAttached??0))cost+=delta;
            // Apply the permanent bonus first. A later cost penalty can
            // turn the aura off when even the boosted cost falls below its floor.
            if(conditional && pool[owner.Leader.Id].Modifiers is {FriendlyCostFilter.MinCost:int floor,FriendlyCost:int bonus} &&
                Math.Max(cost,cost-u.TurnCost-u.ThroughCost)>=floor && cost+bonus>=floor)
                cost+=CostAura(owner.Leader,u,Math.Max(cost,floor));
        }
        return Math.Max(0,cost);
    }
    int CostAura(Piece source,Piece target,int? evaluated=null){
        if(pool[source.Id].Modifiers?.FriendlyCost is not int bonus || IndependentText(source) is not {} m ||
            source.Attached<m.MinAttached || !Effects.Matches(pool[target.Id],target,m.FriendlyCostFilter,basePower:BasePower(target),fieldCost:evaluated))return 0;
        return bonus;
    }
    bool HasCostOnEitherSide(int n)=>s.Sides.Any(side=>side.Board.Any(unit=>FieldCost(unit)>=n));
    Continuous? ActiveText(Piece u){
        var m=IndependentText(u);
        if(m?.RivalZeroCost==true && !s.Sides[1-s.Owner].Board.Any(x=>FieldCost(x)==0))return null;
        if(m?.EitherCharacterCost is int n && !HasCostOnEitherSide(n) && !(m.OrZeroCost==true && AnyZeroCost()))return null;
        if(m?.AllyCostThreshold is int threshold && (u.Attached<m.MinAttached ||
            !s.Sides.Any(p=>(p.Leader==u || p.Stage==u || p.Board.Contains(u)) && p.Board.Any(x=>FieldCost(x)>=threshold))))return null;
        return m;
    }
    Continuous? IndependentText(Piece u){
        if(u.Silenced)return null;
        var m=pool[u.Id].Modifiers;
        if(m==null || m.WhileRested==true && !u.Rested)return null;
        if(m.OpponentOnly==true && s.Sides[s.Owner].Field().Contains(u))return null;
        if(m.WhileActive==true && u.Rested)return null;
        if(m.RivalCharacterPresent!=null || m.NoAllyMatch!=null || m.EnemyCount!=null || m.LeaderColorCount!=null || m.RivalMinLife!=null || m.MinRivalDon!=null || m.MinRestedDon!=null){
            int owner=s.Sides[0].Board.Contains(u)?0:1;
            if(m.RivalCharacterPresent is {} enemy && !s.Sides[1-owner].Board.Any(p=>Effects.Matches(pool[p.Id],p,enemy,basePower:BasePower(p))))return null;
            if(m.NoAllyMatch is {} absent && s.Sides[owner].Board.Any(p=>Effects.Matches(pool[p.Id],p,absent,basePower:BasePower(p))))return null;
            if(s.Sides[1-owner].Board.Count<m.EnemyCount || pool[s.Sides[owner].Leader.Id].Colors.Length<m.LeaderColorCount)return null;
            if(s.Sides[1-owner].Life.Count<m.RivalMinLife || s.Sides[1-owner].Total<m.MinRivalDon || s.Sides[owner].Rested<m.MinRestedDon)return null;
        }
        if(m.DonDeficit is int gap){
            int seat=s.Sides[0].Board.Contains(u)?0:1;
            if(s.Sides[seat].Total+gap>s.Sides[1-seat].Total)return null;
        }
        if(m.OnlyFriendlyCharacters is {} only){
            var side=s.Sides.FirstOrDefault(side=>side.Board.Contains(u) || side.Leader==u);
            if(side==null || side.Board.Count==0 || !side.Board.All(x=>Effects.Matches(pool[x.Id],x,only,basePower:BasePower(x))))return null;
        }
        if(m.EnemyLifeLimit==null && m.FewerLifeThanRival!=true && m.LifeAtMostRival!=true && m.LeaderName==null && m.TrashNames==null && m.MaxLife==null && m.MinLife==null && m.MinRestedCards==null && m.LeaderMatches==null &&
            m.MaxDeck==null && m.MinHand==null && m.MaxHand==null && m.MinTrash==null && m.MinTrashEvents==null && m.MinDon==null && m.MaxDon==null && m.FieldMatches==null)return m;
        var p=s.Sides.FirstOrDefault(p=>p.Leader==u||p.Board.Contains(u)||p.Stage==u);
        if(p==null || p.Draw.Count>m.MaxDeck || p.Life.Count>m.MaxLife || p.Life.Count<m.MinLife || m.LeaderName!=null && !pool[p.Leader.Id].Named(m.LeaderName) ||
           m.LifeAtMostRival==true && p.Life.Count>s.Sides[p==s.Sides[0]?1:0].Life.Count ||
           m.FewerLifeThanRival==true && p.Life.Count>=s.Sides[p==s.Sides[0]?1:0].Life.Count ||
           s.Sides[p==s.Sides[0]?1:0].Life.Count>m.EnemyLifeLimit ||
           m.MinRestedCards!=null && p.Rested+p.Field().Count(x=>x.Rested)<m.MinRestedCards ||
           p.Hand.Count<m.MinHand || p.Hand.Count>m.MaxHand || p.Trash.Count<m.MinTrash || p.Total<m.MinDon || p.Total>m.MaxDon ||
           m.MinTrashEvents!=null && p.Trash.Count(id=>pool[id].Kind==CardKind.Event)<m.MinTrashEvents ||
           !Effects.Matches(pool[p.Leader.Id],p.Leader,m.LeaderMatches,BasePower(p.Leader)) ||
           m.FieldMatches!=null && p.Field().Count(x=>Effects.Matches(pool[x.Id],x,m.FieldMatches,BasePower(x)))<(m.MinFieldCount??1) ||
           m.TrashNames?.Any(name=>!p.Trash.Any(id=>pool[id].Named(name)))==true)return null;
        return m;
    }
    bool AnyZeroCost()=>s.Sides.Any(p=>p.Board.Any(u=>FieldCost(u)==0));
    bool KOProtected(int seat,Piece u,bool effect,bool opposing=true){
        var m=ActiveText(u);
        if(u.KOShield || s.Fight?.Shielded?.Contains(u.Uid)==true)return true;
        if(effect && u.EffectShieldThrough>0 && u.EffectShieldThrough>=s.Turn)return true;
        if(effect && (u.AllEffectsShieldEnd>0 || opposing && u.RivalEffectsShieldEnd>0))return true;
        if(!effect && u.GroupBattleShield>0)return true;
        if(!effect && u.BattleShieldThrough>0 && u.BattleShieldThrough>=s.Turn)return true;
        if(!effect && SpecialBattleProtection(seat,u,m))return true;
        if(!effect && s.Sides[seat].Board.Any(src=>pool[src.Id].Modifiers?.ProtectBattleAllies is {} filter && ActiveText(src)!=null &&
            OnBoard(u,seat,filter)))return true;
        if(effect && s.Sides[seat].Board.Any(src=>pool[src.Id].Modifiers?.ProtectEffectAllies is {} protectedGroup &&
            ActiveText(src)!=null && OnBoard(u,seat,protectedGroup)))return true;
        if(effect && opposing && s.Sides[seat].Board.Any(src=>pool[src.Id].Modifiers?.ProtectFromEnemyKO is {} filter &&
            ActiveText(src) is {} shield && !(s.Sides[seat].Board.Count<shield.MinCharacters) && OnBoard(u,seat,filter)))return true;
        if(effect)return opposing && !u.Silenced && pool[u.Id].Modifiers?.AlwaysImmuneRivalKO==true || u.Attached>=m?.EffectImmuneAttached || m?.EffectKOImmune==true || opposing && m?.OpponentEffectKOImmune==true;
        return s.Sides[seat].Total>=m?.BattleImmuneAtDon && u.Attached>=(m?.MinAttached??0) ||
            m?.ImmuneVsLeader==true && s.Fight?.From==s.Sides[1-seat].Leader.Uid ||
            m?.ImmuneVsCharacterAttribute is string attribute && u.Attached>=(m.MinAttached??0) &&
            s.Fight is {} fight && pool[Unit(fight.From).Id] is {Kind:CardKind.Character} attacker &&
            Effects.HasAttribute(attacker,Unit(fight.From),attribute);
    }
    bool CanAttackActive(Piece u)=>u.AttackActive || ActiveText(u) is {AttackActive:true} m && u.Attached>=(m.MinAttached??0);
    bool CanRest(Piece u)=>!u.Rested && (u.NoRestThrough==0 || u.NoRestThrough<s.Turn);
    bool CanRestByRival(Piece u,string? source=null)=>CanRest(u) &&
        (source==null || pool[source].Kind is not (CardKind.Leader or CardKind.Character) || ActiveText(u)?.IgnoreUnitRest!=true) && (pool[u.Id].Modifiers?.RivalRestImmune!=true || ActiveText(u)==null);
    bool Unblockable(Piece u)=>ActiveText(u)?.UnblockableAtPower is int threshold && Power(u,s.Sides[0].Units().Contains(u)?0:1)>=threshold || u.Unblockable || Partner(u,s.Sides[s.Owner])?.Unblockable==true ||ActiveText(u)?.Unblockable==true || u.Attached>=ActiveText(u)?.UnblockableAttached;
    int AuraPower(Piece u,int owner)
    {
        int n=OwnBonus(u,owner);
        if(!u.Silenced && s.Sides[owner].Life.Count>=pool[u.Id].Modifiers?.LosePowerAtLife)n-=1000;
        bool own=s.Owner==owner;
        if(!own && !u.Silenced)n+=pool[u.Id].Modifiers?.UnconditionalEnemyPower??0;
        if(pool[u.Id].Kind==CardKind.Character)
            foreach(var src in s.Sides[1-owner].Units())
                if(pool[src.Id].Modifiers?.EnemyCharacterAura!=null && src.Attached>=(pool[src.Id].Modifiers?.MinAttached??0))n+=ActiveText(src)?.EnemyCharacterAura??0;
        if(!own && pool[u.Id].Kind==CardKind.Character && pool[s.Sides[s.Owner].Leader.Id].Modifiers?.RivalCharacterPower!=null)
            n+=ActiveText(s.Sides[s.Owner].Leader)?.RivalCharacterPower??0;
        foreach(var ally in s.Sides[owner].Field()){
            var aura=ActiveText(ally);
            if(aura==null)continue;
            if(aura.DisableAuraWithOther is {} duplicate && s.Sides[owner].Board.Any(v=>v!=ally && Effects.Matches(pool[v.Id],v,duplicate)))continue;
            if(own && u==s.Sides[owner].Leader && (aura.BoostLeaderName==null || pool[u.Id].Named(aura.BoostLeaderName)))n+=aura.LeaderTurnPower??0;
            if(aura.FriendlyPower is not int amount || aura.OtherAlliesOnly==true && ally==u || aura.WhileRested==true && !ally.Rested ||
               aura.PowerAuraAllyCost is int min && !s.Sides[owner].Board.Any(partner=>FieldCost(partner)>=min) ||
               (aura.FriendlyWindow??AuraWindow.Own)!=(own?AuraWindow.Own:AuraWindow.Opponent) && aura.FriendlyWindow!=AuraWindow.Both ||
               ally.Attached<aura.MinAttached || !Effects.Matches(pool[u.Id],u,aura.FriendlyFilter,basePower:BasePower(u),fieldCost:FieldCost(u)))continue;
            n+=amount;
        }
        return n;
    }
    int OwnBonus(Piece u,int owner)
    {
        if(ActiveText(u) is {} mod){
            if(owner==s.Owner && mod.PerDifferentName is int perName && u.Attached>=(mod.MinAttached??0))
                return perName*DistinctCharacterNames(s.Sides[owner]);
            if(mod.PowerPerTrashGroup is {} both)
                return s.Sides[owner].Trash.Count(id=>Effects.Matches(pool[id],null,both.Where,pool[id].Power))/both.Size*both.Power;
            if(owner==s.Owner && mod.OwnPowerPerRestedDonGroup is int size && u.Attached>=(mod.MinAttached??0))
                return s.Sides[owner].Rested/size*1000;
            if(owner==s.Owner && mod.CountName is string name)
                return mod.OwnPowerPerMatch!.Value*s.Sides[owner].Board.Count(x=>pool[x.Id].Named(name));
            if(mod.AllyBaseThreshold is int power && s.Sides[owner].Board.Any(x=>BasePower(x)>=power))
                return mod.ConditionalSelfPower!.Value;
            if(mod.BothTurnPower!=null && s.Sides[owner].Trash.Count>=(mod.TrashPowerAt??0)
                && (mod.UniqueSelfName!=true || !s.Sides[owner].Board.Any(x=>x!=u && pool[x.Id].SameName(pool[u.Id])))
                && (mod.RequiresPoweredAlly==null || s.Sides[owner].Units().Any(x=>x!=u && pool[x.Id].Name==mod.RequiresPoweredAlly && Power(x,owner)>=mod.AllyPowerFloor))
                && s.Sides[owner].Units().Sum(x=>x.Attached)>=(mod.MinTotalAttached??0)
                && (mod.PowerIfAllAlliesCost==null || s.Sides[owner].Board.All(x=>FieldCost(x)>=mod.PowerIfAllAlliesCost))
                && s.Sides[owner].Board.Count>=(mod.MinCharacters??0) && u.Attached>=(mod.MinAttached??0)
                && (mod.MinRestedEnemies==null || s.Sides[1-owner].Board.Count(x=>x.Rested)>=mod.MinRestedEnemies)
                && (mod.AllyCostForPower is not int threshold || s.Sides[owner].Board.Any(x=>FieldCost(x)>=threshold)))return mod.BothTurnPower.Value;
            if(mod.EnemyLeaderAttribute!=null && pool[s.Sides[1-owner].Leader.Id].Attribute?.Split(',').Contains(mod.EnemyLeaderAttribute)==true)
                return mod.AttributePower??0;
            if(owner!=s.Owner)return u.Attached<(mod.MinAttached??0) ||
                mod.MinTotalAttached!=null && s.Sides[owner].Units().Sum(x=>x.Attached)<mod.MinTotalAttached?0:mod.EnemyTurnPower??0;
            if(u.Attached>=(mod.MinAttached??0)){
                if(mod.OwnPowerPerHand is int per)return per*s.Sides[owner].Hand.Count;
                if(mod.OwnPowerPerTrashGroup is {} group){
                    int count=s.Sides[owner].Trash.Count(id=>Effects.Matches(pool[id],null,group.Where,pool[id].Power));
                    return count/group.Size*group.Power;
                }
            }
            if(mod.OwnTurnPower is {} amount && !(s.Sides[owner].Hand.Count<mod.MinHand || u.Attached<mod.MinAttached))
                return amount;
        }
        return 0;
    }
    Keyword Keywords(Piece u,int owner)
    {
        Keyword k=u.Silenced?Keyword.None:pool[u.Id].Keywords;
        if(Partner(u,s.Sides[owner])?.DoubleAttack==true)k|=Keyword.DoubleAttack;
        k|=u.TimedKeywords;
        var m=ActiveText(u);
        if(m?.RushIfLeaderPower is int leaderPower && u.Attached>=(m.MinAttached??0) && Power(s.Sides[owner].Leader,owner)>=leaderPower)k|=Keyword.Rush;
        if(m?.RushAtPower is int power && Power(u,owner)>=power ||
            m?.RushIfOtherPower is int otherPower && s.Sides[owner].Board.Any(ally=>ally!=u && Power(ally,owner)>=otherPower))k|=Keyword.Rush;
        if(m?.BanishAtPower is int banish && Power(u,owner)>=banish)k|=Keyword.Banish;
        if(!u.Silenced && s.Sides[owner].Trash.Count>=pool[u.Id].Modifiers?.RushAtTrash)k|=Keyword.Rush;
        if(m?.Rush==true && (m.MinTotalAttached==null || s.Sides[owner].Units().Sum(x=>x.Attached)>=m.MinTotalAttached) || u.Attached>=m?.RushAttached || s.Sides[owner].Total>=m?.RushAtDon)k|=Keyword.Rush;
        if(u.CharacterRush || m?.RushCharacter==true)k|=Keyword.RushCharacter;
        if(pool[u.Id].Kind==CardKind.Character)
            foreach(var ally in s.Sides[owner].Units())
                if(ally!=u && pool[ally.Id].Modifiers?.GrantRushOthers is {} eligible && ActiveText(ally)!=null &&
                    Effects.Matches(pool[u.Id],u,eligible,basePower:BasePower(u),fieldCost:FieldCost(u)))k|=Keyword.Rush;
        if(ActiveText(s.Sides[owner].Leader)?.GrantRushVsCharacter is {} leaderGroup && u!=s.Sides[owner].Leader &&
            Effects.Matches(pool[u.Id],u,leaderGroup,basePower:BasePower(u),fieldCost:FieldCost(u)))k|=Keyword.RushCharacter;
        if(s.Sides[owner].Stage is {} stage && ActiveText(stage)?.GrantRushVsCharacter is {} group &&
            u!=s.Sides[owner].Leader && Effects.Matches(pool[u.Id],u,group,basePower:BasePower(u),fieldCost:FieldCost(u)))
            k|=Keyword.RushCharacter;
        if(owner!=s.Owner && m?.OpponentBlocker==true || u.Blocker || u.BlockerThrough>0 && u.BlockerThrough>=s.Turn || u.BattleBlocker || m?.Blocker==true && u.Attached>=(m.MinAttached??0) &&
            s.Sides[owner].Units().Sum(x=>x.Attached)>=(m.MinTotalAttached??0))k|=Keyword.Blocker;
        if(m?.DoubleIfAnother is {} partner && s.Sides.Any(p=>p.Board.Any(x=>x!=u &&
            Effects.Matches(pool[x.Id],x,partner,basePower:BasePower(x)))))k|=Keyword.DoubleAttack;
        if(u.DoubleAttack || u.CombatDouble || u.Attached>=m?.DoubleAttached || m?.DoubleAtZeroCost==true &&
           u.Attached>=(m.MinAttached??0) && AnyZeroCost())k|=Keyword.DoubleAttack;
        if(s.Owner==owner && s.Sides[owner].Hand.Count>=m?.OwnDoubleAtHand)k|=Keyword.DoubleAttack;
        if(u.Banish || u.Attached>=m?.BanishAttached || m?.BanishAtZeroCost==true && AnyZeroCost())k|=Keyword.Banish;
        if(m?.BlockerIfOther is {} other && s.Sides[owner].Field().Any(x=>x!=u && OnBoard(x,owner,other)))k|=Keyword.Blocker;
        if(u!=s.Sides[owner].Leader && s.Sides[owner].Units().Any(src=>ActiveText(src)?.GrantBlockerTo is {} target &&
            Effects.Matches(pool[u.Id],u,target,basePower:BasePower(u),fieldCost:FieldCost(u))))k|=Keyword.Blocker;
        if(s.Sides[owner].Life.Count<=m?.BlockerAtLife)k|=Keyword.Blocker;
        if(!u.Silenced && u.Attached>=pool[u.Id].Modifiers?.AlwaysBlockerDon)k|=Keyword.Blocker;
        if(s.Owner==owner && u==s.Sides[owner].Leader)
            foreach(var ally in s.Sides[owner].Board)k|=ActiveText(ally)?.LeaderTurnKeyword??Keyword.None;
        return k;
    }
    bool OnBoard(Piece u,int seat,Filter? where){
        var c=pool[u.Id];int cost=FieldCost(u);
        return Effects.Matches(c,u,where,Power(u,seat),BasePower(u),cost,where?.Blocker!=null?Keywords(u,seat):null);
    }
    static bool PlayRestricted(Side p,Card c,bool byEffectFromHand=false)=>c.Kind==CardKind.Character &&
        (p.HandDeployLocked || c.Cost>=p.BlockPlayFromCost || byEffectFromHand && c.Modifiers?.PaidHandPlayOnly==true);
    int HandCost(Card card,int seat,bool nextPlay=true)
    {
        int fee=card.Cost;
        if(nextPlay && s.Sides[seat].NextPlayDiscount is {} next && Effects.Matches(card,null,next.Where,card.Power))fee=Math.Max(0,fee-next.Amount);
        foreach(var source in s.Sides[seat].Field()){
            if(source.Silenced || pool[source.Id].Modifiers is not {HandDiscount:{} cut} aura ||
                source.Attached<aura.MinAttached || ActiveText(source)==null)continue;
            if(Effects.Matches(card,null,cut.Where,card.Power))fee=Math.Max(0,fee-cut.Amount);
        }
        if(card.Modifiers?.Discount is not {} d)return fee;
        var p=s.Sides[seat];
        if(d.MinTrashEvents!=null && p.Trash.Count(id=>pool[id].Kind==CardKind.Event)<d.MinTrashEvents)return fee;
        if(p.Life.Count>d.MaxLife || d.LeaderMatches!=null && !OnBoard(p.Leader,seat,d.LeaderMatches) ||
           d.MinEnemyRested!=null && s.Sides[1-seat].Rested+s.Sides[1-seat].Field().Count(u=>u.Rested)<d.MinEnemyRested)return fee;
        if(p.Trash.Count<d.RequiredTrash || d.MaxLeaderPower!=null && Power(p.Leader,seat)>d.MaxLeaderPower || d.RivalLostLife==true && !s.Sides[1-seat].LostLife || p.Total+d.RequiredDeficit>s.Sides[1-seat].Total || d.AfterHandTrash==true && !p.HandTrashed || p.Total<d.MinDon || d.LeaderContains!=null && pool[p.Leader.Id].Name?.Contains(d.LeaderContains,StringComparison.Ordinal)!=true
            || d.Friendly!=null && !p.Board.Any(x=>OnBoard(x,seat,d.Friendly))
            || d.Enemy!=null && !s.Sides[1-seat].Board.Any(x=>OnBoard(x,1-seat,d.Enemy)))return fee;
        return Math.Max(0,fee-d.Amount);
    }
    int HandCounter(Card card,int seat)
    {
        if(card.Kind==CardKind.Stage && ActiveText(s.Sides[seat].Leader)?.StageCounter is int stageGuard)return stageGuard;
        if(card.Modifiers?.CounterIfAllZero is int bonus && s.Sides[seat].Board.Count>0 && s.Sides[seat].Board.All(u=>pool[u.Id].Counter==0))
            return card.Counter+bonus;
        if(card.Kind==CardKind.Character && card.Counter==0 && ActiveText(s.Sides[seat].Leader)?.CounterForZero is {} noCounter &&
            Effects.Matches(card,null,noCounter,card.Power))return 1000;
        if(card.Kind==CardKind.Character)
            foreach(var unit in s.Sides[seat].Board){
                var mod=ActiveText(unit);
                if(card.Counter==0 && mod?.CounterForZero is {} eligible && Effects.Matches(card,null,eligible,card.Power))return 1000;
                if(mod?.CounterAtPower==card.Power && mod.SetCounter is int counter)return counter;
            }
        return card.Counter;
    }
    IEnumerable<Piece> RestOptions(int seat,string? attribute)=>
        s.Sides[seat].Field().Where(u=>CanRest(u) && (attribute==null ||
            u==s.Sides[seat].Leader && pool[u.Id].Attribute==attribute));

    // A single replacement applies to every matching character in this batch.
    // Battle opens only the applicable self-replacement. Replacing a full
    // board on play bypasses this window entirely.
    static bool IsKO(Removal loss)=>loss.Bounce!=true && loss.Bottom!=true && loss.Trash!=true && loss.LifeBottom==null;
    void RemoveBatch(int seat,int[] targets,bool bounce=false,bool bottom=false,bool battle=false,int? trade=null,
        bool trash=false,bool? lifeBottom=null,bool ownEffect=false,int? attacker=null,Pending? source=null,int? defense=null,int? costTarget=null,bool? faceDownLife=null,Pending? afterRemoval=null)
    {
        if(!battle)
            targets=targets.Where(uid=>!ProtectedFromRemoval(seat,Unit(uid),!bounce && !bottom && !trash && lifeBottom==null,source,ownEffect)).ToArray();
        if(!bounce && !bottom && !trash && lifeBottom==null && !battle)
            targets=targets.Where(id=>!KOProtected(seat,Unit(id),true,opposing:!ownEffect)).ToArray();
        if(!ownEffect && !bounce && !bottom && !trash && lifeBottom==null && !battle)
            targets=targets.Where(id=>{
                var unit=Unit(id);
                if(unit.PreventedRivalKO || ActiveText(unit)?.IgnoreFirstRivalKO!=true)return true;
                unit.PreventedRivalKO=true;
                s.Emit("immune",seat,Name(id)+" 使用本回合一次的防止效果击倒",unit.Id,id);
                return false;
            }).ToArray();
        if(targets.Length==0)return;
        var loss=new Removal(seat,targets,bounce?true:null,bottom?true:null,battle?true:null,trade,
            trash?true:null,lifeBottom,ownEffect?true:null,Attacker:attacker,Defense:defense,CostTarget:costTarget,FaceDownLife:faceDownLife,AfterRemoval:afterRemoval);
        // A simultaneous KO may offer replacements to both players. Finish
        // the first player's choices before presenting the other side's.
        if(s.Loss is {} pending){s.Loss=pending with {Next=loss};return;}
        ContinueLoss(loss);
    }
    void ContinueLoss(Removal loss){
        if(loss.Targets.Length==0){
            if(loss.Next!=null)ContinueLoss(loss.Next);
            return;
        }
        List<Choice> offered=[];
        OfferProtection(offered,loss);
        if(offered.Count>0)s.Loss=loss;
        else AcceptLoss(loss);
    }
    void AcceptLoss(Removal loss){
        if(loss.Bottom==true && loss.Targets.Length>=2 && loss.Ordering!=true){
            s.Loss=loss with {Ordering=true};
            return;
        }
        // Only an actual battle KO counts. A replacement may have removed
        // the last target from this batch before the decision reached here.
        if(loss is {Battle:true,Attacker:int attacker,Targets.Length:>0} &&
            s.Sides[1-loss.Seat].Units().FirstOrDefault(u=>u.Uid==attacker) is {} victor)
            Enqueue(1-loss.Seat,victor,Timing.BattleKO);
        foreach(int uid in loss.Targets){
            if(loss.LifeBottom is bool bottom)PutLife(loss.Seat,uid,bottom,enemyEffect:loss.OwnEffect!=true,faceDown:loss.FaceDownLife==true);
            else Remove(loss.Seat,uid,IsKO(loss),trashed:loss.Trash==true,bounce:loss.Bounce==true,
                bottom:loss.Bottom==true,battle:loss.Battle==true,enemyEffect:loss.OwnEffect!=true && loss.Battle!=true);
        }
        if(loss.AfterRemoval!=null)s.Queue.Insert(0,loss.AfterRemoval);
        if(loss.Trade is int self && s.Sides[1-loss.Seat].Board.Any(u=>u.Uid==self) && !KOProtected(1-loss.Seat,Unit(self),true,opposing:false))
            Remove(1-loss.Seat,self,true);
        if(loss.Next!=null)ContinueLoss(loss.Next);
    }
    void OfferProtection(List<Choice> moves,Removal loss)
    {
        int seat=loss.Seat;
        if(loss.SaveTrash!=null){OfferSaveTrash(moves,loss);return;}
        if(loss.Ordering==true){
            foreach(int uid in loss.Targets)
                if(loss.Ordered?.Contains(uid)!=true)moves.Add(new("orderFieldBottom:"+uid,"orderFieldBottom",
                    Name(uid)+$" · 放回牌底，按抽取顺序选第 {(loss.Ordered?.Length??0)+1}/{loss.Targets.Length} 张",Target:uid));
            return;
        }
        var p=s.Sides[seat];
        if(IsKO(loss) && pool[p.Leader.Id].Modifiers?.SaveByDiscard is {Allies:not null})OfferDiscardSaves(moves,loss,p.Leader);
        if(ActiveText(p.Leader)?.SaveByLifeGroup is {} groupByLife && (loss.Battle!=true || pool[p.Leader.Id].Modifiers?.LifeSaveAnyKO==true)
            && loss.OwnEffect!=true && p.Life.Count>0 && !p.NoOwnLifeToHand && !RedirectLife(p,p.Life.Count-1)){
            var covered=loss.Targets.Where(id=>OnBoard(Unit(id),seat,groupByLife)).ToArray();
            if(covered.Length>0)moves.Add(new($"saveAllyByLife:{p.Leader.Uid}","saveAllyByLife",
                "将最上方生命加入手牌，保护 "+string.Join("、",covered.Select(Name)),p.Leader.Uid,Targets:covered));
        }
        if(IsKO(loss) && !p.Leader.Reacted && ActiveText(p.Leader)?.SaveAllyByLife is {} coveredByLife &&
            p.Life.Count>0 && !p.NoOwnLifeToHand && !RedirectLife(p,p.Life.Count-1)){
            var group=loss.Targets.Where(id=>OnBoard(Unit(id),seat,coveredByLife)).ToArray();
            if(group.Length>0)moves.Add(new($"saveAllyByLife:{p.Leader.Uid}","saveAllyByLife",
                "将最上方生命加入手牌，保护 "+string.Join("、",group.Select(Name)),p.Leader.Uid,Targets:group));
        }
        foreach(var source in p.Board){
            bool self=loss.Targets.Contains(source.Uid) && !source.Reacted && !source.Silenced;
            if(IsKO(loss) && p.Total>0 && CanRest(source) && ActiveText(source)?.RestAndReturnForKO is {} koGroup){
                int[] targets=loss.Targets.Where(id=>OnBoard(Unit(id),seat,koGroup)).ToArray();
                if(targets.Length>0)moves.Add(new($"saveReturnDon:{source.Uid}","saveReturnDon",
                    "横置本卡并放回 1 张咚，保护 "+string.Join("、",targets.Select(Name)),source.Uid,Amount:1,Targets:targets));
            }
            if(IsKO(loss) && loss.Targets.Contains(source.Uid) && ActiveText(source)?.ReturnDonOnKO==true && p.Total>0 &&
                (!source.Reacted || pool[source.Id].Modifiers?.OnceDonKO!=true))
                moves.Add(new($"saveReturnDon:{source.Uid}","saveReturnDon","放回 1 张咚代替击倒 "+Name(source.Uid),source.Uid,Amount:1));
            if(loss.Battle==true && source.DiscardShield!=null && loss.Targets.Contains(source.Uid))
                for(int h=0;h<p.Hand.Count;h++)moves.Add(new($"saveBattleDiscard:{source.Uid}:{h}","saveBattleDiscard",
                    $"弃置 {p.Hand[h]} 保护 {Name(source.Uid)}",source.Uid,Hand:h));
            var mod=pool[source.Id].Modifiers;
            if(loss.Battle!=true && loss.OwnEffect!=true && (!source.Reacted || mod?.RepeatLifeSave==true) && p.Life.Count>0 && !p.NoOwnLifeToHand && !RedirectLife(p,p.Life.Count-1) &&
                ActiveText(source)?.SaveByLifeGroup is {} byLife){
                var saved=loss.Targets.Where(uid=>OnBoard(Unit(uid),seat,byLife)).ToArray();
                if(saved.Length>0)moves.Add(new($"saveAllyByLife:{source.Uid}","saveAllyByLife",
                    "将最上方生命加入手牌，保护 "+string.Join("、",saved.Select(Name)),source.Uid,Targets:saved));
            }
            if(loss.Battle!=true && loss.OwnEffect!=true && !source.Reacted && ActiveText(source)?.SaveAllyToLife is {} savedLife)
                foreach(int uid in loss.Targets.Where(uid=>uid!=source.Uid && OnBoard(Unit(uid),seat,savedLife)))
                    moves.Add(new($"saveToLife:{source.Uid}:{uid}","saveToLife","改为将 "+Name(uid)+" 正面加入生命区顶部",source.Uid,Target:uid));
            if(loss.Battle!=true && loss.OwnEffect!=true && !source.Reacted && p.Active>0 && ActiveText(source)?.SaveGroupByRestDon is {} protectGroup){
                int[] protectedGroup=loss.Targets.Where(uid=>OnBoard(Unit(uid),seat,protectGroup)).ToArray();
                if(protectedGroup.Length>0)moves.Add(new($"saveByDon:{source.Uid}:group","saveByDon",
                    "横置 1 张咚保护 "+string.Join("、",protectedGroup.Select(Name)),source.Uid,Cost:1,Targets:protectedGroup));
            }
            if(self && loss.Battle!=true && loss.OwnEffect!=true && IsKO(loss) &&
                mod?.SaveEffectKOByRestDon is int fee && p.Active>=fee && ActiveText(source)!=null)
                moves.Add(new($"saveByDon:{source.Uid}:{fee}","saveByDon",$"横置 {fee} 张咚，代替击倒 "+Name(source.Uid),source.Uid,Cost:fee));
            if(self && loss.Battle!=true && loss.OwnEffect!=true && mod?.SaveByRestingEnemy==true)
                foreach(var rival in s.Sides[1-seat].Board.Where(u=>CanRestByRival(u,source.Id)))
                    moves.Add(new($"saveRestEnemy:{source.Uid}:{rival.Uid}","saveRestEnemy",
                        $"横置对方 {Name(rival.Uid)} 代替 {Name(source.Uid)} 离场",source.Uid,Target:rival.Uid));
            if(self && loss.Battle!=true && loss.OwnEffect!=true && mod?.SaveByBottom is {} payment && ActiveText(source)!=null){
                foreach(var ally in p.Board.Where(u=>u!=source && OnBoard(u,seat,payment)))
                    moves.Add(new($"saveBottom:{source.Uid}:{ally.Uid}","saveBottom",
                        "将 "+Name(ally.Uid)+" 放回牌底，保护 "+Name(source.Uid),source.Uid,Target:ally.Uid));
            }
            if(IsKO(loss) && loss.Targets.Contains(source.Uid) && !source.Silenced && mod?.SaveByLeaderOrStage is string namedStage){
                foreach(var payer in p.Field().Where(u=>CanRest(u) &&
                    (u==p.Leader && (mod.SaveByRestingNamedLeader==null || pool[u.Id].Named(mod.SaveByRestingNamedLeader)) || u==p.Stage && pool[u.Id].Named(namedStage))))
                    moves.Add(new($"saveRest:{source.Uid}:{payer.Uid}","saveRest",
                        $"横置 {payer.Id} 代替击倒 "+Name(source.Uid),source.Uid,Target:payer.Uid));
            }
            if(IsKO(loss) && self && p.Life.Count>0 &&
                (mod?.SaveByLife==true || loss.Battle!=true && mod?.SaveByTopLifeEffect==true)){
                moves.Add(new($"saveLife:{source.Uid}:1","saveLife","弃置最上方生命，保护 "+Name(source.Uid),source.Uid,Amount:1));
                if(p.Life.Count>1 && mod?.SaveByLife==true)moves.Add(new($"saveLife:{source.Uid}:0","saveLife","弃置最下方生命，保护 "+Name(source.Uid),source.Uid));
            }
            if(loss.Battle==true && self && mod?.SaveByTakingLife==true && p.Life.Count>0 && !p.NoOwnLifeToHand && !RedirectLife(p,p.Life.Count-1))
                moves.Add(new($"saveTakingLife:{source.Uid}","saveTakingLife","将最上方生命加入手牌，保护 "+Name(source.Uid),source.Uid));
            if(!(IsKO(loss) && mod?.SaveByDiscard?.AnyKO==true) && mod?.SaveByDiscard?.AllCauses!=true && (loss.Battle==true || loss.OwnEffect==true && mod?.SaveByDiscard?.IncludeOwnEffect!=true) && mod?.Protect?.AnyCause!=true && !(mod?.Protect?.AnyKO==true && IsKO(loss)))continue;
            if(mod?.SaveByDiscard!=null)OfferDiscardSaves(moves,loss,source);
            if(mod?.SaveGroupByBottom is {} bottomFilter && ActiveText(source)!=null)OfferSaveByBottom(moves,loss,source,bottomFilter);
            if(mod?.SaveGroupByDon is {} family && (!source.Reacted || mod.RepeatDonSave==true) && p.Total>=mod.SaveByDonReturn && (ActiveText(source)!=null || mod.UnconditionalDonSave==true && !source.Silenced)){
                int[] groupDon=loss.Targets.Where(id=>OnBoard(Unit(id),seat,family)).ToArray();
                if(groupDon.Length>0)moves.Add(new($"saveReturnDon:{source.Uid}","saveReturnDon",
                    $"放回 {mod.SaveByDonReturn} 张咚，保护 "+string.Join("、",groupDon.Select(Name)),source.Uid,Amount:mod.SaveByDonReturn!.Value,Targets:groupDon));
            }
            else if(mod?.SaveGroupByDon==null && loss.Targets.Contains(source.Uid) && mod?.SaveByDonReturn is int count && p.Total>=count && ActiveText(source)!=null)
                moves.Add(new($"saveReturnDon:{source.Uid}","saveReturnDon",$"放回 {count} 张咚，保护 "+Name(source.Uid),source.Uid,Amount:count));
            if((!source.Reacted || mod?.RepeatPowerSave==true) && ActiveText(source)?.SaveAllBySelfPower is {} group){
                int[] powerGroup=loss.Targets.Where(uid=>OnBoard(Unit(uid),seat,group)).ToArray();
                if(powerGroup.Length>0)moves.Add(new($"saveAllPower:{source.Uid}","saveAllPower",
                    Name(mod?.ChargeLeaderForSave==true?p.Leader.Uid:source.Uid)+" 本回合力量 -2000，保护 "+string.Join("、",powerGroup.Select(Name)),source.Uid,Targets:powerGroup));
            }
            if(self && mod?.SaveByPower is int penalty)
                moves.Add(new($"savePower:{source.Uid}","savePower",Name(source.Uid)+$" 本回合力量 -{penalty}，代替离场",source.Uid,Amount:penalty));
            if(ActiveText(source)?.Protect is not {} ability || ability.OnlyKO==true && !IsKO(loss))continue;
            int[] covered=loss.Targets.Where(id=>(ability.SelfOnly!=true || source.Uid==id) && (ability.OthersOnly!=true || source.Uid!=id) && OnBoard(Unit(id),seat,ability.Where)).ToArray();
            if(covered.Length==0)continue;
            string text=" · 保护 "+string.Join("、",covered.Select(Name));
            void Add(string label,int target,int cost=0)=>moves.Add(new($"protect:{source.Uid}:{target}:{cost}",
                "protect",label+text,source.Uid,Target:target,Cost:cost,Targets:covered));
            if(ability.Cost==ProtectBy.ReturnSelf){
                foreach(int uid in covered)moves.Add(new($"protect:{source.Uid}:{uid}:0","protect",
                    "收回 "+Name(source.Uid)+" 保护 "+Name(uid),source.Uid,Target:uid,Targets:[uid]));
            }else if(ability.Cost==ProtectBy.KnockOutSelf)Add("改为击倒 "+Name(source.Uid),source.Uid);
            else if(ability.Cost==ProtectBy.FlipTopLife){
                if(p.Life.Count>0 && !FaceUp(p,p.Life.Count-1))Add("改为翻开最上方 1 张生命",source.Uid);
            }else if(ability.Cost==ProtectBy.TrashSelfDraw)Add("改为弃置 "+Name(source.Uid)+" 并抽 1 张",source.Uid);
            else if(ability.Cost==ProtectBy.TrashSelf)Add("改为弃置 "+Name(source.Uid),source.Uid);
            else if(ability.Cost==ProtectBy.RestSelf){
                if(CanRest(source))Add("改为横置 "+Name(source.Uid),source.Uid);
            }else if(ability.Cost==ProtectBy.RestCharacterOnce){
                if(!source.Reacted)foreach(var u in p.Board.Where(CanRest))Add($"改为横置 {u.Id} #{u.Uid}",u.Uid);
            }else if(ability.Cost==ProtectBy.RestPair){
                OfferRestPairSave(moves,loss,source,covered);
            }else if(ability.Cost==ProtectBy.RestCard){
                if(p.Active>0)Add("改为横置 1 张咚",-1,1);
                foreach(var u in RestOptions(seat,null))Add($"改为横置 {u.Id} #{u.Uid}",u.Uid);
            }
        }
        OfferBatchReplacement(moves,loss);
        OfferSaveTrash(moves,loss);
        if(IsKO(loss) && p.Stage is {} stage && ActiveText(stage)?.SaveFromStage is {} guard){
            int[] protectedCards=loss.Targets.Where(id=>OnBoard(Unit(id),seat,guard)).ToArray();
            if(protectedCards.Length>0)moves.Add(new($"saveStage:{stage.Uid}","saveStage","弃置舞台保护 "+string.Join("、",protectedCards.Select(Name)),stage.Uid,Targets:protectedCards));
        }
        if(moves.Count>0)moves.Add(new("decline:protect","decline","不替代，结算原效果"));
    }
    void Protect(Choice a,Removal loss)
    {
        int who=loss.Seat;
        s.Loss=null;
        var remaining=loss.Targets;
        if(loss.Ordering==true){
            // Emit public leave-field events in stable order, then apply the
            // owner's private choice without exposing it through those events.
            ResolveBatchOrder(loss,a.Target);
            Continue(s.Resume);
            return;
        }
        if(loss.CostTarget!=null && a.Kind!="decline")s.Flow=null;
        if(a.Kind=="saveToLife"){
            Unit(a.Source).Reacted=true;
            PutLife(who,a.Target,false);
            ContinueLoss(loss with {Targets=remaining.Where(uid=>uid!=a.Target).ToArray()});
        }else if(a.Kind=="saveTrash"){SaveWithTrash(a,loss);
        }else if(a.Kind=="saveBattleDiscard"){
            string discarded=DiscardForEffect(who,a.Hand,Unit(a.Source).DiscardShield);
            s.Emit("discard",who,"弃置 "+discarded+" 代替战斗击倒",discarded,a.Source);
            ContinueLoss(loss with {Targets=remaining.Where(uid=>uid!=a.Source).ToArray()});
        }else if(a.Kind=="saveStage"){
            MoveStage(who,false);
            ContinueLoss(loss with {Targets=remaining.Except(a.Targets!).ToArray()});
        }else if(a.Kind=="saveReturnDon"){
            var saver=Unit(a.Source);var text=pool[saver.Id].Modifiers!;
            if(text.RestAndReturnForKO!=null)RestUnit(who,saver);
            else if(text.OnceDonKO==true || a.Targets!=null && text.RepeatDonSave!=true)saver.Reacted=true;
            ReturnDonCards(who,who,a.DonIds!);
            ContinueLoss(loss with {Targets=remaining.Except(a.Targets??[a.Source]).ToArray()});
        }else if(a.Kind=="saveAllyByLife"){
            if(pool[Unit(a.Source).Id].Modifiers?.RepeatLifeSave!=true)Unit(a.Source).Reacted=true;
            TakeLife(who,false);
            ContinueLoss(loss with {Targets=remaining.Except(a.Targets!).ToArray()});
        }else if(a.Kind=="saveTakingLife"){
            Unit(a.Source).Reacted=true;TakeLife(who,false);
            ContinueLoss(loss with {Targets=remaining.Where(uid=>uid!=a.Source).ToArray()});
        }else if(a.Kind=="savePair"){
            if(a.Target>=0)RestUnit(who,Unit(a.Target));
            if(a.Amount>=0)RestUnit(who,Unit(a.Amount));
            ContinueLoss(loss with {Targets=remaining.Except(a.Targets!).ToArray()});
        }else if(a.Kind=="saveAllPower"){
            var provider=Unit(a.Source);if(pool[provider.Id].Modifiers?.RepeatPowerSave!=true)provider.Reacted=true;
            var payer=pool[provider.Id].Modifiers?.ChargeLeaderForSave==true?s.Sides[who].Leader:provider;
            payer.TurnPower-=2000;
            s.Emit("power",who,payer.Id+" 本回合力量 -2000，阻止离场",payer.Id,payer.Uid,amount:-2000);
            ContinueLoss(loss with {Targets=remaining.Except(a.Targets!).ToArray()});
        }else if(a.Kind=="saveGroup"){
            Unit(a.Source).Reacted=true;
            foreach(int id in a.Targets!){
                var ally=Unit(id);ally.TurnPower-=1000;
                s.Emit("power",who,ally.Id+" 留场，本回合力量 -1000",ally.Id,id,amount:-1000);
            }
            ContinueLoss(loss with {Targets=remaining.Except(a.Targets!).ToArray()});
        }else if(a.Kind=="saveByDon"){
            // Apply already paid the selected DON!!; the rest of the batch still resolves.
            Unit(a.Source).Reacted=true;
            ContinueLoss(loss with {Targets=remaining.Except(a.Targets??[a.Source]).ToArray()});
        }else if(a.Kind=="saveRestEnemy"){
            Unit(a.Source).Reacted=true;
            RestUnit(1-who,Unit(a.Target),causedBy:who,source:Unit(a.Source).Id);
            ContinueLoss(loss with {Targets=remaining.Where(uid=>uid!=a.Source).ToArray()});
        }else if(a.Kind=="saveAllyBottom"){
            Remove(who,a.Target,false,bottom:true);
            ContinueLoss(loss with {Targets=remaining.Except(a.Targets!).Where(uid=>uid!=a.Target).ToArray()});
        }else if(a.Kind=="saveBottom"){
            Unit(a.Source).Reacted=true;
            Remove(who,a.Target,false,bottom:true);
            ContinueLoss(loss with {Targets=remaining.Where(uid=>uid!=a.Source && uid!=a.Target).ToArray()});
        }else if(a.Kind=="saveRestOnce"){
            Unit(a.Source).Reacted=true;
            RestUnit(who,Unit(a.Target));
            ContinueLoss(loss with {Targets=remaining.Where(uid=>uid!=a.Source).ToArray()});
        }else if(a.Kind=="saveDiscard")SaveByDiscard(a,loss);
        else if(a.Kind=="saveRest"){
            RestUnit(who,s.Sides[who].Field().Single(u=>u.Uid==a.Target));
            ContinueLoss(loss with {Targets=remaining.Where(uid=>uid!=a.Source).ToArray()});
        }
        else if(a.Kind is "saveLife" or "savePower"){
            var saved=Unit(a.Source);
            saved.Reacted=true;
            if(a.Kind=="saveLife")TrashLife(who,a.Amount==1?s.Sides[who].Life.Count-1:0);
            else{
                saved.TurnPower-=a.Amount;
                s.Emit("power",who,saved.Id+$" 留场，本回合力量 -{a.Amount}",saved.Id,saved.Uid,amount:-a.Amount);
            }
            ContinueLoss(loss with {Targets=remaining.Where(x=>x!=a.Source).ToArray()});
        }else if(a.Kind=="protect"){
            remaining=remaining.Except(a.Targets!).ToArray();
            var mod=pool[Unit(a.Source).Id].Modifiers!.Protect!;
            if(mod.Cost==ProtectBy.RestCharacterOnce)Unit(a.Source).Reacted=true;
            if(mod.Cost==ProtectBy.ReturnSelf){
                remaining=remaining.Where(uid=>uid!=a.Source).ToArray();
                Remove(who,a.Source,false,bounce:true);
            }else if(mod.Cost is ProtectBy.KnockOutSelf or ProtectBy.TrashSelfDraw or ProtectBy.TrashSelf){
                // A board wipe may also include the card paying for the replacement.
                // Never try to remove that same field instance a second time.
                remaining=remaining.Where(uid=>uid!=a.Source).ToArray();
                Remove(who,a.Source,mod.Cost==ProtectBy.KnockOutSelf,trashed:mod.Cost is ProtectBy.TrashSelfDraw or ProtectBy.TrashSelf);
                if(mod.Cost==ProtectBy.TrashSelfDraw)Draw(who,1);
            }else if(mod.Cost==ProtectBy.FlipTopLife)ExposeLife(who,true);
            else if(a.Target>=0)RestUnit(who,s.Sides[who].Field().Single(u=>u.Uid==a.Target));
            ContinueLoss(loss with {Targets=remaining});
        }else AcceptLoss(loss);
        Continue(s.Resume);
    }
}
