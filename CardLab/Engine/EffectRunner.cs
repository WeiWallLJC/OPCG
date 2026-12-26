namespace CardLab;

internal sealed partial class Referee
{
    int Passive(Piece u,int owner)
    {
        var p=pool[u.Id].Passive;
        if(p==null || u.Silenced)return 0;
        return s.Sides[owner].Board.Any(x=>Effects.Matches(pool[x.Id],x,p.AbsentOnOwnField))?0:p.Delta;
    }

    bool Gate(int seat,Ability a)
    {
        if(a.Plan is not {} plan)return true;
        var me=s.Sides[seat];var leader=pool[me.Leader.Id];
        var enemy=s.Sides[1-seat];
        bool selfCost=plan.Steps[0].Op is Operation.TrashSelf or Operation.RestSelf;
        if(me.HighestEvent<plan.MinEventPlayed)return false;
        if(plan.MinRivalLeaderPower!=null && Power(enemy.Leader,1-seat)<plan.MinRivalLeaderPower)return false;
        if(me.TurnsTaken<plan.MinOwnTurn)return false;
        if(plan.AttackingLeader==true && s.Fight?.To!=enemy.Leader.Uid)return false;
        if(plan.UsesOnPlay==true && OnPlaySuppressed(me))return false;
        return (selfCost || plan.RequiresLeaderTrait==null || leader.Traits?.Contains(plan.RequiresLeaderTrait)==true) &&
            (plan.LeaderNames==null || plan.LeaderNames.Any(leader.Named)) &&
            (plan.FieldNames==null || me.Field().Any(u=>plan.FieldNames.Any(pool[u.Id].Named))) &&
            (plan.AnyZeroCost!=true || AnyZeroCost()) &&
            (plan.OwnTurnOnly==null || plan.OwnTurnOnly==(s.Owner==seat)) && (!(leader.Colors.Length<plan.MinLeaderColors) ||
                plan.OrLeaderName!=null && leader.Named(plan.OrLeaderName)) &&
            !(me.Draw.Count>plan.MaxDeck || me.Active<plan.MinActiveDon) &&
            (plan.MaxBoard==null || me.Board.Count(u=>OnBoard(u,seat,plan.BoardFilter))<=plan.MaxBoard) &&
            (plan.MinEnemyAttached==null || enemy.Units().Sum(u=>u.Attached)>=plan.MinEnemyAttached) &&
            (plan.MinEnemyRestedCards==null || enemy.Rested+enemy.Field().Count(u=>u.Rested)>=plan.MinEnemyRestedCards) &&
            (plan.MinRestedCards==null || me.Rested+me.Field().Count(u=>u.Rested)>=plan.MinRestedCards) &&
            (plan.MinEnemyBoard==null || enemy.Board.Count(u=>OnBoard(u,1-seat,plan.EnemyBoardFilter))>=plan.MinEnemyBoard) &&
            (plan.EitherCharacterCost==null || plan.Steps[0].Op==Operation.RestCost || HasCostOnEitherSide(plan.EitherCharacterCost.Value)) &&
            !(enemy.Hand.Count<plan.MinEnemyHand || enemy.Hand.Count>plan.MaxEnemyHand) &&
            (plan.LeaderMatches==null || OnBoard(me.Leader,seat,plan.LeaderMatches)) &&
            (selfCost || plan.MinDon==null || me.Total>=plan.MinDon || plan.OrNoDon==true && me.Total==0) &&
            (plan.EnemyPower==null || s.Sides[1-seat].Board.Any(u=>Power(u,1-seat)>=plan.EnemyPower)) &&
            (plan.MinTrash==null || me.Trash.Count+(a.When==Timing.Counter?1:0)>=plan.MinTrash) &&
            (plan.MaxActiveDon==null || me.Active<=plan.MaxActiveDon) &&
            (plan.MaxLeaderColors==null || leader.Colors.Length<=plan.MaxLeaderColors) &&
            (plan.MinOwnTotalCost==null || me.Board.Sum(u=>FieldCost(u))>=plan.MinOwnTotalCost) &&
            (plan.MinBoard==null || me.Board.Count(u=>OnBoard(u,seat,plan.BoardFilter))>=plan.MinBoard);
    }

    // Every selection is computed against the state AFTER the preceding instruction.
    IEnumerable<Piece> Eligible(int seat,Instruction step,string? source=null)
    {
        if(step.RaisedMaxCost is int raised && s.Sides[seat].Board.Any(u=>FieldCost(u)>=step.RaiseLimitWithAllyCost))
            step=step with {Where=step.Where! with {MaxCost=raised}};
        if(step.TrashBonus is {MaxCost:int limit} bonus && s.Sides[seat].Trash.Count>=bonus.Threshold)
            step=step with {Where=step.Where! with {MaxCost=limit}};
        if(step.Aim==Aim.BothCharacters){
            foreach(int i in new[]{seat,1-seat})foreach(var unit in s.Sides[i].Board)
                if(OnBoard(unit,i,step.Where))yield return unit;
            yield break;
        }
        int who=step.Aim is Aim.Ally or Aim.OwnField or Aim.Leader?seat:1-seat;
        var side=s.Sides[who];
        if(step.Aim==Aim.Leader){
            if((step.Op!=Operation.Ready || side.Leader.Rested) && OnBoard(side.Leader,who,step.Where))
                yield return side.Leader;
            yield break;
        }
        if(step.Where?.Kind==CardKind.Stage && step.Aim==Aim.Ally && step.Op==Operation.Ready){
            if(side.Stage is {Rested:true} stage && OnBoard(stage,who,step.Where))yield return stage;
            yield break;
        }
        foreach(var u in step.Aim is Aim.EnemyField or Aim.OwnField?side.Units():side.Board){
            if(step.Op==Operation.Rest && !CanRestByRival(u,source) || step.Op==Operation.Ready && !u.Rested)continue;
            if(step.MaxCostByLife is {} life && FieldCost(u)>(life==LifeCount.Own?s.Sides[seat].Life.Count:side.Life.Count)+
                (life==LifeCount.Combined?s.Sides[seat].Life.Count:0))continue;
            if(step.Op==Operation.CombatPerDon && u==side.Leader || OnBoard(u,who,step.Where))yield return u;
        }
    }

    // Pay a shared DON cost before choosing a mode. Any subsequent
    // "when DON is returned" reactions still wait for the mode to finish.
    static int ModeIndex(EffectPlan plan)=>plan.Steps is [{Op:Operation.Draw or Operation.ReturnDonCost or Operation.TakeLifeCost or Operation.TrashToBottomCost} first,_,..] &&
        plan.Alternative is [var other,_,..] && first==other ? 1 : 0;
    void Offer(List<Choice> moves,Pending pending,int index)
    {
        var ins=pending.Ability.Plan!.Steps[index];
        var plan=pending.Ability.Plan;
        if(plan.Alternative is {} alternate && index==ModeIndex(plan)){
            void Mode(int n,Instruction[] branch){
                string text=string.Join("，然后",branch.Skip(index).Select(Effects.Describe));
                moves.Add(new($"mode:{pending.Uid}:{n}","mode",pending.Id+" · "+text,pending.Uid,Amount:n));
            }
            Mode(1,plan.Steps);Mode(2,alternate);return;
        }
        if(Unmet(pending,index)){
            moves.Add(new($"unmet:{pending.Uid}:{index}","unmet",pending.Id+" · 未满足条件",pending.Uid));return;
        }
        if(OfferSpecial(moves,pending,index,ins))return;
        OfferCommon(moves,pending,index,ins,plan);
    }
    bool Unmet(Pending pending,int index)
    {
        var plan=pending.Ability.Plan!;
        var ins=plan.Steps[index];
        return ins.OnlyOnEntry==true && FindSource(pending)?.Born!=s.Turn ||

            Mine.Life.Count+s.Sides[1-s.Actor].Life.Count<ins.MinCombinedLife ||
            ins.AttackerMatches!=null && (s.Fight==null || !OnBoard(Unit(s.Fight.From),s.Owner,ins.AttackerMatches)) ||
            s.Sides[1-s.Actor].Hand.Count-Mine.Hand.Count<ins.HandDeficit ||
            s.Sides[1-s.Actor].Board.Count-Mine.Board.Count<ins.BoardDeficit ||
            ins.FewerUnits==true && Mine.Board.Count>=s.Sides[1-s.Actor].Board.Count ||
            ins.MinEventTrash is int eventsNeeded && Mine.Trash.Count(id=>pool[id].Kind==CardKind.Event)<eventsNeeded ||
            ins.DonBehind is int deficit && Mine.Total+deficit>s.Sides[1-s.Actor].Total ||
            s.Sides[1-s.Actor].Board.Count>ins.MaxRivalBoard || Mine.Hand.Count>ins.MaxHand || ins.BehindDon==true && Mine.Total>=s.Sides[1-s.Actor].Total ||
            s.Sides[1-s.Actor].Hand.Count<ins.MinEnemyHand || s.Sides[1-s.Actor].Hand.Count>ins.MaxEnemyHand ||
            pool[Mine.Leader.Id].Colors.Length<ins.MinLeaderColors || s.Sides[1-s.Actor].Total<ins.MinOppDon ||
            ins.MinAllyPower is int power && !Mine.Board.Any(u=>Power(u,s.Actor)>=power) ||
            ins.MinAllyCost is int costLimit && !Mine.Board.Any(u=>FieldCost(u)>=costLimit) ||
            ins.DifferentNames!=null && DistinctCharacterNames(Mine)<ins.DifferentNames ||
            ins.EmptyDeck==true && Mine.Draw.Count>0 ||
            ins.WhileSourceRested==true && FindSource(pending)?.Rested!=true ||
            ins.MinStageCost is int stageCost && (Mine.Stage==null || pool[Mine.Stage.Id].Cost<stageCost) ||
            ins.EitherPower is int eitherThreshold && !Mine.Board.Any(u=>Power(u,s.Actor)>=eitherThreshold) && !s.Sides[1-s.Actor].Board.Any(u=>Power(u,1-s.Actor)>=eitherThreshold) ||
            ins.MinEnemyBoard!=null && s.Sides[1-s.Actor].Board.Count(u=>OnBoard(u,1-s.Actor,ins.EnemyBoardFilter))<ins.MinEnemyBoard ||
            ins.MinBoard!=null && Mine.Board.Count(u=>OnBoard(u,s.Actor,ins.BoardFilter))<ins.MinBoard ||
            ins.MaxMatchingBoard!=null && Mine.Board.Count(u=>OnBoard(u,s.Actor,ins.BoardFilter))>ins.MaxMatchingBoard ||
            ins.OnlyCharacters is {} only && (Mine.Board.Count==0 || !Mine.Board.All(u=>OnBoard(u,s.Actor,only))) ||
            ins.AnyZeroCost==true && !AnyZeroCost() ||
            Mine.Trash.Count<ins.TrashAtLeast ||
            ins.RivalTurnOnly==true && pending.Owner==s.Owner ||
            ins.RequiresEnemyKO==true && !s.Sides[1-s.Actor].CharacterKO ||
            Mine.Life.Count+s.Sides[1-s.Actor].Life.Count>ins.MaxTotalLife ||
            ins.EitherDon is int either && s.Sides.All(side=>side.Total<either) ||

            ins.EitherCharacterCost is int needed && (ins.RivalCostOnly==true ? !s.Sides[1-s.Actor].Board.Any(u=>FieldCost(u)==0 || FieldCost(u)>=needed) : !HasCostOnEitherSide(needed) && !(ins.ZeroOrMore==true && AnyZeroCost())) ||
            Mine.Total<ins.MinDon && !(Mine.Total==0 && ins.OrNoDon==true) ||
            Mine.Life.Count<ins.MinLife || Mine.Life.Count>ins.AtMostLife || ins.LessLife==true && Mine.Life.Count>=s.Sides[1-s.Actor].Life.Count ||
            ins.NoMoreLife==true && Mine.Life.Count>s.Sides[1-s.Actor].Life.Count ||
            Mine.Total>ins.MaxDon || ins.MinTotalAttached!=null && Mine.Units().Sum(u=>u.Attached)<ins.MinTotalAttached ||
            ins.NoMoreDon==true && Mine.Total>s.Sides[1-s.Actor].Total || s.Sides[1-s.Actor].Life.Count>ins.MaxOppLife ||
            ins.Op!=Operation.OppTakeLife && s.Sides[1-s.Actor].Life.Count<ins.MinOppLife ||
            ins.LeaderMatches!=null && !OnBoard(Mine.Leader,s.Actor,ins.LeaderMatches) ||
            index==0 && (Mine.Life.Count>plan.MaxLife || plan.AnyFaceUp==true && Mine.FaceUp?.Length is not >0) ||
            ins.RequireBothNames!=null && !ins.RequireBothNames.All(name=>Mine.Board.Any(u=>
                pool[u.Id].Named(name) && (ins.BothBasePower==null || BasePower(u)==ins.BothBasePower)));
    }
    void OfferCommon(List<Choice> moves,Pending pending,int index,Instruction ins,EffectPlan plan)
    {
        string text=pending.Id+" · "+Effects.Describe(ins);
        void Add(string kind,string label,int count,int[]? ids=null,int cost=0)
        {
            var id=ids is {Length:>0}?ids[0]:-1;
            var key=$"{kind}:{pending.Uid}:{index}:{count}:"+(ids==null?"-":string.Join(",",ids));
            moves.Add(new(key,kind,label,pending.Uid,-1,id,count,cost,ids));
        }
        switch(ins.Op){
        case Operation.AddDon:
            int available=Math.Min(ins.Count,Mine.DonCapacity-Mine.Total);
            for(int n=ins.Mandatory==true?available:0;n<=available;n++)Add("addDon","从咚卡组添加 "+n+" 张"+(ins.RestedEntry==true?"横置":"活动")+"咚",n);
            return;
        case Operation.RepayExcessDon:
            int excess=Mine.Total-s.Sides[1-s.Actor].Total;
            if(excess>0)Add("returnDon",$"需将多出的 {excess} 张咚放回咚卡组",excess);
            else Add("effect","无需放回咚",0);
            return;
        case Operation.ReturnDonCost:
            if(ins.Where!=null){
                if(Mine.Total>=ins.Count)
                    foreach(var u in Mine.Board.Where(v=>OnBoard(v,s.Actor,ins.Where)))
                        Add("returnDon",$"放回 {ins.Count} 咚并将 {Name(u.Uid)} 放到牌底",ins.Count,[u.Uid]);
                Add("decline","不支付，结束效果",0);return;
            }
            if((ins.ActiveDonOnly==true?Mine.Active:Mine.Total)>=ins.Count && (ins.RestSource!=true || FindSource(pending) is {} source && CanRest(source)) &&
                (index+1>=plan.Steps.Length || plan.Steps[index+1].Op!=Operation.Discard ||
                Mine.Hand.Any(id=>Effects.Matches(pool[id],null,plan.Steps[index+1].Where,pool[id].Power))))
                for(int n=ins.Count;n<=(ins.ReturnAnyExtra==true?Mine.Total:ins.Count);n++)
                    Add(ins.ActiveDonOnly==true?"returnActive":"returnDon",(ins.RestSource==true?"横置本卡并":"")+"放回 "+n+" 张咚",n);
            Add("decline","不放回咚，结束效果",0);return;
        case Operation.DetachDonCost:
            if(Mine.Units().Sum(u=>u.Attached)>=ins.Count)Add("detachDon",text,ins.Count);
            Add("decline","不取下咚，结束效果",0);return;
        case Operation.Rest when ins.OrRestDon==true:
        case Operation.RestDon:
            if(ins.Op==Operation.RestDon)Add("restDon","不横置咚",0);
            if(s.Sides[1-s.Actor].Don is {} other)
                foreach(int id in other.Ids("active"))Add("restDon","横置对方咚 #"+id,id);
            if(ins.Op==Operation.RestDon)return;
            break;
        case Operation.DrawTo:
            Add("effect",text,Math.Max(0,ins.Count-Mine.Hand.Count));return;
        case Operation.Draw:
            if(ins.OptionalTarget==true && ins.Count>1){
                for(int n=1;n<=ins.Count;n++)Add("effect",pending.Id+" · 抽 "+n+" 张",n);
            }else Add("effect",text,ins.Count);
            if(ins.OptionalTarget==true)Add("decline","不抽牌",0);
            return;
        case Operation.PayDon:
            if(Mine.Active>=ins.Count)Add("pay",text,ins.Count,cost:ins.Count);
            Add("decline","不支付额外费用，结束效果",0);return;
        case Operation.ReadyDon:
            if(Mine.CharacterReadyDonLocked && pool[pending.Id].Kind==CardKind.Character){
                Add("select",pending.Id+" · 人物效果本回合不能重置咚",0);return;
            }
            if(index==0 && plan.Once==true && pending.Ability.When!=Timing.FromHandPlayed)Add("decline","本次不发动，保留本回合次数",0);
            for(int n=ins.Mandatory==true?Math.Min(Mine.Rested,ins.Count):0;n<=Math.Min(Mine.Rested,ins.Count);n++)
                Add("select",$"{pending.Id} · 重置 {n} 咚",n);
            return;
        case Operation.FreezeOne:
            if(s.Sides[1-s.Actor].Don is {} supply)
                foreach(int id in supply.Ids("rested"))Add("freezeDon",$"冻结对方横置咚 #{id}",id);
            break;
        }
        int[] poolIds=(ins.Op is Operation.ChangeTarget or Operation.CombatPerCard && ins.Aim==Aim.Self ? Mine.Board.Where(u=>u.Uid==pending.Uid) : Eligible(pending.Owner,ins,pending.Id)).Where(u=>ins.NotSelf!=true||u.Uid!=pending.Uid).Select(x=>x.Uid).ToArray();
        if(ins.ExcludePrior==true)poolIds=poolIds.Where(uid=>uid!=s.Flow?.PreviousTarget).ToArray();
        if(index==0 && plan.Once==true && pending.Ability.When is not (Timing.EnemyEntry or Timing.EnemyEvent or Timing.EnemyBlock or Timing.ReturnedDon or Timing.Attack))
            Add("decline","本次不发动，保留本回合次数",0);
        // At most five characters and one leader. A+B and B+A are one move.
        int last=(1<<poolIds.Length)-1;
        for(int bits=ins.All?last:ins.Mandatory==true && last!=0?1:0;bits<=last;bits++){
            if(bits==0 && last!=0 && ins.OptionalTarget!=true && ins.Op is Operation.ChangeTarget or Operation.CombatPerCard)continue;
            if(ins.Op==Operation.SwapBase && System.Numerics.BitOperations.PopCount((uint)bits)!=(poolIds.Length>=2?2:0))continue;
            if(!ins.All && System.Numerics.BitOperations.PopCount((uint)bits)>ins.Count)continue;
            var ids=poolIds.Where((_,i)=>(bits&(1<<i))!=0).ToArray();
            if(ins.SecondMaxPower is int cap && ids.Length==2 && ids.All(id=>(ins.Where?.MaxOriginalPower!=null?pool[Unit(id).Id].Power:ins.Where?.MaxBasePower!=null?BasePower(Unit(id)):Power(Unit(id),1-s.Actor))>cap))continue;
            if(ins.SecondMaxCost is int max && ids.Length==2 && ids.All(id=>FieldCost(Unit(id))>max))continue;
            if(ins.SecondOriginalCost is int printed && ids.Length==2 && ids.All(id=>pool[Unit(id).Id].Cost>printed))continue;
            if(ins.MaxTotalCost is int totalCostLimit && ids.Sum(id=>FieldCost(Unit(id)))>totalCostLimit)continue;
            if(ins.MaxTotalPower is int totalPowerLimit && ids.Sum(id=>Math.Max(0,Power(Unit(id),1-s.Actor)))>totalPowerLimit)continue;
            string prompt=ins.Op switch{Operation.Rest=>"横置",Operation.Ready=>"重置",Operation.KnockOut=>"击倒",
                Operation.TrashEnemy=>"直接弃置",Operation.NoBlock=>"本回合不能发动阻挡",
                Operation.AttackActive=>"本回合可以攻击活动人物",
                Operation.SwapBase=>"交换两名人物本回合的基础力量",
                Operation.ZeroCost=>"本回合费用变为 0",
                Operation.SetBase=>$"本回合基础力量变为 {ins.Value}",Operation.ZeroCurrentPower=>"本回合力量变为 0",Operation.ChangeTarget=>"改变攻击目标",Operation.ZeroBasePower=>"本回合基础力量变为 0",
                Operation.Bounce=>"返回持有者手牌",Operation.SendBottom=>"放回牌库底",Operation.TurnBoost=>(ins.ReadyFirst==true?"重置并":"")+$"本回合 +{ins.Value}",Operation.ThroughBuff=>$"{Effects.Duration(ins)} +{ins.Value}",
                Operation.CombatPenalty=>$"本次战斗 -{ins.Value}",Operation.Unblockable=>"本回合不可阻挡",
                Operation.FieldCostBoost=>$"本回合费用 +{ins.Value}",Operation.ReduceCost=>$"本回合费用 -{ins.Value}",Operation.Silence=>"本回合效果无效",
                Operation.ThroughCostBoost=>$"至对方下个回合结束费用 +{ins.Value}",
                Operation.RestFreeze=>"横置且下次刷新不重置",Operation.NoRest=>"不能横置",
                Operation.FreezeOne=>"下次刷新不重置",Operation.ThroughDebuff=>$"至对方下个回合结束 -{ins.Value}",
                Operation.OwnEndBoost=>$"至己方下个回合结束 +{ins.Value}",
                Operation.CombatPerDon or Operation.CombatPerCard=>$"本次战斗 +{ins.Value*s.Flow?.Paid}",
                Operation.ProtectInBattle=>"本次战斗不会被击倒",
                Operation.CopyEnemyPower=>ins.Where?.Kind==CardKind.Leader?"复制对方领袖当前的力量":"复制所选人物当前的力量",Operation.GrantBlocker=>ins.ThroughOpponent==true?"至对方下回合结束赋予阻挡":"本回合赋予阻挡",Operation.NoAttack=>"不能攻击",
                Operation.GrantBanish=>"本回合赋予放逐",Operation.GrantDoubleAttack=>"本回合赋予双重攻击",
                Operation.CombatBoost=>$"本次战斗 +{CombatValue(ins)}",Operation.ReducePower=>$"本回合 -{Reduction(ins,pending.Owner)}",
                Operation.GrantCharacterRush=>Effects.Describe(ins),Operation.GrantRush=>"赋予速攻",Operation.Freeze=>"下次刷新不重置",_=>throw new InvalidOperationException()};
            string targets=ids.Length==0?(ins.All?"无适用目标":"不选目标"):string.Join("、",ids.Select(Name));
            Add("select",prompt+" · "+targets,ids.Length,ids);
        }
    }

    int CombatValue(Instruction step)=>step.Value!.Value*(Mine.Hand.Count<=step.DoubleAtHand || Mine.Life.Count<=step.DoubleAtLife || s.Sides[1-s.Actor].Life.Count<=step.DoubleAtOppLife?2:1)+
        (step.BoardBonus is {} group && Mine.Board.Count(u=>OnBoard(u,s.Actor,group.Where))>=group.Size?group.Power:0)+
        (step.TrashBonus is {Power:int power} b && Mine.Trash.Count>=b.Threshold?power:0);
    void Advance(Choice action)
    {
        var flow=s.Flow;
        var pending=flow?.Effect??s.Queue.First(q=>q.Uid==action.Source);
        if(flow==null)s.Queue.Remove(pending);
        var steps=pending.Ability.Plan!.Steps;
        if(action.Kind=="mode"){
            var plan=pending.Ability.Plan;
            var selected=plan with {Steps=action.Amount==1?steps:plan.Alternative!,Alternative=null};
            var branch=pending with {Ability=pending.Ability with {Plan=selected}};
            s.Flow=new(branch,flow?.Index??0);
            Continue(s.Resume);return;
        }
        int i=flow?.Index??0;
        var ins=steps[i];
        if(ins.EitherDeckEnd==true && action.Kind=="handBottom"){
            // Consecutive returns use one end. A single return must retain any later action.
            ins=new(Operation.HandBottom);
            steps=[..steps];
            steps[i]=ins;
            if(i+1<steps.Length && steps[i+1] is {Op:Operation.HandTop,Mandatory:true})steps[i+1]=ins;
            pending=pending with {Ability=pending.Ability with {Plan=pending.Ability.Plan with {Steps=steps}}};
        }
        int seat=pending.Owner;
        // Keep the hand intact until confirmation. A copied simulation branch
        // shares the previous array safely because each pick creates a new one.
        if(ins.Op is Operation.TrashToBottomCost or Operation.ReturnToShuffle or Operation.RecycleForPower && action.Kind=="orderTrash"){
            // Select in draw order. Keep the trash unchanged until the entire
            // cost is chosen, so cancelling never pays a partial cost.
            int[] chosen=[..flow?.Chosen??[],action.Amount-1];
            if(ins.Op==Operation.RecycleForPower || chosen.Length<ins.Count){
                s.Flow=(flow??new Progress(pending,i)) with {Chosen=chosen};
                Continue(s.Resume);return;
            }
            action=action with {Targets=chosen};
        }
        if(ins.Op==Operation.BottomHandRedraw && action.Kind=="orderHand"){
            int[] chosen=[..flow?.Chosen??[],action.Hand];
            if(chosen.Length<Mine.Hand.Count){
                s.Flow=(flow??new Progress(pending,i)) with {Chosen=chosen};Continue(s.Resume);return;
            }
            action=action with {Targets=chosen};
        }
        if(ins.Op is Operation.DiscardAny or Operation.EndDiscardTo or Operation.DiscardTo && action.Kind=="pickDiscard"){
            int[] picked=[..flow?.Chosen??[],action.Hand];
            if(ins.Op==Operation.DiscardAny || picked.Length<Mine.Hand.Count-ins.Count){
                s.Flow=(flow??new Progress(pending,i)) with {Chosen=picked};
                Continue(s.Resume);return;
            }
            action=action with {Targets=picked,Hand=-1};
        }
        s.Flow=null;
        if(action.Kind=="unmet" && ins.ContinueIfUnmet==true){
            s.Flow=(flow??new Progress(pending,i)) with {Index=i+1};
            Continue(s.Resume);return;
        }
        if(action.Kind is not ("decline" or "unmet")){
            if(i==0 && pending.Ability.Plan.Once==true && FindSource(pending) is {} reacting &&
                (pending.Ability.When!=Timing.Main || pool[pending.Id].Modifiers?.SaveAllyByLife==null && pool[pending.Id].Abilities?.Any(x=>x.When!=Timing.Main && x.Plan?.Once==true)!=true)){
                if(pending.Ability.When==Timing.DamageOrKO)reacting.DamagedOnce=true;else reacting.Reacted=true;
            }
            string[]? played=flow?.PlayedIds;
            int? trashLimit=flow?.TrashLimit;
            if(ins.Op==Operation.FromTrash && action.Amount>0 && i+1<steps.Length && steps[i+1].Op==Operation.FromTrash){
                // Simultaneous choices cannot include an ally newly discarded
                // during a board replacement in this same deployment group.
                played=[..played??[],Mine.Trash[action.Amount-1]];
                trashLimit=(trashLimit??Mine.Trash.Count)-1;
            }
            bool recycledSource=ins.Op==Operation.TrashToBottomCost && i+1<steps.Length && steps[i+1].Op==Operation.Revive &&
                action.Targets?.Contains(Mine.Trash.LastIndexOf(pending.Id))==true;
            bool replacedLifeCost=ins.Op==Operation.TakeLifeCost && RedirectLife(Mine,action.Target==0?0:Mine.Life.Count-1);
            if(ins.DistinctNames==true && action.Hand>=0)played=[..played??[],Mine.Hand[action.Hand]];
            if(ins.Op==Operation.DiscardAny)action=action with {Targets=flow?.Chosen??[]};
            // Hand slots are stable through a draw. Keep the exact revealed copy
            // private until it moves, even when other copies have the same ID.
            int? shown=flow?.RevealedHand;
            string? returned=ins.Op==Operation.ReturnCost && i+1<steps.Length && steps[i+1].DifferentColor==true
                ?Unit(action.Target).Id:null;
            if(ins.Op==Operation.DiscardCost && action.Hand>=0 && i+1<steps.Length && steps[i+1].SameDiscardName==true)
                returned=Mine.Hand[action.Hand];
            if(ins.Op==Operation.Reveal && steps.Length>=3 && steps[2].Op==Operation.ReturnRevealedTop)
                shown=action.Targets![0];
            if(ins.Op==Operation.KnockOutCost && KOProtected(seat,Unit(action.Target),true,opposing:false)){
                s.Emit("immune",seat,Name(action.Target)+" 不会被效果击倒，未能支付费用",pending.Id,pending.Uid,action.Target);
                Continue(s.Resume);return;
            }
            // Capture the actual milled card before resolving it. Other cards
            // going to the trash must not satisfy this conditional continuation.
            bool failedMill=ins.Op==Operation.Mill && ins.Where!=null && (Mine.Draw.Count==0 ||
                !Effects.Matches(pool[Mine.Draw[^1]],null,ins.Where,pool[Mine.Draw[^1]].Power));
            SpecialStep(pending,ins,action);
            if(ins.Op==Operation.ReturnRevealedTop){
                Mine.Draw.Add(LeaveHand(Mine,shown!.Value));
                Mine.KnownTop++;
                ShowTop(seat,pending.Uid);
            }
            if(ins.AttachRecipients is int limit && action.Target>=0 && Mine.Rested>0){
                int[] attached=[..flow?.Chosen??[],action.Target];
                if(attached.Length<limit && AttachTargets(pending,ins,attached).Any()){
                    s.Flow=(flow??new Progress(pending,i)) with {Chosen=attached};
                    Continue(s.Resume);return;
                }
            }
            if(ins.Op==Operation.DrawTo && action.Amount>0)
                Resolve(seat,new(pending.Ability.When,Operation.Draw,action.Amount),-1);
            if(ins.Op is Operation.Draw or Operation.ReadyDon)
                Resolve(seat,new(pending.Ability.When,ins.Op,action.Amount),-1,action.DonIds);
            if(ins.Op==Operation.KnockOut){
                var victims=action.Targets!;
                if(ins.Aim is Aim.BothCharacters or Aim.Ally){
                    var allies=Mine.Board.Where(u=>victims.Contains(u.Uid)).Select(u=>u.Uid).ToArray();
                    victims=s.Sides[1-seat].Board.Where(u=>victims.Contains(u.Uid)).Select(u=>u.Uid).ToArray();
                    RemoveBatch(seat,allies,ownEffect:true,source:pending);
                    if(ins.LeaderPerKO is int per){
                        int n=allies.Count(id=>Mine.Board.All(u=>u.Uid!=id));
                        Mine.Leader.TurnPower+=per*n;
                        s.Emit("power",seat,$"实际击倒 {n} 人，领袖本回合 +{per*n}",pending.Id,pending.Uid,Mine.Leader.Uid,per*n);
                    }
                }
                RemoveBatch(1-seat,victims,source:pending);
            }
            else if(ins.Op==Operation.Bounce && ins.Count>1 && ins.Aim==Aim.Ally)
                RemoveBatch(seat,action.Targets??[],bounce:true,ownEffect:true);
            else if(ins.Op==Operation.SwapBase){
                if(action.Targets is [int left,int right]){
                    var one=Unit(left);var two=Unit(right);
                    (one.TurnBase,two.TurnBase)=(BasePower(two),BasePower(one));
                    s.Emit("base",seat,Name(left)+" 与 "+Name(right)+" 交换本回合基础力量",pending.Id,pending.Uid,left,one.TurnBase!.Value);
                    s.Emit("base",seat,Name(right)+" 的基础力量变为 "+two.TurnBase,pending.Id,pending.Uid,right,two.TurnBase!.Value);
                }
            }
            else if(ins.Op==Operation.SendBottom && (ins.All || ins.Aim==Aim.BothCharacters && ins.Count>1)){
                var victims=action.Targets??[];
                int[] own=Mine.Board.Where(u=>victims.Contains(u.Uid)).Select(u=>u.Uid).ToArray();
                RemoveBatch(seat,own,bottom:true,ownEffect:true);
                RemoveBatch(1-seat,victims.Except(own).ToArray(),bottom:true,source:pending);
            }
            else if(ins.Op==Operation.SendBottom && ins.Aim==Aim.EnemyUnit)
                RemoveBatch(1-seat,action.Targets??[],bottom:true);
            else if(ins.Aim!=Aim.None)foreach(int target in action.Targets??[]){
                switch(ins.Op){
                case Operation.SetBase:
                    Unit(target).TurnBase=ins.Value;
                    s.Emit("base",seat,Name(target)+" 本回合基础力量变为 "+ins.Value,pending.Id,pending.Uid,target,ins.Value!.Value);
                    break;
                case Operation.ChangeTarget:
                    if(s.Fight!=null){
                        s.Fight=s.Fight with {To=target};
                        s.Emit("changeTarget",seat,"攻击目标改为 "+Name(target),pending.Id,pending.Uid,target);
                    }
                    break;
                case Operation.ZeroCost:
                    Unit(target).TurnCost-=FieldCost(Unit(target));
                    s.Emit("cost",seat,Name(target)+" 本回合费用变为 0",pending.Id,pending.Uid,target,0);
                    break;
                case Operation.ZeroCurrentPower:
                    Unit(target).TurnPower-=Power(Unit(target),1-seat);
                    s.Emit("power",seat,Name(target)+" 本回合力量变为 0",pending.Id,pending.Uid,target);break;
                case Operation.ZeroBasePower:
                    Unit(target).TurnBase=0;
                    s.Emit("base",seat,Name(target)+" 本回合基础力量变为 0",pending.Id,pending.Uid,target,0);
                    break;
                case Operation.TrashEnemy:RemoveBatch(1-seat,[target],trash:true);break;
                case Operation.ProtectInBattle:
                    if(s.Fight!=null && s.Fight.Shielded?.Contains(target)!=true)s.Fight=s.Fight with {Shielded=[..s.Fight.Shielded??[],target]};
                    break;
                case Operation.AttackActive:Unit(target).AttackActive=true;break;
                case Operation.NoBlock:Unit(target).NoBlock=true;break;
                case Operation.SendBottom:
                    if(Mine.Board.Any(x=>x.Uid==target))RemoveBatch(seat,[target],bottom:true,ownEffect:true);
                    else RemoveBatch(1-seat,[target],bottom:true);
                    break;
                case Operation.Bounce:
                    if(Mine.Board.Any(x=>x.Uid==target))RemoveBatch(seat,[target],bounce:true,ownEffect:true);
                    else {
                        Pending? response=ins.RivalDeployOnBounce is int max?new(1-seat,-1,pending.Id,new(Timing.Main,
                            Operation.Sequence,1,Plan:new([new(Operation.Deploy,Where:new(Kind:CardKind.Character,MaxCost:max))]))):null;
                        RemoveBatch(1-seat,[target],true,source:pending,afterRemoval:response);
                    }
                    break;
                case Operation.CombatPenalty:if(s.Fight!=null)Unit(target).CombatPower-=ins.Value!.Value;break;
                case Operation.FieldCostBoost:Unit(target).TurnCost+=ins.Value!.Value;break;
                case Operation.ThroughCostBoost:
                    Unit(target).ThroughCost+=ins.Value!.Value;
                    s.Emit("cost",seat,Name(target)+$" 至对方下个回合结束费用 +{ins.Value}",pending.Id,pending.Uid,target,ins.Value.Value);
                    break;
                case Operation.CopyEnemyPower:
                    if(FindSource(pending) is {} copier){
                        copier.TurnBase=Power(Unit(target),1-seat);
                        s.Emit("setBase",seat,$"{Name(copier.Uid)} 基础力量 {copier.TurnBase}",pending.Id,pending.Uid,target,copier.TurnBase.Value);
                    }
                    break;
                case Operation.ReduceCost:Unit(target).TurnCost-=ins.Value!.Value;break;
                case Operation.Silence:
                    Unit(target).Silenced=true;
                    foreach(var p in s.Sides)UpdateSilence(p);
                    if(ins.SilencePenalty is int penalty)Unit(target).TurnPower-=penalty;
                    if(ins.BounceAfterSilence==true)RemoveBatch(1-seat,[target],bounce:true,source:pending);
                    else if(ins.KOAfterSilence==true || FieldCost(Unit(target))<=ins.KOAtCost || Power(Unit(target),1-seat)<=ins.KOAtPower)RemoveBatch(1-seat,[target],source:pending);
                    break;
                case Operation.GrantCharacterRush:
                    Unit(target).CharacterRush=true;Unit(target).ExtraAttribute=ins.ExtraAttribute;
                    s.Emit("rushCharacter",seat,Name(target)+" "+Effects.Describe(ins),pending.Id,pending.Uid,target);
                    break;
                case Operation.Unblockable:Unit(target).Unblockable=true;break;
                case Operation.GrantBanish:Unit(target).Banish=true;break;
                case Operation.GrantDoubleAttack:Unit(target).DoubleAttack=true;break;
                case Operation.ThroughBuff:ExtendPower(Unit(target),ins);break;
                case Operation.OwnEndBoost:Unit(target).UntilOwnEnd+=ins.Value!.Value;break;
                case Operation.TurnBoost:
                    if(ins.SkipRefresh==true)Unit(target).Frozen=true;
                    if(ins.ReadyFirst==true && Unit(target).Rested){
                        Unit(target).Rested=false;
                        s.Emit("ready",seat,"重置 "+Name(target),pending.Id,pending.Uid,target);
                    }
                    Resolve(seat,new(pending.Ability.When,Operation.TurnBoost,ins.Value!.Value),target);
                    if(ins.AlsoUnblockable==true)Unit(target).Unblockable=true;
                    if(Mine.Trash.Count>=ins.BanishAtTrash)Unit(target).Banish=true;
                    if(ins.TrashBonus is {DoubleAttack:true} bonus && Mine.Trash.Count>=bonus.Threshold){
                        Unit(target).DoubleAttack=true;
                        s.Emit("doubleAttack",seat,Name(target)+" 本回合获得双重攻击",pending.Id,pending.Uid,target);
                    }
                    break;
                case Operation.ThroughDebuff:
                    Unit(target).UntilOwnEnd-=ins.Value!.Value;
                    s.Emit("power",seat,$"{Name(target)} 至对方下个回合结束 -{ins.Value}",pending.Id,pending.Uid,target,-ins.Value.Value);break;
                case Operation.GrantBlocker:
                    if(ins.ReadyFirst==true)Unit(target).Rested=false;
                    if(ins.ThroughOpponent==true)Unit(target).BlockerThrough=Math.Max(Unit(target).BlockerThrough,s.Turn+(seat==s.Owner?1:0));
                    else Unit(target).Blocker=true;
                    s.Emit("grantBlocker",seat,Name(target)+(ins.ThroughOpponent==true?" 至对方下回合结束获得阻挡":" 本回合获得阻挡"),pending.Id,pending.Uid,target);break;
                case Operation.NoAttack:
                    var victim=Unit(target);
                    int expiry=s.Turn+(s.Owner==seat && ins.ThisTurn!=true?1:0);
                    if(ins.AlsoSilence==true){
                        victim.Silenced=true;
                        foreach(var p in s.Sides)UpdateSilence(p);
                        victim.SilenceThrough=Math.Max(victim.SilenceThrough,expiry);
                    }

                    if(ins.UntilOwnStart==true)victim.NoAttackUntilRivalStart=expiry;
                    else victim.NoAttackUntilEnd=Math.Max(victim.NoAttackUntilEnd,expiry);
                    s.Emit("noAttack",seat,Name(target)+(ins.ThisTurn==true?" 本回合不能攻击":Effects.Duration(ins," 直到")+"不能攻击"),pending.Id,pending.Uid,target);break;
                case Operation.RestFreeze:
                    if(CanRestByRival(Unit(target),pending.Id))Resolve(seat,new(pending.Ability.When,Operation.Rest,1),target,source:pending.Id);
                    goto case Operation.Freeze;
                case Operation.NoRest:
                    Unit(target).NoRestThrough=s.Turn+(s.Owner==seat?1:2);
                    s.Emit("noRest",seat,Name(target)+" 直到对方下个回合结束不能横置",pending.Id,pending.Uid,target);break;
                case Operation.ReducePower:
                    int reduction=Reduction(ins,seat);Unit(target).TurnPower-=reduction;
                    s.Emit("power",seat,$"{Name(target)} 本回合 -{reduction}",pending.Id,pending.Uid,target,-reduction);break;
                case Operation.CombatPerCard:case Operation.CombatPerDon:case Operation.CombatBoost:
                    if(s.Fight==null)break;
                    int amount=CombatValue(ins);
                    if(ins.AlsoTurnPower is int turnBoost)Unit(target).TurnPower+=turnBoost;
                    if(ins.ProtectCharacter==true && target!=Mine.Leader.Uid)Unit(target).KOShield=true;
                    if(ins.Op is Operation.CombatPerDon or Operation.CombatPerCard)amount*=flow!.Paid!.Value;
                    if(Mine.Rested+Mine.Field().Count(u=>u.Rested)>=ins.DoubleAtRested)amount*=2;
                    if(s.Resume=="counter" && s.Fight.To==target)Boost(seat,amount);
                    else {
                        Unit(target).CombatPower+=amount;
                        s.Emit("combatPower",seat,$"{Name(target)} 本次战斗 +{amount}",pending.Id,target:target,amount:amount);
                    }
                    break;
                case Operation.GrantRush:
                    Unit(target).Rush=true;s.Emit("rush",seat,Name(target)+" 本回合获得速攻",pending.Id,pending.Uid,target);break;
                case Operation.FreezeOne:case Operation.Freeze:
                    Unit(target).Frozen=true;s.Emit("freeze",seat,Name(target)+" 下次刷新不重置",pending.Id,pending.Uid,target);break;
                case Operation.Ready:
                    Unit(target).Rested=false;s.Emit("ready",seat,"重置 "+Name(target),pending.Id,pending.Uid,target);break;
                default:
                    Resolve(seat,new(pending.Ability.When,ins.Op,1),target,source:pending.Id);break;
                }
            }
            int next=i+1;
            if(ins.Op==Operation.CycleForBoard && action.Amount>0 && s.Winner<0){
                steps=[..steps.Take(i+1),..Enumerable.Repeat(new Instruction(Operation.Discard),action.Amount),..steps.Skip(i+1)];
                pending=pending with {Ability=pending.Ability with {Plan=pending.Ability.Plan with {Steps=steps}}};
            }
            if(failedMill || ins.ContinueIfDeployed==true && action.Hand<0)next=steps.Length;
            if(ins.Op==Operation.DeclareRivalCost && (s.Sides[1-seat].Draw.Count==0 ||
                pool[s.Sides[1-seat].Draw[^1]].Cost!=action.Target))next=steps.Length;
            if(ins.Op==Operation.ReturnDonCost && pending.Ability.MinAttached>0 && FindSource(pending) is {} sourceAfterPayment &&
                sourceAfterPayment.Attached<pending.Ability.MinAttached)next=steps.Length;
            if(ins.LifeMoveCost==true && (action.Target<0 || s.Loss==null && s.Sides[1-seat].Board.Any(u=>u.Uid==action.Target)))next=steps.Length;
            if(ins.Op==Operation.RevealEnemyHand && !RevealEnemyHand(seat,action,ins))next=steps.Length;
            if(recycledSource || replacedLifeCost || ins.Op==Operation.AddFaceLife && action.Hand<0 && action.Amount==0)next=steps.Length;
            if(ins.Op==Operation.RevealTop && (Mine.Draw.Count==0 ||
                !Effects.Matches(pool[Mine.Draw[^1]],null,ins.Where,pool[Mine.Draw[^1]].Power)))next=steps[^1].Op==Operation.BottomRevealed?steps.Length-1:steps.Length;
            if(ins.Op is Operation.RestSelf or Operation.TrashSelf){
                var conditions=pending.Ability.Plan;
                if(Mine.Total<conditions.MinDon ||
                   conditions.RequiresLeaderTrait is {} trait && pool[Mine.Leader.Id].Traits?.Contains(trait)!=true ||
                   conditions.OwnCharacterCost is {} min && !Mine.Board.Any(u=>FieldCost(u)>=min))next=steps.Length;
            }
            if(ins.Op==Operation.RestCost && pending.Ability.Plan.EitherCharacterCost is {} needed &&
                !HasCostOnEitherSide(needed))next=steps.Length;
            if(ins.Op==Operation.FromTrash && action.Amount==0)
                while(next<steps.Length && steps[next].Op==Operation.FromTrash)next++;
            if(ins.Op==Operation.Deploy && action.Hand<0 && ins.IndependentDeploy!=true)
                while(next<steps.Length && steps[next].Op==Operation.Deploy)next++;
            int? paid=ins.Op switch{
                Operation.PayAnyDon=>action.Cost,
                Operation.DiscardAny=>flow?.Chosen?.Length??0,
                Operation.Bounce when ins.Aim==Aim.Ally && ins.Count>1=>action.Targets?.Count(uid=>Mine.Board.All(u=>u.Uid!=uid))??0,
                _=>null
            };
            if(paid==0 && next<steps.Length && steps[next].Op is Operation.CombatPerDon or Operation.CombatPerCard)next++;
            if(next<steps.Length && steps[next].ExcludePrior==true && action.Targets is not {Length:1})next++;
            if(next<steps.Length && s.Winner<0)s.Flow=new(pending,next,paid,played,RevealedHand:shown,ReturnedId:returned,TrashLimit:trashLimit,
                Chosen:ins.PrepareDeploy==true?action.Targets:ins.RevealedOnly==true && action.Hand>=0?
                    flow!.Chosen!.Where(h=>h!=action.Hand).Select(h=>h>action.Hand?h-1:h).ToArray():null,
                PreviousTarget:steps[next].ExcludePrior==true?action.Targets![0]:null);
            if(ins.Op==Operation.DirectDamage){
                int damaged=ins.SelfDamage==true?seat:1-seat;

                s.Direct=new(damaged,s.Resume,s.Flow,s.Damage,s.Banish,s.DamageDraw,s.Direct);
                s.DamageDraw=null;s.Flow=null;
                s.Damage=1;s.Banish=false;BeginDamage();return;
            }
            if(s.Flow!=null && steps[next].Op==Operation.PlayTopLife)ExposeLife(seat,false);
        }else if(pending.Ability.When==Timing.Main && FindSource(pending) is {} canceled && i==0){
            canceled.Used=false;
        }
        Continue(s.Resume);
    }

    void Schedule(int owner,int uid,Card card,Ability a)
    {
        if(Gate(owner,a))s.Queue.Add(new(owner,uid,card.Id,a));
    }

    object[] VisibleQueue()
    {
        object Current(Pending q,int index){
            var steps=q.Ability.Plan?.Steps;
            return new{id=q.Id,source=q.Uid,seat=q.Owner,step=index+1,total=steps?.Length??1,
                description=q.Ability.Plan?.Alternative!=null && index==ModeIndex(q.Ability.Plan)?"选择一个效果":steps!=null?Effects.Describe(steps[index]):q.Ability.Op.ToString()};
        }
        var list=new List<object>();
        if(s.Flow!=null)list.Add(Current(s.Flow.Effect,s.Flow.Index));
        list.AddRange(s.Queue.Select(q=>Current(q,0)));
        return list.ToArray();
    }
}
