namespace CardLab;

internal sealed partial class Referee
{
    static string Pop(List<string> list,int i=-1)
    {
        if(i<0)i=list.Count-1;
        string id=list[i];list.RemoveAt(i);return id;
    }
    // Public, deterministic conclusions. The actor may see the same ruling
    // before committing the action. Neither helper consults a hidden card.
    (int Winner,string Reason)? BlockResult()=>
        s.Sides.Any(side=>side.Life.Count==0) &&
        s.Sides[s.Owner].Board.Any(u=>ActiveText(u)?.BlockWin==true)
            ? (s.Owner,"blockWin") : null;
    (int Winner,string Reason)? AcceptedDamageResult()=>
        s.Sides[s.DamagedSeat].Life.Count==0 ? (1-s.DamagedSeat,"damage") : null;

    void Win(int seat,string reason,bool atEnd=false)
    {
        if(reason=="deckOut" && pool[s.Sides[1-seat].Leader.Id].Modifiers?.DelayDeckOut==true && !atEnd){
            if(s.Sides[1-seat].DeckOutPending)return;
            s.Sides[1-seat].DeckOutPending=true;
            s.Emit("pendingDeckOut",1-seat,"牌库耗尽，将在本回合结束时判负");return;
        }
        if(reason=="deckOut" && pool[s.Sides[1-seat].Leader.Id].Modifiers?.DeckOutWin==true){
            seat=1-seat;reason="deckOutWin";
        }
        s.Winner=seat;s.Phase="finished";s.Reason=reason;s.Actor=-1;
        s.Emit("win",seat,reason=="deckOutWin"?"己方牌库耗尽，依领袖规则获胜":reason=="deckOut"?"对方牌库耗尽，获胜":reason=="blockWin"?"零生命时对方发动阻挡，效果获胜":"零生命受到伤害，获胜");
    }
    void Draw(int seat,int n,bool byEffect=true)
    {
        var p=s.Sides[seat];
        if(byEffect && seat==s.Actor && p.OwnEffectDrawLocked){
            s.Emit("drawBlocked",seat,"本回合不能通过己方效果抽牌");return;
        }
        if(byEffect && n>0)NotifyCharacters(seat,Timing.EffectDraw);
        s.Emit("draw",seat,$"抽 {Math.Min(n,p.Draw.Count)} 张",amount:Math.Min(n,p.Draw.Count));
        for(int i=0;i<n && p.Draw.Count>0;i++){
            var id=Pop(p.Draw);p.Hand.Add(id);
            if(p.RivalTop){(p.PrivatelySeen??=[]).Add(id);p.RivalTop=false;}
            if(p.PublicTop){
                (p.ShownHand??=[]).Add(id);p.PublicTop=false;
                s.Emit("knownDraw",seat,"已公开的牌顶 "+id+" 加入手牌",id);
            }
            p.KnownTop=Math.Max(0,p.KnownTop-1);
            p.KnownBottom=Math.Min(p.KnownBottom,p.Draw.Count);
            s.Emit("privateDraw",seat,"抽到 "+id,id,audience:seat);
            if(p.Draw.Count==0){Win(1-seat,"deckOut");return;}
        }
    }
    public void Start(Deck[] decks,int first,bool uniqueDon=true)
    {
        s.Owner=s.Actor=first;
        for(int i=0;i<2;i++){
            var p=s.Sides[i];
            p.Leader=new(i+1,decks[i].Leader,0);
            p.StartingDeck=Side.MainDeckCounts(decks[i]);
            if(uniqueDon)p.Bind(new DonPool(i,pool[p.Leader.Id].DonDeckSize??10));
            p.Draw=[..decks[i].Cards];s.Shuffle(p.Draw);
            Draw(i,5,false);
        }
    }
    void Ready(int seat)
    {
        s.Turn++;s.Owner=s.Actor=seat;s.Phase="main";
        if(pool[s.Sides[seat].Leader.Id].DonDeckSize!=null)s.Sides[seat].TurnsTaken++;
        var p=s.Sides[seat];
        s.Emit("turn",seat,$"第 {(s.Turn+1)/2} 轮 · 回合开始");
        if(At(pool[p.Leader.Id],Timing.Start)!=null){
            Enqueue(seat,p.Leader,Timing.Start);
            if(s.Queue.Count>0){Continue("refresh");return;}
        }
        Refresh(seat);
    }
    void Refresh(int seat)
    {
        var p=s.Sides[seat];s.Phase="main";s.Actor=seat;
        foreach(var u in p.Field()){
            if(u.Frozen || SkipStageRefresh(u,seat))s.Emit("frozen",seat,u.Id+" 跳过本次刷新重置",u.Id,u.Uid);
            else u.Rested=false;
            u.Frozen=false;u.Used=false;
            if(p.Don is {} supply)supply.Move(s,seat,"attached","rested",supply.Ids("attached",u.Uid),source:u.Uid);
            else {p.Rested+=u.Attached;u.Attached=0;}
        }
        if(p.Don is {} ready)ready.Refresh(s,seat);
        else {p.Active+=p.Rested;p.Rested=0;}
        if(s.Turn>1) Draw(seat,1,false);
        if(s.Winner>=0)return;
        int n=Math.Min(p.DonCapacity-p.Total,s.Turn==1?1:2);
        bool attach=n>0 && p.Total>0 && pool[p.Leader.Id].Modifiers?.AttachOnDonPhase==true && !p.Leader.Silenced;
        if(p.Don is {} deck){
            int[] drawn=deck.Ids("deck").Take(n).ToArray();
            deck.Move(s,seat,"deck","active",drawn);
            if(attach)deck.Move(s,seat,"active","attached",[drawn[0]],target:p.Leader.Uid);
        }
        else {p.Active+=n;if(attach){p.Active--;p.Leader.Attached++;}}
        s.Emit("refresh",seat,$"补 {n} 咚，可用 {p.Active} 咚",amount:n);
        if(p.RestAtMain>0){
            int amount=Math.Min(p.Active,p.RestAtMain);p.RestAtMain=0;
            if(amount>0){s.OtherDecision=new(seat,Operation.RestNextMain,amount);Continue("main");}
        }
    }
    void Mulligan(int seat,bool replace)
    {
        if(replace){
            Mine.Draw.AddRange(Mine.Hand);Mine.Hand.Clear();
            s.Shuffle(Mine.Draw);Draw(seat,5,false);
        }
        if(seat==s.Owner){s.Actor=1-seat;return;}
        foreach(var p in s.Sides)
            for(int i=0;i<pool[p.Leader.Id].Life;i++) p.Life.Add(Pop(p.Draw));
        Enqueue(s.Owner,s.Sides[s.Owner].Leader,Timing.Opening);
        Enqueue(1-s.Owner,s.Sides[1-s.Owner].Leader,Timing.Opening);
        if(s.Queue.Count>0)Continue("opening");
        else Ready(s.Owner);
    }
    void Pay(int seat,int n,int[]? ids)
    {
        if(n==0)return;
        var p=s.Sides[seat];
        if(p.Don is {} poolDon)poolDon.Move(s,seat,"active","rested",ids!);
        else {p.Active-=n;p.Rested+=n;}
        s.Emit("pay",seat,$"支付 {n} 咚",amount:n);
    }
    void Remove(int seat,int uid,bool ko,bool trashed=false,bool bounce=false,bool life=false,bool bottom=false,bool battle=false,bool enemyEffect=false)
    {
        var p=s.Sides[seat];
        Piece u=p.Board.Single(t=>t.Uid==uid);
        bool allyKO=ko && At(pool[p.Leader.Id],Timing.MatchingAllyKO)?.Plan?.OnLeave is {} onKO && OnBoard(u,seat,onKO);
        int attached=u.Attached;
        if(p.Don is {} supply)supply.Move(s,seat,"attached","rested",supply.Ids("attached",u.Uid),source:u.Uid);
        else p.Rested+=attached;
        p.Board.Remove(u);
        if(pool[u.Id].Modifiers?.SilenceAlliesExcept!=null)UpdateSilence(p);
        if(bounce){p.Hand.Add(u.Id);(p.ShownHand??=[]).Add(u.Id);}
        else if(bottom){p.Draw.Insert(0,u.Id);p.KnownBottom++;}
        else if(!life)p.Trash.Add(u.Id);
        // A KO trigger can pause the declaration before the block window.
        // No observer may dereference an attacker/target that has already left.
        if(s.Fight?.To==uid || s.Fight?.From==uid)s.Fight=null;
        s.Emit(ko?"ko":life?"toLife":bottom?"toBottom":bounce?"returned":trashed?"trashed":"replaceOut",seat,u.Id+(ko?" 被击倒":life?" 放到生命区":bottom?" 放到牌库底":bounce?" 被收回手牌":trashed?" 已弃置":" 被替换")+$"，返还 {attached} 横置咚",u.Id,uid,amount:attached);
        if(!battle && (ko || bounce || trashed || bottom || life)){
            int cause=enemyEffect?1-seat:seat;
            if(At(pool[s.Sides[cause].Leader.Id],Timing.OwnEffectLeave)!=null &&
                !s.Queue.Any(q=>q.Owner==cause && q.Ability.When==Timing.OwnEffectLeave))
                LeaderResponse(cause,Timing.OwnEffectLeave);
            NotifyCharacters(cause,Timing.OwnEffectLeave);
            if(bounce && enemyEffect)NotifyCharacters(cause,Timing.EnemyBounced);
        }
        if(ko)Enqueue(seat,u,Timing.KnockedOut,attached);
        if(allyKO && (At(pool[p.Leader.Id],Timing.MatchingAllyKO)?.Plan?.Once!=true || !s.Queue.Any(q=>q.Owner==seat && q.Ability.When==Timing.MatchingAllyKO)))Enqueue(seat,p.Leader,Timing.MatchingAllyKO);
        if(ko && !battle && (enemyEffect || At(pool[u.Id],Timing.EffectKO)?.Plan?.EnemyEffectOnly!=true))
            Enqueue(seat,u,Timing.EffectKO,attached);
        if(ko)foreach(int who in new[]{s.Owner,1-s.Owner}){
            Enqueue(who,s.Sides[who].Leader,Timing.AnyKO);
            foreach(var unit in s.Sides[who].Board)
                if(!s.Queue.Any(q=>q.Uid==unit.Uid && q.Ability.When==Timing.AnyKO))Enqueue(who,unit,Timing.AnyKO);
        }
        if(ko){p.CharacterKO=true;NotifyCharacters(1-seat,Timing.EnemyKO);}
        if(ko && !s.Queue.Any(q=>q.Uid==s.Sides[1-seat].Leader.Uid && q.Ability.When==Timing.EnemyKO))
            LeaderResponse(1-seat,Timing.EnemyKO);
        if(ko && pool[u.Id].Power>=At(pool[p.Leader.Id],Timing.DamageOrKO)?.Plan?.KOOriginalMinPower)AfterDamage(seat);
        if(At(pool[p.Leader.Id],Timing.AllyLeaves)?.Plan?.OnLeave is {} filter &&
            (ko || enemyEffect || At(pool[p.Leader.Id],Timing.AllyLeaves)?.Plan?.EnemyEffectOnly!=true) &&
            OnBoard(u,seat,filter) && !s.Queue.Any(q=>q.Uid==p.Leader.Uid))
            Enqueue(seat,p.Leader,Timing.AllyLeaves);
        if(p.Stage is {} stage && At(pool[stage.Id],Timing.AllyLeaves)?.Plan is {OnLeave:{} stageFilter} reaction &&
            (enemyEffect || reaction.EnemyEffectOnly==false && !battle && (ko || bounce || trashed || bottom || life)) &&
            OnBoard(u,seat,stageFilter) && !s.Queue.Any(q=>q.Uid==stage.Uid))Enqueue(seat,stage,Timing.AllyLeaves);
    }
    Piece? FindSource(Pending q)=>s.Sides[q.Owner].Field().FirstOrDefault(u=>u.Uid==q.Uid);
    void NotifyDonReturned(int seat,int causedBy,int count){
        foreach(var reacting in s.Sides[seat].Units()){
            if(count<At(pool[reacting.Id],Timing.ReturnedDon)?.Plan?.MinReturned)continue;
            if(causedBy!=seat && At(pool[reacting.Id],Timing.ReturnedDon)?.Plan?.OwnReturnOnly==true)continue;
            Enqueue(seat,reacting,Timing.ReturnedDon);
        }
    }
    bool OnPlaySuppressed(Side p)=>p.OnPlayLocked || ActiveText(p.Leader)?.SuppressOwnOnPlay==true;
    bool CanQueue(int seat,Piece unit,Ability a,int? previousAttached=null)=>
        !unit.Silenced && (a.When!=Timing.Played || !OnPlaySuppressed(s.Sides[seat])) &&
        (a.Plan?.Once!=true || !(a.When==Timing.DamageOrKO?unit.DamagedOnce:unit.Reacted)) &&
        Enabled(seat,a,previousAttached??unit.Attached) &&
        (a.Plan?.SourceMinPower==null || Power(unit,seat)>=a.Plan.SourceMinPower) &&
        (a.Plan?.UniqueName!=true || !s.Sides[seat].Board.Any(u=>u!=unit && pool[u.Id].SameName(pool[unit.Id])));
    void Enqueue(int seat,Piece unit,Timing timing,int? previousAttached=null,int? rival=null,string? playedBy=null,bool fromTrash=false)
    {
        if(timing==Timing.Played)UpdateSilence(s.Sides[seat]);
        if(timing==Timing.Played && pool[unit.Id].Kind==CardKind.Character)
        {
            if(ActiveText(s.Sides[seat].Leader)?.CharactersEnterRested==true)unit.Rested=true;
            foreach(var ally in s.Sides[seat].Units())
                if(At(pool[ally.Id],Timing.OwnEntry)?.Plan is {OnEntry:{} target} entry && (entry.EntryFromTrash!=true || fromTrash) && OnBoard(unit,seat,target) &&
                    (entry.Once!=true || !s.Queue.Any(p=>p.Uid==ally.Uid && p.Ability.When==Timing.OwnEntry)))
                    Enqueue(seat,ally,Timing.OwnEntry);
            var rivalLeader=s.Sides[1-seat].Leader;
            if(At(pool[rivalLeader.Id],Timing.EnemyEntry)?.Plan?.EntryCostOrCharacterEffect is int threshold &&
                (pool[unit.Id].Cost>=threshold || playedBy!=null && pool[playedBy].Kind==CardKind.Character) &&
                !s.Queue.Any(p=>p.Uid==rivalLeader.Uid && p.Ability.When==Timing.EnemyEntry))
                Enqueue(1-seat,rivalLeader,Timing.EnemyEntry);
            foreach(var observer in s.Sides[1-seat].Board)
                if(At(pool[observer.Id],Timing.EnemyEntry)!=null && !s.Queue.Any(q=>q.Uid==observer.Uid && q.Ability.When==Timing.EnemyEntry))
                    Enqueue(1-seat,observer,Timing.EnemyEntry);
        }
        if(At(pool[unit.Id],timing) is {} a && CanQueue(seat,unit,a,previousAttached))
        {
            // The active player's on-play effect precedes reactions such as Sugar.
            int pos=timing==Timing.Played && seat==s.Owner?s.Queue.FindIndex(q=>q.Ability.When==Timing.EnemyEntry):-1;
            if(pos>=0)
                s.Queue.Insert(pos,new(seat,unit.Uid,unit.Id,a,rival));
            else s.Queue.Add(new(seat,unit.Uid,unit.Id,a,rival));
        }
    }
    void LeaderResponse(int seat,Timing timing)
    {
        var leader=s.Sides[seat].Leader;
        int before=s.Queue.Count;
        Enqueue(seat,leader,timing);
        // The turn player resolves simultaneous triggers first. An ongoing
        // Event or its private choice window always finishes before this.
        if(s.Queue.Count>before && seat==s.Owner && before>0 && s.Queue[0].Owner!=seat){
            var response=s.Queue[before];s.Queue.RemoveAt(before);s.Queue.Insert(0,response);
        }
    }
    void Resolve(int seat,Ability a,int target,int[]? donIds=null,string? source=null)
    {
        var p=s.Sides[seat];
        switch(a.Op){
            case Operation.Draw: Draw(seat,a.Amount);break;
            case Operation.CombatBoost: Boost(seat,a.Amount);break;
            case Operation.TurnBoost:
                Unit(target).TurnPower+=a.Amount;
                s.Emit("power",seat,$"{Name(target)} 本回合 +{a.Amount}",target:target,amount:a.Amount);break;
            case Operation.KnockOut: RemoveBatch(1-seat,[target]);break;
            case Operation.Rest: RestUnit(1-seat,Unit(target),causedBy:seat,source:source);if(Unit(target).Rested)s.Emit("rest",seat,"横置 "+Name(target),target:target);break;
            case Operation.ReadyDon:
                int n=Math.Min(a.Amount,p.Rested);
                if(p.Don is {} supply)supply.Move(s,seat,"rested","active",donIds??supply.Ids("rested").Take(n).ToArray());
                else {p.Active+=n;p.Rested-=n;}
                s.Emit("readyDon",seat,$"重置 {n} 咚",amount:n);break;
            default: throw new InvalidOperationException();
        }
    }
    void Continue(string next)
    {
        if(s.Winner>=0)return;
        s.Resume=next;
        if(s.LifeLook!=null){s.Actor=s.LifeLook.Viewer;s.Phase="effect";return;}
        if(s.LifeSort!=null){s.Actor=s.LifeSort.Seat;s.Phase="effect";return;}
        if(s.RestWindows is [var rest,..]){s.Actor=rest.Seat;s.Phase="effect";return;}
        if(s.OtherDecision!=null){s.Actor=s.OtherDecision.Seat;s.Phase="effect";return;}
        if(s.Loss is {} loss){s.Actor=loss.Seat;s.Phase="effect";return;}
        if(s.Look is {} look){s.Actor=look.Effect.Owner;s.Phase="effect";return;}
        if(s.Flow is {} step){s.Actor=step.Effect.Owner;s.Phase="effect";return;}
        // Both the DON and hand thresholds use the post-Event state.
        if(s.EventUser is int user && !s.Queue.Any(q=>q.Owner==user && q.Uid<0)){
            s.EventUser=null;
            LeaderResponse(user,Timing.OwnEvent);
            foreach(var ally in s.Sides[user].Board)Enqueue(user,ally,Timing.OwnEvent);
        }
        s.Queue.RemoveAll(q=>q.Ability.When is Timing.LeaderBattle or Timing.OwnEntry or Timing.OwnTrigger or Timing.LifeLeaves or Timing.EnemyEventOrTrigger or Timing.EnemyBounced or Timing.RivalLostLife or Timing.OwnEffectRest or Timing.OwnEffectLeave or Timing.OwnDiscard or Timing.AnyKO or Timing.EnemyEntry or Timing.OwnEvent or Timing.EffectDraw or Timing.LifeToHand or Timing.EitherTrigger or Timing.OpponentAttack or Timing.Played or Timing.Rested or Timing.EnemyEventOrBlock or Timing.Blocked or Timing.AfterCharacterBattle or Timing.ReturnedDon or Timing.EnemyEvent or Timing.EnemyBlock &&
            (FindSource(q) is not {Silenced:false}));
        if(s.Queue.Count>0){
            s.Actor=s.Queue[0].Owner;s.Phase="effect";return;
        }
        switch(next){
        case "opening":Ready(s.Owner);break;
        case "refresh":Refresh(s.Owner);break;
        case "finishTurn":
            foreach(int empty in new[]{s.Owner,1-s.Owner})if(s.Sides[empty].DeckOutPending){Win(1-empty,"deckOut",atEnd:true);return;}
            s.Sides[s.Owner].HandDeployLocked=false;
            // This lock belongs to the affected side and lasts through that
            // side's end-of-turn effects, including any plays they produce.
            s.Sides[s.Owner].OnPlayLocked=false;
            foreach(var side in s.Sides){side.NoOwnLifeToHand=false;side.CharacterReadyDonLocked=false;side.BlockPlayFromCost=null;side.PaidPlayLocked=false;side.HighestEvent=0;side.LeaderTargetLocked=false;side.BlockersLocked=false;side.HandTrashed=false;side.LostLife=false;side.CharacterKO=false;side.OwnEffectDrawLocked=false;side.NextPlayDiscount=null;}
            foreach(var p in s.Sides)foreach(var u in p.Field()){
                u.TurnPower=0;u.TurnBase=null;u.Rush=false;
                u.PreventedRivalKO=false;u.DiscardShield=null;u.SavedOnce=false;u.Blocker=false;u.NoBlock=false;u.AttackActive=false;u.BattledCharacter=false;u.GivenThisTurn=0;u.BlockAttackThroughCost=null;u.Reacted=false;u.DoubleAttack=false;u.Banish=false;u.KOShield=false;
                u.TurnCost=0;u.Silenced=false;u.Unblockable=false;u.CharacterRush=false;u.ExtraAttribute=null;u.DamagedOnce=false;
                ExpireDurations(p,u);
            }
            foreach(var p in s.Sides)UpdateSilence(p);
            if(s.ExtraTurns>0){s.ExtraTurns--;Ready(s.Owner);}
            else Ready(1-s.Owner);
            break;
        case "counter":case "block":
            if(s.Fight==null || !s.Sides[1-s.Owner].Units().Any(u=>u.Uid==s.Fight.To)){
                ClearBattleBonuses();
                s.Emit("cancel",s.Owner,"目标离场，战斗结束");s.Fight=null;Continue("main");
            }else {s.Actor=1-s.Owner;s.Phase=next;}
            break;
        case "damage": Damage();break;
        case "lifeTrigger":s.Actor=s.DamagedSeat;s.Phase="trigger";break;
        case "main":
            if(ResolveBattleDeparture()){Continue("main");return;}
            s.Phase="main";s.Actor=s.Owner;break;
        default:throw new InvalidOperationException(next);
        }
    }
    void Play(Choice a,int seat)
    {
        var p=Mine;
        var c=pool[LeaveHand(p,a.Hand)];
        if(c.Kind==CardKind.Event){
            p.Trash.Add(c.Id);
            var main=At(c,Timing.Main)!;
            if(main.Plan!=null)Schedule(seat,-1,c,main);
            else Resolve(seat,main,a.Target);
            EnemyResponds(seat,originalCost:c.Cost);
        }else{
            if(a.Kind=="replace")Remove(seat,a.Target,false);
            var u=new Piece(s.Next++,c.Id,s.Turn){Pool=p.Don};
            if(c.Kind==CardKind.Stage){
                if(p.Stage is {} prior){p.Trash.Add(prior.Id);s.Emit("stageOut",seat,"替换场地 "+prior.Id,prior.Id);}
                p.Stage=u;
            }else p.Board.Add(u);
            s.Emit("enter",seat,c.Id+" 进入场上",c.Id,u.Uid);
            Enqueue(seat,u,Timing.Played);
            FromHandEntry(seat,c,paid:true);
        }
        Continue("main");
    }
    void Boost(int seat,int n)
    {
        s.Fight=s.Fight! with {Boost=s.Fight.Boost+n};
        s.Emit("boost",seat,$"防御力增加 {n}，当前 {Power(Unit(s.Fight.To),seat)}",target:s.Fight.To,amount:n);
    }
    void CombatResult()
    {
        int seat=1-s.Owner;
        var fight=s.Fight!;var from=Unit(fight.From);var to=Unit(fight.To);
        bool protectedByRule=KOProtected(seat,to,false);
        bool combatDouble=from.CombatDouble;
        int attack=Power(from,s.Owner),defense=Power(to,seat);
        s.Emit("combat",s.Owner,$"{attack} 对 {defense} · "+(attack>=defense?"命中":"守住"),from.Id,from.Uid,to.Uid,attack-defense);
        s.Fight=null;
        ClearBattleBonuses();
        if(to!=s.Sides[seat].Leader){
            from.BattledCharacter=true;
            Enqueue(s.Owner,from,Timing.AfterCharacterBattle,rival:to.Uid);
            if(At(pool[to.Id],Timing.AfterCharacterBattle)?.Plan?.Steps[0].Op==Operation.TradeKO && from!=s.Sides[s.Owner].Leader)
                Enqueue(seat,to,Timing.AfterCharacterBattle,rival:from.Uid);
            if(attack>=defense){
                if(protectedByRule)s.Emit("immune",seat,to.Id+" 不会被战斗击倒",to.Id,to.Uid);
                else RemoveBatch(seat,[to.Uid],battle:true,attacker:from.Uid,defense:defense);
            }
            Continue("main");return;
        }
        if(attack<defense){Continue("main");return;}
        int life=s.Sides[seat].Life.Count;

        var k=Keywords(from,s.Owner);
        s.Damage=Math.Min(life,combatDouble || k.HasFlag(Keyword.DoubleAttack)?2:1);
        s.Banish=fight.Banish==true || k.HasFlag(Keyword.Banish);
        BeginDamage(from);
    }
    void Damage(Piece? attacker=null)
    {
        int seat=s.DamagedSeat;
        var p=s.Sides[seat];
        // A trigger can spend the last Life before Double Attack resumes.
        // This is still one hit. Only a new damage event checks for defeat.
        while(s.Damage>0 && p.Life.Count>0){
            bool known=PublicLife(p,p.Life.Count-1);
            bool replace=RedirectLife(p,p.Life.Count-1);
            s.Damage--;string id=PopLife(p,p.Life.Count-1,damage:true);
            if(At(pool[p.Leader.Id],Timing.DamageOrKO)!=null)s.DamageDraw=seat;
            s.Emit("damage",seat,$"受到 1 点伤害，剩余 {p.Life.Count} 生命",amount:1);
            // One attack, including Double Attack, creates a single damage window.
            if(attacker!=null){
                Enqueue(s.Owner,attacker,Timing.HitLeader);
                foreach(var ally in s.Sides[s.Owner].Board)Enqueue(s.Owner,ally,Timing.AllyHitLeader);
                attacker=null;
            }
            if(s.Banish){p.Trash.Add(id);s.Emit("banish",seat,"放逐 "+id,id);continue;}
            if(replace){LifeToBottom(seat,id);continue;}
            // Pause even with no Trigger. Observers cannot infer a hidden effect from the phase.
            s.RevealedToOwner=id;s.RevealedPublic=known;s.Actor=seat;s.Phase="trigger";
            s.Emit("privateLife",seat,"查看生命牌 "+id,id,audience:seat);
            if(s.Queue.Count!=0)Continue("lifeTrigger");
            return;
        }
        s.Damage=0;
        FlushZeroLife(seat);
        if(s.DamageDraw is int owner){s.DamageDraw=null;AfterDamage(owner);}
        if(s.Direct is {} resume){
            s.Flow=resume.Flow;s.Direct=resume.Parent;s.Damage=resume.PendingDamage;
            s.Banish=resume.Banish;s.DamageDraw=resume.DrawFor;
            Continue(resume.Resume);return;
        }
        s.Banish=false;Continue("main");
    }
    void Receive(int seat,string id)
    {
        s.Sides[seat].Hand.Add(id);
        s.Emit("lifeHand",seat,"生命牌加入手牌");
        NotifyCharacters(seat,Timing.LifeToHand);
        s.Emit("privateLife",seat,"获得 "+id,id,audience:seat);
    }
    public void Apply(Choice a)
    {
        int seat=s.Actor;var p=Mine;
        if(a.Don!=null && a.DonIds==null)a=Specify(a,null);
        bool secret=a.Kind is "recycle" or "take" or "search" or "bottom" or "reveal" or "revealAttach" or "discard" or "discardCost" or "orderTop" or "orderBottom" or "deckPlay" or "handLife" or "handTop" or "pickDiscard" or "orderHand" or "orderFieldBottom"
            or "deckTake" or "orderTrash" or "playSeen" or "saveTrash" or "saveBattleDiscard" or "saveDiscard" or "handBottom" or "orderLife" or "lifeToTop" or "addFaceLife";
        s.Emit(a.Kind,seat,a.Label,a.Hand>=0?p.Hand[a.Hand]:a.Kind=="trigger"?s.RevealedToOwner:null,
            a.Source,a.Target,a.Amount,secret?seat:-1);
        Pay(seat,a.Cost,a.DonIds);
        if(s.DamageAttacker!=null){ResolveDamageReplacement(a);return;}
        if(s.Phase=="attackCost"){
            var paid=LeaveHand(p,a.Hand);p.Trash.Add(paid);s.Emit("discard",seat,"为攻击弃置 "+paid,paid);
            if(--s.AttackPayment==0){
                var request=s.Declaring!;s.AttackPayment=null;s.Declaring=null;Declare(seat,request.From,request.To);
            }
            return;
        }
        if(s.LifeLook!=null){FinishLifeLook(a);return;}
        if(s.LifeSort!=null){ResolveLifeOrder(a,s.LifeSort);return;}
        if(s.RestWindows!=null){ResolveRestWindow(a);return;}
        if(s.OtherDecision!=null){ResolveOther(a);return;}
        if(s.Loss!=null){Protect(a,s.Loss);return;}
        if(s.Look!=null){ResolveTop(a,s.Look);return;}
        if(s.Phase=="effect" && (s.Flow!=null || s.Queue.Any(q=>q.Uid==a.Source && q.Ability.Plan!=null))){
            Advance(a);return;
        }
        switch(a.Kind){
        case "keep": case "mulligan": Mulligan(seat,a.Kind=="mulligan");break;
        case "play":case "replace":Play(a,seat);break;
        case "attach":
            if(p.Don is {} supply)supply.Move(s,seat,"active","attached",a.DonIds!,target:a.Target);
            else {p.Active--;Unit(a.Target).Attached++;}
            if(GivenDon(seat,1))Continue("main");
            break;
        case "activate":{
            var u=p.Field().Single(u=>u.Uid==a.Source);
            var main=At(pool[u.Id],Timing.Main)!;
            // Explicitly repeatable paid actions do not spend a once-per-turn use.
            u.Used=main.Plan?.Once!=false;
            if(a.Hand>=0){
                string paid=DiscardForEffect(seat,a.Hand,u.Id);
                s.Emit("discard",seat,"弃置 "+paid,paid,u.Uid);
            }
            if(main.Plan!=null)Schedule(seat,u.Uid,pool[u.Id],main);
            else Resolve(seat,main,a.Target);
            Continue("main");break;
        }
        case "end":
            foreach(var u in p.Field())Enqueue(seat,u,Timing.End);
            if(s.AtEnd!=null){s.Queue.AddRange(s.AtEnd);s.AtEnd=null;}
            Continue("finishTurn");break;
        case "effect":case "skip":{
            var q=s.Queue.First(q=>q.Uid==a.Source);s.Queue.Remove(q);
            if(a.Kind=="effect")Resolve(q.Owner,q.Ability,a.Target,source:q.Id);
            Continue(s.Resume);break;
        }
        case "attack":
            if(Unit(a.Source).AttackTax>0){
                s.Declaring=new(a.Source,a.Target);s.AttackPayment=Unit(a.Source).AttackTax;s.Phase="attackCost";
            }else Declare(seat,a.Source,a.Target);
            break;
        case "pass":
            BattleStart();s.Phase="counter";
            Enqueue(seat,Unit(s.Fight!.To),Timing.Defending);
            if(s.Queue.Count>0)Continue("counter");
            break;
        case "block":
            RestUnit(seat,Unit(a.Source),causedBy:-1);s.Fight=s.Fight! with {To=a.Source};s.Phase="counter";
            BattleStart();
            if(BlockResult() is {} result)
                Win(result.Winner,result.Reason);
            else {Enqueue(seat,Unit(a.Source),Timing.Blocked);EnemyResponds(seat,true);if(s.Queue.Count>0)Continue("counter");}
            break;
        case "counter":case "counterEvent":
            var card=pool[LeaveHand(p,a.Hand)];p.Trash.Add(card.Id);
            if(a.Kind=="counter")Boost(seat,a.Amount);
            else if(At(card,Timing.Counter) is {Plan:not null} ability){
                Schedule(seat,-1,card,ability);
            }
            else if(a.Target==s.Fight!.To)Resolve(seat,At(card,Timing.Counter)!,a.Target);
            else if(a.Target>=0){
                Unit(a.Target).CombatPower+=a.Amount;
                s.Emit("combatPower",seat,$"{Name(a.Target)} 本次战斗 +{a.Amount}",card.Id,target:a.Target,amount:a.Amount);
            }
            if(a.Kind=="counterEvent"){EnemyResponds(seat,originalCost:card.Cost);if(s.Queue.Count>0 || s.EventUser!=null)Continue("counter");}
            break;
        case "resolve": CombatResult();break;
        case "take":case "trigger":
            var id=s.RevealedToOwner!;s.RevealedToOwner=null;
            int? triggerEntry=null;
            if(a.Kind=="take" && s.RevealedPublic)(p.ShownHand??=[]).Add(id);
            s.RevealedPublic=false;
            if(a.Kind=="take")Receive(seat,id);
            else if(At(pool[id],Timing.Trigger)?.Plan?.Steps[0].Op==Operation.PlaySelf){
                if(a.Target>=0)Remove(seat,a.Target,false);
                var entry=new Piece(s.Next++,id,s.Turn){Pool=p.Don};
                if(pool[id].Kind==CardKind.Stage){
                    if(p.Stage!=null)MoveStage(seat,false);
                    p.Stage=entry;
                }else p.Board.Add(entry);
                s.Emit("enter",seat,id+" 从生命区触发登场",id,entry.Uid);
                triggerEntry=entry.Uid;
                Enqueue(seat,entry,Timing.Played);
            }
            else{
                p.Trash.Add(id);var trigger=At(pool[id],Timing.Trigger)!;
                if(trigger.Plan!=null)Schedule(seat,-1,pool[id],trigger);
                else Resolve(seat,trigger,a.Target);
            }
            if(a.Kind=="trigger")NotifyTrigger(seat,triggerEntry);
            FlushZeroLife(seat);
            Continue("damage");break;
        default:throw new InvalidOperationException(a.Kind);
        }
    }
}
