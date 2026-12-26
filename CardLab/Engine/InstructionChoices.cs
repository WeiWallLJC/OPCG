namespace CardLab;

internal sealed partial class Referee
{
    IEnumerable<Piece> KnockOutCostTargets(int seat,Filter? where)=>s.Sides[seat].Board.Where(u=>
        OnBoard(u,seat,where) && !KOProtected(seat,u,true,opposing:false));

    IEnumerable<Piece> AttachTargets(Pending q,Instruction ins,int[]? already)=>
        Mine.Units().Where(u=>(ins.SourceOnly!=true || u.Uid==q.Uid) &&
            already?.Contains(u.Uid)!=true && OnBoard(u,s.Actor,ins.Where));

    // Also used to describe possible follow-ups before the initiating move.
    // A paid play may carry a one-shot discount which does not apply here.
    bool HandDeployment(Card card,Instruction ins)
    {
        if(card.Kind==CardKind.Stage ? ins.Op!=Operation.DeployPermanent :
            card.Kind!=CardKind.Character || PlayRestricted(Mine,card,true))return false;
        int cost=HandCost(card,s.Actor,false);
        return (ins.MaxCostByOwnDon!=true || cost<=Mine.Total) &&
            (ins.MaxCostByEnemyDon!=true || card.Cost<=s.Sides[1-s.Actor].Total) &&
            Effects.Matches(card,null,ins.Where,card.Power,fieldCost:cost);
    }

    // Costs and private choices are not pre-expanded into the action which
    // started the effect. They use the current hand and the remaining DON.
    bool OfferSpecial(List<Choice> moves,Pending q,int index,Instruction ins)
    {
        var p=Mine;
        void Add(string kind,string label,int hand=-1,int target=-1,int cost=0,int[]? slots=null){
            string key=$"{kind}:{q.Uid}:{index}:{hand}:{target}:{cost}"+(slots==null?"":":"+string.Join(",",slots));
            moves.Add(new(key,kind,q.Id+" · "+label,q.Uid,hand,target,Cost:cost,Targets:slots));
        }
        void Decline()=>Add("decline","不支付，结束效果");
        int[] Matching()=>Enumerable.Range(0,p.Hand.Count).Where(i=>{
            var c=pool[p.Hand[i]];
            return Effects.Matches(c,null,ins.Where,c.Power,fieldCost:ins.Op is Operation.Deploy or Operation.DeployPermanent?HandCost(c,s.Actor,false):c.Cost);
        }).ToArray();
        switch(ins.Op){
        case Operation.InvokeHandEvent:
            Add("handEvent","不发动事件");
            foreach(int slot in Matching()){
                var evt=pool[p.Hand[slot]];
                if(At(evt,Timing.Main) is not {} main || !Enabled(s.Actor,main) || main.DonCost>p.Active)continue;
                foreach(int id in Targets(s.Actor,main,-1))
                    Add("handEvent","发动 "+evt.Id+(id<0?"":" → "+Name(id)),slot,id,main.DonCost);
            }
            break;
        case Operation.EndAddDon:Add("effect",Effects.Describe(ins));break;
        case Operation.BounceStage:
            Add("bounceStage","不收回舞台");
            foreach(var side in s.Sides)if(side.Stage is {} stageCard)Add("bounceStage","收回 "+Name(stageCard.Uid),target:stageCard.Uid);
            break;
        case Operation.ReturnActiveOrPenalty:
        case Operation.OpponentAddDon:
        case Operation.PeekRivalTop:Add("effect",Effects.Describe(ins));break;
        case Operation.DeclareRivalCost:
            // Use the card pool, never an opponent hand or hidden deck, for the available numbers.
            for(int cost=0;cost<=pool.Values.Max(c=>c.Cost)+1;cost++)Add("declareCost","宣言费用 "+cost,target:cost);
            break;
        case Operation.ThroughCostBoost when ins.Aim==Aim.Self:case Operation.TrashAllies:case Operation.LockEffectDraw:
        case Operation.ReadyAtEnd:Add("effect",Effects.Describe(ins));break;
        case Operation.BothTrashLife:Add("effect",Effects.Describe(ins));Add("decline","不发动");break;
        case Operation.TrashAllLifeCost:
            if(p.Life.Count>0)Add("payAllLife",Effects.Describe(ins));
            Decline();break;
        case Operation.InvokeHandTrigger:OfferHandTrigger(moves,q,index,ins);break;
        case Operation.ChooseTurnKeyword:OfferTurnKeyword(moves,q,index,ins);break;
        case Operation.ChooseKeyword:
            foreach(var (key,name) in Effects.KeywordOptions(ins))Add("keyword","获得"+name,target:(int)key);
            break;
        case Operation.RevealRivalAndDraw:Add("effect",Effects.Describe(ins));break;
        case Operation.RecycleForPower:OfferTrashPayment(moves,q,index,ins);break;
        case Operation.RecycleRival:
            Add("recycleRival","不放回牌底");
            var otherTrash=s.Sides[1-s.Actor].Trash;
            for(int i=0;i<otherTrash.Count;i++)Add("recycleRival","将 "+otherTrash[i]+" 放到对方牌底",target:i);
            break;
        case Operation.HandFaceLife:
        case Operation.AddFaceLife:OfferFaceLife(moves,q,index,ins);break;
        case Operation.Heal when ins.Mandatory==true:
        case Operation.TrashFaceLife:case Operation.OrderLife:case Operation.SearchLife:
        case Operation.DeployTop:case Operation.ReturnSelf:case Operation.TrashTopLife:
            Add("effect",Effects.Describe(ins));break;
        case Operation.HandTop:
            for(int h=0;h<p.Hand.Count;h++)Add("handTop","放到牌顶 "+p.Hand[h],hand:h);
            if(ins.EitherDeckEnd==true)
                for(int h=0;h<p.Hand.Count;h++)Add("handBottom","放到牌底 "+p.Hand[h],hand:h);
            if(ins.Mandatory!=true)Decline();
            else if(p.Hand.Count==0)Add("unmet","没有手牌可放回");
            break;
        case Operation.TrashLifeCost:
            if(p.Life.Count>0)Add("trashLifeCost","弃置最上方的生命",target:1);
            if(p.Life.Count>1 && ins.TopOnly!=true)Add("trashLifeCost","弃置最下方的生命",target:0);
            Decline();break;
        case Operation.RevealEnemyHand:OfferEnemyHand(moves,q,index,ins);break;
        case Operation.FlipEdgeDown:case Operation.FlipEdgeUp:
            bool down=ins.Op==Operation.FlipEdgeDown;
            foreach(int edge in LifeEdges(p,down))
                Add(down?"flipDown":"showLife",(down?"翻回背面":"翻开")+(edge==p.Life.Count-1?"最上方":"最下方")+"生命",target:edge);
            Decline();break;
        case Operation.FlipLifeDownCost:
            if(ins.RestSource==true && (FindSource(q) is not {} flipPayer || !CanRest(flipPayer))){Decline();break;}
            foreach(int i in (p.FaceUp??[]).Where(i=>ins.TopOnly!=true || i==p.Life.Count-1))Add("flipDown",$"将生命区第 {p.Life.Count-i} 张 {p.Life[i]} 翻回背面",target:i);
            Decline();break;
        case Operation.InspectLife:OfferLifeLook(moves,q,index);break;
        case Operation.ReturnPairCost:
            if(FindSource(q)!=null)
                for(int i=0;i<p.Trash.Count;i++){
                    var card=pool[p.Trash[i]];
                    if(!Effects.Matches(card,null,ins.Where,card.Power))continue;
                    Add("returnPair",$"先放本卡，再放废弃区第 {i+1} 张 {card.Id}",target:i,slots:[0]);
                    Add("returnPair",$"先放废弃区第 {i+1} 张 {card.Id}，再放本卡",target:i,slots:[1]);
                }
            Decline();break;
        case Operation.ReturnToShuffle:
        case Operation.TrashToBottomCost:
            if(ins.RestSource==true && (FindSource(q) is not {} paying || !CanRest(paying) || p.Active<(ins.Pay??0))){Decline();break;}
            if(ins.Count>1 || ins.Where!=null){
                OfferTrashPayment(moves,q,index,ins);
                Decline();break;
            }
            for(int i=0;i<p.Trash.Count;i++)
                moves.Add(new($"bottomCost:{q.Uid}:{index}:{i+1}","bottomCost","将 "+p.Trash[i]+" 放到牌底",q.Uid,Amount:i+1));
            Decline();break;
        case Operation.GrantBanish when ins.Aim==Aim.Self:
        case Operation.GrantDoubleAttack when ins.Aim==Aim.Self:
        case Operation.ReturnRevealedTop:case Operation.RandomDiscard:case Operation.RevealTop:case Operation.AttackActive when ins.Aim==Aim.None:
            Add("effect",Effects.Describe(ins));break;
        case Operation.LeaderPowerCost:
            if(!p.Leader.Rested && (ins.RestSource!=true || FindSource(q) is {} donor && CanRest(donor)))
                Add("leaderCost",Effects.Describe(ins));
            Decline();break;
        case Operation.DrawOrHeal:
            if(p.Hand.Count+p.Life.Count>ins.Count){Add("unmet","手牌与生命合计超过上限");break;}
            Add("effect","抽 1 张牌");
            if(p.Board.Any(u=>OnBoard(u,s.Actor,ins.Where)))Add("heal","改为将牌顶加入生命",target:1);
            break;
        case Operation.RestCardsOrDon:OfferMixedRest(moves,q,index,ins);break;
        case Operation.EndTrashAlly when q.Ability.When==Timing.End:
            foreach(var u in p.Board.Where(x=>OnBoard(x,s.Actor,ins.Where)))
                Add("endTrash","弃置 "+Name(u.Uid),target:u.Uid);
            if(!p.Board.Any(x=>OnBoard(x,s.Actor,ins.Where)))Add("effect","没有需要弃置的人物");
            break;
        case Operation.EndTrashAlly:case Operation.MirrorLeader:case Operation.LockLeaderTarget:case Operation.BattleGuard:Add("effect",Effects.Describe(ins));break;
        case Operation.BottomHandRedraw:
            foreach(var slot in Enumerable.Range(0,p.Hand.Count).Except(s.Flow?.Chosen??[]))
                Add("orderHand",$"按抽取顺序选择第 {(s.Flow?.Chosen?.Length??0)+1} 张放底的牌 {p.Hand[slot]}",hand:slot);
            Add("decline","不将手牌放回牌底");break;
        case Operation.RestNextMain:case Operation.OpponentBottomCharacter:
        case Operation.OpponentHandBottom:case Operation.OpponentReturnCharacter:case Operation.ResetOpponentHand:Add("effect",Effects.Describe(ins));break;
        case Operation.DirectDamage when ins.OptionalTarget==true:
            Add("effect","给予对方 1 点伤害");Decline();break;
        case Operation.MatchRivalLeader:case Operation.ShieldGroupBattle:Add("effect",Effects.Describe(ins));break;
        case Operation.MillEither:
            Add("millSide","弃置己方牌顶 "+ins.Count+" 张",target:s.Actor);
            Add("millSide","弃置对方牌顶 "+ins.Count+" 张",target:1-s.Actor);
            Decline();break;
        case Operation.CycleForBoard:
            int size=p.Board.Count(u=>OnBoard(u,s.Actor,ins.Where));
            moves.Add(new($"cycle:{q.Uid}:{index}","effect",$"抽 {size} 张，弃 {size} 张",q.Uid,Amount:size));break;
        case Operation.InvokeTrashEvent:
            Add("trashEvent","不发动事件");
            for(int slot=0;slot<p.Trash.Count;slot++){
                var evt=pool[p.Trash[slot]];
                if(Effects.Matches(evt,null,ins.Where,evt.Power) && At(evt,Timing.Main)!=null)
                    Add("trashEvent","发动 "+evt.Id+" 的主要效果",target:slot);
            }
            break;
        case Operation.SilenceSelf:case Operation.DirectDamage:
            Add("effect",Effects.Describe(ins));break;
        case Operation.DiscardBottomCost:
            if(!p.HandDeployLocked || q.Ability.Plan?.Steps.ElementAtOrDefault(index+1)?.Op!=Operation.FromTrash)foreach(int h in Matching())
                foreach(var unit in s.Sides.SelectMany(side=>side.Board).Where(u=>FieldCost(u)<=ins.Count))
                    Add("discardCost",$"弃置 {p.Hand[h]} 并将 {Name(unit.Uid)} 放回牌底",hand:h,target:unit.Uid);
            Decline();break;
        case Operation.EndBounceSelf:case Operation.RevealBoostBottom:case Operation.RedrawHand:case Operation.BottomBattleRival:
        case Operation.EndTrashSelf:case Operation.LeaveAfterMill:case Operation.BattleBanish:
        case Operation.NextPlayDiscount:case Operation.OppDiscardOrLife:case Operation.NoOwnLifeToHand:case Operation.SuppressEnemyOnPlay:
        case Operation.OpponentRecycle:case Operation.BlindDiscard:case Operation.OpponentDiscard:case Operation.OpponentChoice:case Operation.TriggerToHand:
            Add("effect",Effects.Describe(ins));break;
        case Operation.PlayTrigger:
            if(p.HandDeployLocked)Add("unmet","本回合不能登场");
            else if(p.Board.Count<5)Add("playTrigger","触发登场");
            else foreach(var u in p.Board)Add("playTrigger","替换 "+Name(u.Uid),target:u.Uid);
            break;
        case Operation.TradeKO:
            if(q.Rival is int foe && s.Sides[1-q.Owner].Board.Any(u=>u.Uid==foe))
                Add("tradeKO","击倒 "+Name(foe)+"，成功后击倒自身",target:foe);
            Add("decline","不发动");break;
        case Operation.Heal:
            if(p.Draw.Count>0)Add("heal","牌库顶加入生命",target:1);
            Add("heal","不补生命",target:0);break;
        case Operation.HandToLife:
            Add("handLife","不补生命");
            foreach(int h in Matching())Add("handLife","放入生命区 "+p.Hand[h],hand:h);
            break;
        case Operation.CharacterToLife:{
            int[] sides=ins.BothLifeEdges==true?[s.Actor,1-s.Actor]:[ins.EnemyLifeEdges==true?1-s.Actor:s.Actor];
            Add("noLife","不选目标");
            foreach(int who in sides)foreach(var u in s.Sides[who].Board.Where(u=>OnBoard(u,who,ins.Where))){
                Add("addTop","正面放入生命区最上方 "+Name(u.Uid),target:u.Uid);
                if(ins.TopOnly!=true && (ins.OwnLifeEdges==true || ins.BothLifeEdges==true || ins.EnemyLifeEdges==true))Add("addBottom","正面放入生命区最下方 "+Name(u.Uid),target:u.Uid);
            }
            break;
        }
        case Operation.FromEither:case Operation.FromTrash:case Operation.Recover:case Operation.PlayTopLife:
            OfferZone(moves,q,index,ins);break;
        case Operation.RestSelf:
            if(FindSource(q) is {} src && CanRest(src) && p.Active>=(ins.Pay??0))
                Add("restSelf",ins.Pay!=null?$"支付 {ins.Pay} 咚并横置自身":"横置自身",cost:ins.Pay??0);
            if(ins.Mandatory==true){if(moves.All(a=>a.Source!=q.Uid))Add("effect","自身无法横置");break;}
            Decline();break;
        case Operation.SendBottom when ins.Aim==Aim.Self:
            Add("bottomSelf",Effects.Describe(ins));break;
        case Operation.Ready when ins.Aim==Aim.Self:
            Add("readySelf",ins.SkipRefresh==true?"重置自身，下次刷新阶段不重置":"重置自身");
            if(ins.OptionalTarget==true)Add("decline","不重置自身，保留下次刷新的重置");
            break;
        case Operation.GrantBlocker when ins.Aim==Aim.Self:
        case Operation.GrantRush when ins.Aim==Aim.Self:
        case Operation.ThroughBuff when ins.Aim==Aim.Self:
        case Operation.CombatBoost when ins.Aim==Aim.Self:
        case Operation.ProtectBoardFromEffects:
        case Operation.SearchDeck:case Operation.DeployFromLook:
        case Operation.DeployFromDeck:case Operation.ReorderTop:case Operation.ProtectBoardKO:
        case Operation.TurnBoost when ins.Aim==Aim.Self:
        case Operation.SelfDoubleAttack:
        case Operation.EndStage:case Operation.ExtraTurn:case Operation.RivalDiscardTo:case Operation.HideAllLife:
        case Operation.LifeOrPenalty:case Operation.CombatDouble:
        case Operation.BottomAfterBattle:case Operation.OpponentReturnDon:
        case Operation.CopyAttackerPower:case Operation.BattleBlocker:
        case Operation.RestrictBlock:Add("effect",Effects.Describe(ins));break;
        case Operation.OppLifeBottom:
            if(s.Sides[1-s.Actor].Life.Count>0)Add("oppLifeBottom","将对方最上方 1 张生命放到其牌底");
            Add("oppLifeBottom","不移动生命",target:0);
            break;
        case Operation.OppTrashLife:
            if(s.Sides[1-s.Actor].Life.Count>0)Add("trashLife","弃置对方最上方生命");
            if(ins.OptionalTarget==true || s.Sides[1-s.Actor].Life.Count==0)Add("trashLife","不弃置生命",target:0);
            break;
        case Operation.LifeTopCost:
            foreach(var unit in p.Board.Where(u=>OnBoard(u,s.Actor,ins.Where)))
                Add("lifeTopCost","生命区正面放入 "+Name(unit.Uid),target:unit.Uid);
            Decline();break;
        case Operation.FlipLifeCost:case Operation.LifePower:
            if(p.Active>=(ins.Pay??0) && p.Life.Count>=ins.Count && (ins.Op==Operation.LifePower || Enumerable.Range(1,ins.Count).All(n=>!FaceUp(p,p.Life.Count-n))))Add("showLife",Effects.Describe(ins),cost:ins.Pay??0);
            Decline();break;
        case Operation.OppTakeLife:
            if(s.Sides[1-s.Actor].Life.Count>=(ins.MinOppLife??1))Add("oppTake","对方最上方生命加入手牌");
            if(ins.Mandatory!=true || s.Sides[1-s.Actor].Life.Count<(ins.MinOppLife??1))
                Add("oppTake",ins.Mandatory==true?"没有可取的生命":"不取生命",target:0);
            break;
        case Operation.TakeLifeCost:
            if(p.NoOwnLifeToHand || ins.TrashSource==true && FindSource(q)==null){
                if(ins.Mandatory==true)Add("unmet","本回合不能因己方效果将生命加入手牌");
                else Decline();
                break;
            }
            if(ins.RestSource==true && (FindSource(q) is not {} rest || !CanRest(rest))){Decline();break;}
            if(p.Active<(ins.Pay??0)){Decline();break;}
            if(p.Life.Count>0)Add("takeLife","最上方生命加入手牌",target:1,cost:ins.Pay??0);
            if(p.Life.Count>1 && ins.TopOnly!=true)Add("takeLife","最下方生命加入手牌",target:0,cost:ins.Pay??0);
            if(ins.Mandatory!=true)Decline();
            else if(p.Life.Count==0)Add("unmet","没有生命牌可取");
            break;
        case Operation.Deploy:case Operation.DeployPermanent:
            if(index==0 && q.Ability.DonCost==0 && q.Ability.Plan!.Once==true)Add("decline","本次不发动，保留本回合次数");
            if(ins.RevealedOnly!=true)Add("deploy","不登场");
            for(int h=0;h<p.Hand.Count;h++){
                if(!HandDeployment(pool[p.Hand[h]],ins))continue;
                if(ins.RevealedOnly==true && s.Flow?.Chosen?.Contains(h)!=true)continue;
                if(ins.DifferentColor==true && pool[s.Flow!.ReturnedId!].Colors.Intersect(pool[p.Hand[h]].Colors).Any())continue;
                if(ins.DistinctNames==true && s.Flow?.PlayedIds?.Any(id=>pool[id].SameName(pool[p.Hand[h]]))==true)continue;
                if(ins.MaxTotalCost is int total && (s.Flow?.PlayedIds?.Sum(id=>HandCost(pool[id],s.Actor,false))??0)+HandCost(pool[p.Hand[h]],s.Actor,false)>total)continue;
                if(ins.Op==Operation.DeployPermanent && pool[p.Hand[h]].Kind==CardKind.Stage){
                    Add("deploy","从手牌登场舞台 "+p.Hand[h],hand:h);continue;
                }
                if(p.Board.Count<5)Add("deploy","从手牌登场 "+p.Hand[h],hand:h);
                else foreach(var unit in p.Board)Add("deploy","从手牌登场 "+p.Hand[h]+" 替换 "+Name(unit.Uid),h,unit.Uid);
            }
            if(ins.RevealedOnly==true && !moves.Any(a=>a.Source==q.Uid))Add("deploy","无可登场的已公开人物");
            break;
        case Operation.StageWithHand:
            if(p.Stage?.Uid==q.Uid)for(int h=0;h<p.Hand.Count;h++){
                Add("handBottom","先抽舞台，再抽 "+p.Hand[h],h,0);
                Add("handBottom","先抽 "+p.Hand[h]+"，再抽舞台",h,1);
            }
            Decline();break;
        case Operation.BattleDiscardShield:case Operation.BottomRevealed:case Operation.TrimLife:
            Add("effect",Effects.Describe(ins));break;
        case Operation.BottomCost:
            if(ins.RestSource==true && (FindSource(q) is not {} stagePayer || !CanRest(stagePayer))){Decline();break;}
            if(ins.Where?.Kind==CardKind.Stage){
                if(p.Stage is {} bottomStage && OnBoard(bottomStage,s.Actor,ins.Where))Add("bottomCost","舞台放回牌库底",target:bottomStage.Uid);
                if(ins.BothStages==true && s.Sides[1-s.Actor].Stage is {} rivalStage && OnBoard(rivalStage,1-s.Actor,ins.Where))
                    Add("bottomCost","对方舞台放回对方牌库底",target:rivalStage.Uid);
            }else foreach(var unit in p.Board.Where(u=>(ins.NotSelf!=true || u.Uid!=q.Uid) &&
                (ins.SourceOnly!=true || u.Uid==q.Uid) && OnBoard(u,s.Actor,ins.Where)))
                Add("bottomCost",Name(unit.Uid)+" 放回牌库底",target:unit.Uid);
            Decline();break;
        case Operation.Mill when ins.OptionalTarget==true && p.Draw.Count<ins.Count:Decline();break;
        case Operation.ReturnCost:
            int before=moves.Count;
            if(p.Active>=(ins.Pay??0))foreach(var unit in p.Board.Where(u=>(ins.NotSelf!=true || u.Uid!=q.Uid) && OnBoard(u,s.Actor,ins.Where)))
                Add("returnCost",(ins.Pay!=null?$"支付 {ins.Pay} 咚并":"")+"收回手牌 "+Name(unit.Uid),target:unit.Uid,cost:ins.Pay??0);
            if(ins.Mandatory==true){
                if(moves.Count==before)Add("unmet","没有可收回的人物");
                break;
            }
            Decline();break;
        case Operation.HandBottom:
            if(ins.Count==2){
                if(FindSource(q) is {} payingStage && CanRest(payingStage)){
                    for(int i=0;i<p.Hand.Count;i++)for(int j=0;j<p.Hand.Count;j++)if(i!=j)
                        Add("handBottom","横置本卡并按抽取顺序放牌底 "+p.Hand[i]+"、"+p.Hand[j],slots:[i,j]);
                }
                Decline();break;
            }
            for(int h=0;h<p.Hand.Count;h++)Add("handBottom",$"将手牌 {h+1} {p.Hand[h]} 放到牌库底",hand:h);
            if(ins.OptionalTarget==true)Decline();
            else if(p.Hand.Count==0)Add("effect","没有可放到牌库底的手牌");
            break;
        case Operation.PayAnyDon:
            for(int n=0;n<=Math.Min(ins.Count,p.Active);n++)
                Add("pay",n==0?"不横置咚":$"横置 {n} 张咚",cost:n);
            break;
        case Operation.Mill when ins.OptionalTarget==true:
            if(index==q.Ability.Plan!.Steps.Length-1){
                if(p.Draw.Count>0)Add("effect",Effects.Describe(ins));
                Add("decline","不弃置牌顶");
            }else{
                if(p.Draw.Count>=ins.Count)Add("effect",Effects.Describe(ins));
                Decline();
            }
            break;
        case Operation.TakeAllLifeCost:
            if(p.Life.Count>0 && !p.NoOwnLifeToHand && !Enumerable.Range(0,p.Life.Count).Any(i=>RedirectLife(p,i)))
                Add("takeAllLife",Effects.Describe(ins));
            Decline();break;
        case Operation.ReadyPermanent:
            Add("readyPermanent","不重置");
            foreach(var card in p.Field().Where(u=>u.Rested && OnBoard(u,q.Owner,ins.Where)))
                Add("readyPermanent","重置 "+Name(card.Uid),target:card.Uid);
            break;
        case Operation.SwapLeaderCombat:
            foreach(var ally in p.Board)Add("swapLeaderBase","与领袖互换基础力量 "+Name(ally.Uid),target:ally.Uid);
            if(p.Board.Count==0)Add("effect","没有可选人物");
            break;
        case Operation.FreezeUnitOrStage:
            Add("freezeField","不选择目标");
            var enemy=s.Sides[1-q.Owner];
            foreach(var unit in enemy.Field().Where(u=>u!=enemy.Leader && u.Rested))
                Add("freezeField",Name(unit.Uid)+" 下次刷新不重置",target:unit.Uid);
            break;
        case Operation.RivalDonCost:case Operation.GiveRivalDonFromField:case Operation.GiveEitherDon:
            OfferSharedDon(moves,q,index,ins);break;
        case Operation.FreezeAny:OfferFreezeAny(moves,q,index,ins.Count);break;
        case Operation.WeakenByGiven:case Operation.EndFreeze:
        case Operation.ReadyAfterDuel:case Operation.LimitHighCostPlays:case Operation.LockPaidPlay:
        case Operation.EndHeal:case Operation.EndReadyDon:case Operation.LockHandDeploy:case Operation.LockCharacterReadyDon:
        case Operation.Mill:case Operation.AttackTax:case Operation.RushVsCharacter:case Operation.SearchTrash:
        case Operation.SetFieldBase:case Operation.LeaderTurnBoost:case Operation.LeaderCombatBoost:
        case Operation.Search:case Operation.SearchHidden:
        case Operation.LeaderBonus:case Operation.SetBase when ins.Aim!=Aim.OwnField:case Operation.Revive:
            Add("effect",Effects.Describe(ins));
            if(q.Ability.When==Timing.Start && index==0)Add("decline","不发动");
            else if(ins.OptionalTarget==true)Add("decline","不选择目标");break;
        case Operation.Reveal:{
            int cost=ins.Pay??0;
            void Show(int[] slots)=>Add(ins.AttachLeaderAsCost==true?"revealAttach":"reveal",(cost>0?$"横置 {cost} 咚，":"")+"展示 "+
                string.Join("、",slots.Select(h=>$"手牌 {h+1} {p.Hand[h]}")),cost:cost,slots:slots);
            if(p.Active>=cost+(ins.AttachLeaderAsCost==true?1:0) && (ins.RestSource!=true || FindSource(q) is {} toRest && CanRest(toRest))){
                int[] matches=Matching();
                foreach(int h in matches)
                    if(ins.Count==1)Show([h]);
                    else {
                        if(ins.PrepareDeploy==true)Show([h]);
                        foreach(int j in matches.Where(j=>j>h)){
                            if(ins.Count==2)Show([h,j]);
                            else foreach(int k in matches.Where(k=>k>j))Show([h,j,k]);
                        }
                    }
            }
            Decline();break;
        }
        case Operation.ChooseRemoval:
            Add("noRemoval","不选人物");
            if(ins.BounceOrBottom==true){
                foreach(int side in new[]{s.Actor,1-s.Actor})
                    foreach(var u in s.Sides[side].Board.Where(u=>OnBoard(u,side,ins.Where))){
                        Add("returnCharacter","将 "+Name(u.Uid)+" 收回手牌",target:u.Uid);
                        Add("bottomCharacter","将 "+Name(u.Uid)+" 放回牌底",target:u.Uid);
                    }
                break;
            }
            foreach(var unit in s.Sides[1-s.Actor].Board.Where(u=>OnBoard(u,1-s.Actor,ins.Where))){
                Add("koCharacter","击倒 "+Name(unit.Uid),target:unit.Uid);
                Add("returnCharacter","将 "+Name(unit.Uid)+" 放回手牌",target:unit.Uid);
                if(ins.EnemyLifeEdges==true){
                    Add("addTop","将 "+Name(unit.Uid)+" 正面放至生命区顶部",target:unit.Uid);
                    Add("addBottom","将 "+Name(unit.Uid)+" 正面放至生命区底部",target:unit.Uid);
                }
            }
            break;
        case Operation.DiscardTo:
        case Operation.EndDiscardTo:{
            int excess=p.Hand.Count-ins.Count;
            if(ins.Op==Operation.EndDiscardTo && q.Ability.When!=Timing.End || excess<=0){
                Add("effect",ins.Op==Operation.EndDiscardTo && q.Ability.When!=Timing.End?Effects.Describe(ins):"手牌未超过上限，无需弃牌");
                break;
            }
            int[] chosen=s.Flow?.Chosen??[];
            for(int h=0;h<p.Hand.Count;h++)
                if(!chosen.Contains(h))Add("pickDiscard",$"选择第 {chosen.Length+1}/{excess} 张弃牌 · 手牌 {h+1} {p.Hand[h]}",hand:h);
            break;
        }
        case Operation.TrashAllyCost:
            if(ins.OrDiscard==true)
                for(int h=0;h<p.Hand.Count;h++)Add("discardCost","弃置手牌 "+p.Hand[h],hand:h);
            if(ins.RestSource!=true || FindSource(q) is {} allyPayer && CanRest(allyPayer))
                foreach(var u in p.Board.Where(u=>(ins.NotSelf==false || u.Uid!=q.Uid) && OnBoard(u,s.Actor,ins.Where)))
                    Add("trashAlly","弃置 "+Name(u.Uid)+(ins.RestSource==true?" 并横置自身":""),target:u.Uid);
            Decline();break;
        case Operation.KnockOutCost:
            if(p.Active>=(ins.Pay??0))foreach(var u in q.Ability.When==Timing.Attack
                ?p.Board.Where(u=>(ins.NotSelf!=true || u.Uid!=q.Uid) && OnBoard(u,s.Actor,ins.Where))
                :KnockOutCostTargets(s.Actor,ins.Where))
                Add("koCost","击倒己方 "+Name(u.Uid)+" 继续",target:u.Uid,cost:ins.Pay??0);
            Decline();break;
        case Operation.DiscardAny:{
            var chosen=s.Flow?.Chosen??[];
            foreach(int h in Matching())
                if(!chosen.Contains(h) && (ins.Count==1 || chosen.Length<ins.Count))Add("pickDiscard",$"选择手牌 {h+1} {p.Hand[h]}（已选 {chosen.Length} 张）",hand:h);
            Add("commitDiscard",chosen.Length==0?"不弃牌":$"确认弃置已选的 {chosen.Length} 张手牌");
            break;
        }
        case Operation.Discard:case Operation.DiscardCost:{
            if(ins.TrashSource==true && FindSource(q)==null){Decline();break;}
            int[] slots=Matching();
            bool optional=ins.Op==Operation.DiscardCost;
            if(ins.Count==3){
                foreach(int i in slots)foreach(int j in slots.Where(x=>x>i))foreach(int k in slots.Where(x=>x>j))
                    Add("discardCost",$"弃置手牌 {i+1}、{j+1}、{k+1}",slots:[i,j,k]);
                Decline();break;
            }
            if(ins.Count==2){
                foreach(int i in slots)foreach(int j in slots.Where(x=>x>i))
                    if(p.Active>=(ins.Pay??0))Add("discardCost",$"弃置第 {i+1} 张 {p.Hand[i]} 和第 {j+1} 张 {p.Hand[j]}",slots:[i,j],cost:ins.Pay??0);
                Decline();break;
            }
            if(ins.StageAlternative!=null && p.Stage is {} st && pool[st.Id].Name==ins.StageAlternative)
                Add("discardCost","弃置舞台 "+st.Id,target:st.Uid);
            if(p.Active>=(ins.Pay??0) && (ins.RestSource!=true || FindSource(q) is {} payer && CanRest(payer)))foreach(int h in slots)Add(optional?"discardCost":"discard",
                (ins.Pay!=null?$"支付 {ins.Pay} 咚并":"")+$"弃置手牌 {h+1} {p.Hand[h]}"+(ins.TrashSource==true?"并弃置自身":""),hand:h,cost:ins.Pay??0);
            if(optional)Decline();
            else if(slots.Length==0)Add("effect","没有可弃置的手牌");
            break;
        }
        case Operation.RestCost:
            if(ins.Count is 3 or 4){
                var choices=RestOptions(s.Actor,null).ToArray();
                for(int mask=0;mask<(1<<choices.Length);mask++){
                    int don=ins.Count-System.Numerics.BitOperations.PopCount((uint)mask);
                    if(don<0 || don>p.Active)continue;
                    var selected=choices.Where((_,i)=>(mask&(1<<i))!=0).Select(u=>u.Uid).ToArray();
                    Add("restCost",$"横置 {don} 张咚 "+string.Join("、",selected.Select(Name)),
                        target:selected.FirstOrDefault(-1),slots:selected,cost:don);
                }
                Decline();break;
            }
            if(ins.ReturnWithRest is {} allyCost){
                foreach(var payer in RestOptions(s.Actor,null).Where(u=>OnBoard(u,s.Actor,ins.Where)))
                    foreach(var unit in p.Board.Where(u=>OnBoard(u,s.Actor,allyCost)))
                        Add("restCost","横置 "+payer.Id+" 并收回 "+Name(unit.Uid),target:payer.Uid,slots:[payer.Uid,unit.Uid]);
                Decline();break;
            }
            if(ins.Count==2){
                var field=RestOptions(s.Actor,null).Where(u=>ins.SourceOnly==true && u.Uid==q.Uid || OnBoard(u,s.Actor,ins.Where)).ToArray();
                bool allowDon=ins.Where==null;
                if(allowDon && p.Active>=2)Add("restCost","横置 2 张咚",cost:2);
                foreach(var u in field){
                    if(allowDon && p.Active>0)Add("restCost",$"横置 {u.Id} #{u.Uid} 与 1 张咚",target:u.Uid,cost:1);
                    foreach(var v in field.Where(x=>x.Uid>u.Uid && (ins.SourceOnly!=true || x.Uid==q.Uid || u.Uid==q.Uid)))
                        Add("restCost",$"横置 {u.Id} #{u.Uid} 与 {v.Id} #{v.Uid}",target:u.Uid,slots:[u.Uid,v.Uid],cost:ins.Pay??0);
                }
                Decline();break;
            }
            if(ins.Where==null && p.Active>0)Add("restCost","横置 1 张咚",cost:1);
            foreach(var u in RestOptions(s.Actor,ins.LeaderAttribute).Where(u=>ins.Where==null || OnBoard(u,s.Actor,ins.Where)))
                Add("restCost",$"横置 {u.Id} #{u.Uid}",target:u.Uid);
            Decline();break;
        case Operation.TrashSelf:
            if(FindSource(q)!=null && p.Active>=(ins.Pay??0)){
                if(ins.Where==null)Add("trashSelf",Effects.Describe(ins),cost:ins.Pay??0);
                else foreach(var ally in TrashWithSource(s.Actor,q.Uid,ins.Where))
                    Add("trashSelf","弃置此卡与 "+Name(ally.Uid),target:ally.Uid,cost:ins.Pay??0);
            }
            Decline();break;
        case Operation.TransferDon:
            Add("transferDon","不转移咚");
            foreach(var target in p.Board.Where(x=>OnBoard(x,s.Actor,ins.Where)))
                for(int n=1;n<=Math.Min(ins.Count,p.Units().Where(src=>src.Uid!=target.Uid).Sum(src=>src.Attached));n++)
                    moves.Add(new($"transferDon:{q.Uid}:{index}:{target.Uid}:{n}","transferDon",
                        $"转移 {n} 张已附着咚给 "+Name(target.Uid),q.Uid,Target:target.Uid,Amount:n));
            break;
        case Operation.ReadySelfOrDon:
            if(FindSource(q)!=null)Add("readySelf","重置自身");
            Add("select","不重置咚");
            if(p.Rested>0)moves.Add(new($"select:{q.Uid}:{index}:ready","select","重置 1 张咚",q.Uid,Amount:1));
            break;
        case Operation.FreezeDon:
            Add("lockDon","不选咚");
            foreach(int id in s.Sides[1-s.Actor].Don?.Ids("rested")??[])
                moves.Add(new($"freezeDon:{q.Uid}:{index}:{id}","freezeDon",$"冻结对方横置咚 #{id}",q.Uid,Amount:id));
            break;
        case Operation.GiveRivalDon:
            Add("skipRivalDon","不贴咚");
            var rivalSide=s.Sides[1-s.Actor];
            foreach(var token in rivalSide.Don?.Cards??[])
                if(token.Zone=="rested" || token.Zone=="active" && ins.RestedEntry!=true)
                    foreach(var host in rivalSide.Board)moves.Add(new($"giveRivalDon:{q.Uid}:{index}:{token.Uid}:{host.Uid}","giveRivalDon",
                        $"对方咚 #{token.Uid} 附着至 "+Name(host.Uid),q.Uid,Target:host.Uid,Amount:token.Uid));
            break;
        case Operation.RecoverSelf:
            if(p.Trash.Contains(q.Id))Add("recoverSelf",Effects.Describe(ins));
            if(ins.Mandatory==true && p.Trash.Contains(q.Id))break;
            Decline();break;
        case Operation.BreakStageCost:
            if(p.Stage is {} payStage && OnBoard(payStage,s.Actor,ins.Where))Add("breakStage",Effects.Describe(ins));
            Decline();
            break;
        case Operation.LockBlockers:case Operation.DiscardHand:Add("effect",Effects.Describe(ins));break;
        case Operation.AttachActiveCost:
            if(p.Active>=ins.Count)foreach(var u in AttachTargets(q,ins,null).Where(x=>ins.NotSelf!=true || x.Uid!=q.Uid))
                moves.Add(new($"attachCost:{q.Uid}:{index}:{u.Uid}","attach",
                    $"贴 {ins.Count} 张活动咚给 "+Name(u.Uid),q.Uid,Target:u.Uid,Amount:ins.Count));
            Decline();break;
        case Operation.AttachRested:
            Add("attachRested","不附着");
            for(int n=1;n<=Math.Min(ins.Count,p.Rested);n++)
                    foreach(var u in AttachTargets(q,ins,s.Flow?.Chosen))
                    moves.Add(new($"attachRested:{q.Uid}:{index}:{u.Uid}:{n}","attachRested",
                        $"贴 {n} 张横置咚给 "+Name(u.Uid),q.Uid,Target:u.Uid,Amount:n));
            break;
        case Operation.StageKO:
            Add("stageKO","不选择舞台");
            if(s.Sides[1-s.Actor].Stage is {} enemyStage && OnBoard(enemyStage,1-s.Actor,ins.Where))Add("stageKO","击倒对方舞台 "+enemyStage.Id,target:enemyStage.Uid);
            break;
        default:return false;
        }
        return true;
    }

    void MoveStage(int seat,bool ko)
    {
        var side=s.Sides[seat];var stage=side.Stage!;
        side.Stage=null;side.Trash.Add(stage.Id);
        s.Emit(ko?"stageKO":"stageOut",seat,stage.Id+(ko?" 被击倒":" 已弃置"),stage.Id,stage.Uid);
    }

    void SpecialStep(Pending q,Instruction ins,Choice a)
    {
        int seat=q.Owner;
        var p=Mine;
        switch(ins.Op){
        case Operation.InspectLife:InspectLife(a);break;
        case Operation.OrderLife:BeginLifeOrder(seat,ins.MoveOneToDeck==true,ins.EnemyLifeEdges==true);break;
        case Operation.SearchLife:BeginLook(q,ins);break;
        case Operation.TrashFaceLife:
            foreach(int i in (p.FaceUp??[]).OrderDescending().ToArray())TrashLife(seat,i);
            break;
        case Operation.AddFaceLife:
        case Operation.HandFaceLife:
            if(a.Hand>=0 || a.Amount>0){
                var cardId=a.Hand>=0?LeaveHand(p,a.Hand):Pop(p.Trash,a.Amount-1);
                if(ins.OwnLifeEdges==true && a.Amount==1){InsertLifeBottom(seat,cardId);break;}
                p.Life.Add(cardId);
                s.Emit("toLife",seat,cardId+(a.Hand>=0?" 从手牌":" 从废弃区")+"加入生命",cardId);
                ExposeLife(seat,true);
            }
            break;
        case Operation.ReturnSelf:if(p.Board.Any(u=>u.Uid==q.Uid))Remove(seat,q.Uid,false,bounce:true);break;
        case Operation.InvokeHandEvent:
            if(a.Hand>=0){
                var evt=pool[LeaveHand(p,a.Hand)];p.Trash.Add(evt.Id);
                var main=At(evt,Timing.Main)!;
                if(main.Plan!=null)s.Queue.Insert(0,new(seat,-1,evt.Id,main));
                else Resolve(seat,main,a.Target);
                EnemyResponds(seat,originalCost:evt.Cost);
            }
            break;
        case Operation.OpponentAddDon:
            if(s.Sides[1-seat].Total<s.Sides[1-seat].DonCapacity)s.OtherDecision=new(1-seat,ins.Op);
            break;
        case Operation.BounceStage:
            if(a.Target>=0){
                int stageSeat=s.Sides[0].Stage?.Uid==a.Target?0:1;
                var owner=s.Sides[stageSeat];string stageId=owner.Stage!.Id;
                owner.Stage=null;owner.Hand.Add(stageId);(owner.ShownHand??=[]).Add(stageId);
                s.Emit("returned",stageSeat,stageId+" 收回手牌",stageId,a.Target);
            }
            break;
        case Operation.ReturnActiveOrPenalty:
            if(s.Sides[1-seat].Active>0)s.OtherDecision=new(1-seat,ins.Op);
            break;
        case Operation.EndAddDon:
            (s.AtEnd??=[]).Add(new(seat,q.Uid,q.Id,new(Timing.End,Operation.Sequence,1,Plan:new([new(Operation.AddDon)]))));
            break;
        case Operation.PeekRivalTop:
            var rivalDeck=s.Sides[1-seat];
            if(rivalDeck.Draw.Count>0){
                rivalDeck.RivalTop=!rivalDeck.PublicTop;
                s.Emit("look",seat,"查看对方牌顶 1 张",q.Id,q.Uid);
                s.Emit("privateLook",seat,"对方牌顶 "+rivalDeck.Draw[^1],rivalDeck.Draw[^1],audience:seat);
            }
            break;
        case Operation.ThroughCostBoost when ins.Aim==Aim.Self:
            if(FindSource(q) is {} timedCostSource)timedCostSource.ThroughCost+=ins.Value!.Value;
            break;
        case Operation.LockEffectDraw:p.OwnEffectDrawLocked=true;break;
        case Operation.InvokeHandTrigger:UseHandTrigger(seat,a);break;
        case Operation.ChooseTurnKeyword:UseTurnKeyword(seat,a);break;
        case Operation.TrashAllLifeCost:
            while(p.Life.Count>0)TrashLife(seat,p.Life.Count-1);
            break;
        case Operation.TrashAllies:
            RemoveBatch(seat,p.Board.Select(u=>u.Uid).ToArray(),trash:true,ownEffect:true,source:q);
            if(ins.BothFields==true)RemoveBatch(1-seat,s.Sides[1-seat].Board.Select(u=>u.Uid).ToArray(),trash:true,source:q);
            break;
        case Operation.DeclareRivalCost:ShowTop(1-seat,q.Uid);break;
        case Operation.ReadyAtEnd:
            if(ins.Where!=null)(s.AtEnd??=[]).Add(q with {Ability=new(Timing.End,Operation.Sequence,1,Plan:new([new(Operation.Ready,Aim:Aim.Ally,All:true,Where:ins.Where)]))});
            else if(FindSource(q) is {} endSource)ScheduleEndFor(seat,endSource,Operation.Ready);
            break;
        case Operation.BothTrashLife:
            TrashLife(seat,p.Life.Count-1);TrashLife(1-seat,s.Sides[1-seat].Life.Count-1);break;
        case Operation.RevealRivalAndDraw:{
            var foe=s.Sides[1-seat];
            RevealHand(foe,foe.Hand);
            foreach(string id in foe.Hand.Order(StringComparer.Ordinal))s.Emit("show",1-seat,"公开手牌 "+id,id);
            Draw(1-seat,1);
            break;
        }
        case Operation.RecycleRival:
            if(a.Target>=0)PayTrashCost(1-seat,[a.Target]);
            break;
        case Operation.RecycleForPower:{
            PayTrashCost(seat,a.Targets!);
            int power=a.Targets!.Length/ins.Count*ins.Value!.Value;
            if(power>0 && FindSource(q) is {} attacker){
                attacker.TurnPower+=power;
                s.Emit("power",seat,Name(attacker.Uid)+" 本回合力量 +"+power,q.Id,attacker.Uid);
            }
            break;
        }
        case Operation.DeployTop:BeginLook(q,ins);break;
        case Operation.HandTop:{
            var id=ConcealFromHand(p,a.Hand);
            p.Draw.Add(id);p.KnownTop++;p.PublicTop=false;
            s.Emit("handToDeck",seat,"将 1 张手牌放回牌顶");
            break;
        }
        case Operation.TrashLifeCost:TrashLife(seat,a.Target==1?p.Life.Count-1:0);break;
        case Operation.TrashTopLife:TrashLife(seat,p.Life.Count-1);break;
        case Operation.FlipEdgeUp:
            p.FaceUp=[..p.FaceUp??[],a.Target];
            if(p.KnownLife?.Contains(a.Target)!=true)p.KnownLife=[..p.KnownLife??[],a.Target];
            s.Emit("showLife",seat,"翻开生命 "+p.Life[a.Target],p.Life[a.Target]);
            break;
        case Operation.FlipEdgeDown:
        case Operation.FlipLifeDownCost:{
            if(ins.RestSource==true && FindSource(q) is {} costSource){RestUnit(seat,costSource);costSource.Used=false;}
            int[] remaining=p.FaceUp!.Where(n=>n!=a.Target).ToArray();
            p.FaceUp=remaining.Length==0?null:remaining;
            if(p.KnownLife?.Contains(a.Target)!=true)p.KnownLife=[..p.KnownLife??[],a.Target];
            s.Emit("lifeDown",seat,p.Life[a.Target]+" 翻回背面",p.Life[a.Target]);
            break;
        }
        case Operation.AttackActive when ins.Aim==Aim.None:
            if(FindSource(q) is {} activeAttacker)activeAttacker.AttackActive=true;
            break;
        case Operation.BattleDiscardShield:
            foreach(var unit in p.Board)unit.DiscardShield=q.Id;
            break;
        case Operation.InvokeTrashEvent:
            if(a.Target>=0){
                var evt=pool[p.Trash[a.Target]];
                s.Queue.Insert(0,new(seat,-1,evt.Id,At(evt,Timing.Main)!));
                s.Emit("activate",seat,"发动废弃区事件的主要效果",evt.Id,q.Uid);
            }
            break;
        case Operation.MillEither:Mill(a.Target,ins.Count);break;
        case Operation.MatchRivalLeader:{
            var board=p.Board;
            if(board.Count==5 && board.All(x=>OnBoard(x,seat,ins.Where)) &&
                board.All(x=>board.All(y=>x==y || !pool[x.Id].SameName(pool[y.Id])))){
                int value=Power(s.Sides[1-seat].Leader,1-seat);
                foreach(var member in board)member.TurnBase=value;
                s.Emit("base",seat,"己方人物本回合基础力量均变为 "+value,q.Id,q.Uid,amount:value);
            }
            break;
        }
        case Operation.ShieldGroupBattle:
            foreach(var unit in p.Board.Where(u=>OnBoard(u,seat,ins.Where)))unit.GroupBattleShield=s.Turn+(s.Owner==seat?1:0);
            s.Emit("protect",seat,Effects.Describe(ins),q.Id,q.Uid);break;
        case Operation.CycleForBoard:if(a.Amount>0)Draw(seat,a.Amount);break;
        case Operation.StageWithHand:{
            string hand=ConcealFromHand(p,a.Hand);p.Stage=null;
            p.Draw.InsertRange(0,a.Target==0?[hand,q.Id]:[q.Id,hand]);p.KnownBottom+=2;
            s.Emit("stageBottom",seat,"舞台与 1 张手牌放到牌底",q.Id,q.Uid);
            break;
        }
        case Operation.TrimLife:
            while(p.Life.Count>ins.Count)TrashLife(seat,p.Life.Count-1);
            break;
        case Operation.BottomRevealed:
            if(p.Draw.Count>0 && p.PublicTop){
                string top=Pop(p.Draw);p.Draw.Insert(0,top);
                p.PublicTop=false;p.KnownTop=Math.Max(0,p.KnownTop-1);p.KnownBottom=Math.Min(p.Draw.Count,p.KnownBottom+1);
                s.Emit("toBottom",seat,top+" 从牌顶放到牌底",top);
            }
            break;
        case Operation.RevealTop:ShowTop(seat,q.Uid);break;
        case Operation.GrantBlocker when ins.Aim==Aim.Self:
              if(FindSource(q) is {} turnBlocker){
                  if(ins.ThroughOpponent==true)turnBlocker.BlockerThrough=Math.Max(turnBlocker.BlockerThrough,s.Turn+(s.Owner==seat?1:0));
                  else turnBlocker.Blocker=true;
              }
            break;
        case Operation.HandBottom:
            if(ins.Count==2 && a.Targets is [int first,int second]){
                RestUnit(seat,FindSource(q)!);
                string one=ConcealFromHand(p,first);
                string two=ConcealFromHand(p,second>first?second-1:second);
                p.Draw.InsertRange(0,[two,one]);p.KnownBottom+=2;
                s.Emit("handToDeck",seat,"将 2 张手牌放到牌库底",amount:2);
                break;
            }
            if(a.Hand>=0){
                p.Draw.Insert(0,ConcealFromHand(p,a.Hand));
                p.KnownBottom++;
                s.Emit("handToDeck",seat,"将 1 张手牌放到牌库底");
            }
            break;
        case Operation.RandomDiscard:{
            var foe=s.Sides[1-seat];
            for(int n=0;n<ins.Count && foe.Hand.Count>0;n++){
                string id=DiscardForEffect(1-seat,s.RandomIndex(foe.Hand.Count));

                s.Emit("discard",1-seat,"随机弃置 "+id,id);
            }
            break;
        }
        case Operation.ChooseRemoval:ResolveChoiceRemoval(q,a);break;
        case Operation.EndStage:if(p.Stage?.Uid==q.Uid)MoveStage(seat,false);break;
        case Operation.ExtraTurn:
            s.ExtraTurns++;
            s.Emit("extraTurn",seat,"当前回合结束后己方追加一个回合",q.Id,q.Uid);
            break;
        case Operation.CombatDouble:
            if(s.Fight!=null && FindSource(q) is {} striker)striker.CombatDouble=true;
            break;
        case Operation.LifeOrPenalty:s.OtherDecision=new(1-seat,ins.Op);break;
        case Operation.RivalDiscardTo:
            int handExcess=s.Sides[1-seat].Hand.Count-ins.Count;
            if(handExcess>0)s.OtherDecision=new(1-seat,Operation.OpponentDiscard,handExcess);
            break;
        case Operation.ReturnToShuffle:ResolveShufflePayment(seat,a.Targets!);break;
        case Operation.TrashToBottomCost:{
            if(ins.RestSource==true){
                var paying=FindSource(q)!;
                RestUnit(seat,paying);
                if(q.Ability.Plan?.Once!=true)paying.Used=false;
            }
            if(a.Targets!=null){PayTrashCost(seat,a.Targets);break;}
            var id=Pop(p.Trash,a.Amount-1);
            p.Draw.Insert(0,id);p.KnownBottom++;
            s.Emit("toBottom",seat,id+" 从废弃区放到牌库底",id);
            break;
        }
        case Operation.BattleBanish:
            if(s.Fight!=null)s.Fight=s.Fight with {Banish=true};
            break;
        case Operation.EndTrashSelf:
            (s.AtEnd??=[]).Add(q with {Ability=new(Timing.End,Operation.Sequence,1,Plan:new([new(Operation.LeaveAfterMill)]))});
            break;
        case Operation.LeaveAfterMill:
            if(p.Board.Any(u=>u.Uid==q.Uid))Remove(seat,q.Uid,false,trashed:true);
            break;
        case Operation.LeaderPowerCost:
            if(ins.RestSource==true && FindSource(q) is {} donor)RestUnit(seat,donor);
            p.Leader.TurnPower-=ins.Value!.Value;
            s.Emit("power",seat,$"领袖本回合 -{ins.Value}",q.Id,q.Uid,p.Leader.Uid,-ins.Value.Value);
            break;
        case Operation.EndBounceSelf:
            (s.AtEnd??=[]).Add(q with {Ability=new(Timing.End,Operation.Sequence,1,Plan:new([new(Operation.ReturnSelf)]))});
            break;
        case Operation.RevealBoostBottom:RevealPowerBottom(seat,q,ins);break;
        case Operation.DrawOrHeal:if(a.Target==1)Heal(seat);else Draw(seat,1);break;
        case Operation.BottomBattleRival:
            if(q.Rival is int rival && s.Sides[1-seat].Board.Any(u=>u.Uid==rival && OnBoard(u,1-seat,ins.Where)))
                RemoveBatch(1-seat,[rival],bottom:true,source:q);
            break;
        case Operation.BottomHandRedraw:{
            string[] ordered=a.Targets!.Select(h=>p.Hand[h]).ToArray();
            foreach(int h in a.Targets!.OrderDescending())ConcealFromHand(p,h);
            p.Draw.InsertRange(0,ordered.Reverse());p.KnownBottom+=ordered.Length;
            s.Emit("handBottom",seat,"全部手牌放回牌底",amount:ordered.Length);
            Draw(seat,ordered.Length);break;
        }
        case Operation.RestNextMain:
            if(s.Sides[1-seat].Total<=7)s.Sides[1-seat].RestAtMain++;
            break;
        case Operation.OpponentBottomCharacter:
            s.OtherDecision=new(1-seat,ins.Op);break;
        case Operation.RedrawHand:RedrawHand(seat);break;
        case Operation.OpponentHandBottom:case Operation.OpponentReturnCharacter:
            s.OtherDecision=new(1-seat,ins.Op,Where:ins.Where);break;
        case Operation.ResetOpponentHand:RedrawHand(1-seat,ins.Count);break;
        case Operation.MirrorLeader:MirrorLeader(q,ins.ThisTurn==true);break;
        case Operation.EndTrashAlly:ResolveTimedTrash(q,ins,a);break;
        case Operation.LockLeaderTarget:p.LeaderTargetLocked=true;break;
        case Operation.RestCardsOrDon:MixedRest(seat,a,q.Id);break;
        case Operation.BattleGuard:BattleGuard(q,ins);break;
        case Operation.SilenceSelf:if(FindSource(q) is {} muted)muted.Silenced=true;break;
        case Operation.DiscardBottomCost:
            string discardedIce=DiscardForEffect(seat,a.Hand);
            s.Emit("discard",seat,"弃置 "+discardedIce,discardedIce,q.Uid);
            Remove(p.Board.Any(u=>u.Uid==a.Target)?seat:1-seat,a.Target,false,bottom:true);
            break;
        case Operation.NextPlayDiscount:p.NextPlayDiscount=new(ins.Count,ins.Where!);break;
        case Operation.NoOwnLifeToHand:p.NoOwnLifeToHand=true;break;
        case Operation.SuppressEnemyOnPlay:
            s.Sides[1-seat].OnPlayLocked=true;
            s.Emit("onPlayLocked",seat,"直到下个对方回合结束，对方的登场时效果无效",q.Id,q.Uid);
            break;
        case Operation.OpponentRecycle:case Operation.BlindDiscard:case Operation.OppDiscardOrLife:case Operation.OpponentChoice:case Operation.OpponentDiscard:
            s.OtherDecision=new(1-seat,ins.Op,ins.Count==1?null:ins.Count,Where:ins.Where,CanDecline:ins.OptionalTarget??ins.OtherRandomChoice);break;
        case Operation.TradeKO:RemoveBatch(1-seat,[a.Target],trade:q.Uid);break;
        case Operation.PlayTrigger:case Operation.TriggerToHand:{
            int slot=p.Trash.LastIndexOf(q.Id);
            if(slot<0)throw new InvalidOperationException("找不到正在结算的触发牌");
            var card=Pop(p.Trash,slot);
            if(ins.Op==Operation.TriggerToHand){
                p.Hand.Add(card);(p.ShownHand??=[]).Add(card);
                s.Emit("lifeHand",seat,card+" 触发后加入手牌",card);
            }else{
                if(a.Target>=0)Remove(seat,a.Target,false);
                var entered=new Piece(s.Next++,card,s.Turn){Pool=p.Don};p.Board.Add(entered);
                s.Emit("enter",seat,card+" 从生命区触发登场",card,entered.Uid);Enqueue(seat,entered,Timing.Played);
            }
            break;
        }
        case Operation.ChooseKeyword:
            if(FindSource(q) is {} chosenUnit)chosenUnit.TimedKeywords|=(Keyword)a.Target;
            break;
        case Operation.Heal:if(ins.Mandatory==true || a.Target==1)Heal(seat);break;
        case Operation.HandToLife:
            if(a.Hand>=0){
                if(ins.PublicReveal==true){
                    var id=LeaveHand(p,a.Hand);p.Life.Add(id);
                    p.KnownLife=[..p.KnownLife??[],p.Life.Count-1];
                    s.Emit("lifeAdded",seat,"展示 "+id+" 后背面放入生命区顶部",id);
                }else{
                    p.Life.Add(ConcealFromHand(p,a.Hand));p.KnownToSelf=[..p.KnownToSelf??[],p.Life.Count-1];
                    s.Emit("lifeAdded",seat,"从手牌将 1 张加入生命区");
                }
            }
            break;
        case Operation.GrantBanish when ins.Aim==Aim.Self:
            if(FindSource(q) is {} banishing)banishing.Banish=true;break;
        case Operation.GrantDoubleAttack when ins.Aim==Aim.Self:
            if(FindSource(q) is {} doubled)doubled.DoubleAttack=true;break;
        case Operation.CharacterToLife:
            if(a.Target<0)break;
            if(ins.EnemyLifeEdges==true || ins.BothLifeEdges==true && !p.Board.Any(u=>u.Uid==a.Target))RemoveBatch(1-seat,[a.Target],lifeBottom:a.Kind=="addBottom",
                source:q,costTarget:ins.LifeMoveCost==true?a.Target:null,faceDownLife:ins.FaceDownLife);
            else PutLife(seat,a.Target,a.Kind=="addBottom",faceDown:ins.FaceDownLife==true);
            break;
        case Operation.FromEither:case Operation.FromTrash:case Operation.Recover:case Operation.PlayTopLife:
            ResolveZone(a,ins.RestedEntry==true,ins.BottomAtEnd==true,q.Ability.When==Timing.Trigger?null:q.Id,ins.GrantRushOnEntry==true);break;
        case Operation.RestSelf:
            var sourceUnit=FindSource(q)!;
            if(CanRest(sourceUnit))RestUnit(seat,sourceUnit);
            if(q.Ability.Plan?.Once!=true)sourceUnit.Used=false;
            break;
        case Operation.Ready when ins.Aim==Aim.Self:
            if(FindSource(q) is {} self){
                self.Rested=false;
                if(ins.SkipRefresh==true)self.Frozen=true;
            }
            break;
        case Operation.GrantRush when ins.Aim==Aim.Self:
            if(FindSource(q) is {} runner)runner.Rush=true;break;
        case Operation.ThroughBuff when ins.Aim==Aim.Self:
            if(FindSource(q) is {} buffed)ExtendPower(buffed,ins);break;
        case Operation.CombatBoost when ins.Aim==Aim.Self:
            if(s.Fight!=null && FindSource(q) is {} unitInBattle)unitInBattle.CombatPower+=ins.Value!.Value;break;
        case Operation.ProtectBoardFromEffects:
            foreach(var ally in p.Board.Where(u=>OnBoard(u,seat,ins.Where))){
                int end=s.Turn+(s.Owner==seat?1:0);
                if(ins.RivalEffectsOnly==true)ally.RivalEffectsShieldEnd=Math.Max(ally.RivalEffectsShieldEnd,end);
                else if(ins.ThroughOpponent==true)ally.AllEffectsShieldEnd=Math.Max(ally.AllEffectsShieldEnd,end);
                else ally.EffectShieldThrough=Math.Max(ally.EffectShieldThrough,end);
            }
            s.Emit("protect",seat,Effects.Describe(ins),q.Id,q.Uid);
            break;
        case Operation.ProtectBoardKO:foreach(var shielded in p.Board)shielded.KOShield=true;break;
        case Operation.SearchDeck:case Operation.DeployFromDeck:
            s.Look=new(q,ins,p.Draw.Count);
            s.Emit("inspectDeck",seat,"查看牌库，结算后洗牌",q.Id,q.Uid);break;
        case Operation.DeployFromLook:case Operation.ReorderTop:BeginLook(q,ins);break;
        case Operation.TurnBoost when ins.Aim==Aim.Self:
            if(FindSource(q) is {} stronger)stronger.TurnPower+=ins.Value!.Value;break;
        case Operation.SelfDoubleAttack:
            if(FindSource(q) is {} doubleAttacker)doubleAttacker.DoubleAttack=true;break;
        case Operation.BottomAfterBattle:
            if(FindSource(q) is {} delayed)delayed.BottomAfterBattle=true;
            break;
        case Operation.CopyAttackerPower:
            if(s.Fight is {} fight && FindSource(q) is {} copy){
                int power=Power(Unit(fight.From),s.Owner);
                copy.TurnBase=power;
                s.Emit("base",seat,copy.Id+" 本回合基础力量变为 "+power,copy.Id,copy.Uid,amount:power);
            }
            break;
        case Operation.BattleBlocker:
            if(s.Fight!=null && FindSource(q) is {} battleGuard)battleGuard.BattleBlocker=true;
            break;
        case Operation.OpponentReturnDon:
            int returned=Math.Min(ins.Count,s.Sides[1-seat].Total);
            if(returned>0)s.OtherDecision=new(1-seat,ins.Op,returned);
            break;
        case Operation.RestrictBlock:if(s.Fight!=null)s.Fight=s.Fight with {CannotBlock=ins.Where};break;
        case Operation.OppLifeBottom:{
            var opponent=s.Sides[1-seat];
            if(a.Target<0 && opponent.Life.Count>0){
                int top=opponent.Life.Count-1;
                bool known=PublicLife(opponent,top);
                bool knownOwner=known || opponent.KnownToSelf?.Contains(top)==true;
                var id=PopLife(opponent,top);
                opponent.Draw.Insert(0,id);
                opponent.KnownBottom=knownOwner?opponent.KnownBottom+1:0;
                s.Emit("lifeToBottom",1-seat,known?id+" 从生命区放到牌底":"最上方生命放到牌底",known?id:null);
            }
            break;
        }
        case Operation.OppTrashLife:{
            var opponent=s.Sides[1-seat];
            if(a.Target<0 && opponent.Life.Count>0){
                var life=PopLife(opponent,opponent.Life.Count-1);opponent.Trash.Add(life);
                s.Emit("trashLife",1-seat,life+" 从生命区弃置",life);
            }
            break;
        }
        case Operation.Rest when ins.OrRestDon==true && a.Kind=="restDon":
        case Operation.RestDon:
            if(a.Amount>0)s.Sides[1-seat].Don!.Move(s,1-seat,"active","rested",[a.Amount]);
            break;
        case Operation.HideAllLife:
            if(p.FaceUp is {Length:>0} shown){
                p.KnownLife=(p.KnownLife??[]).Union(shown).ToArray();
                p.FaceUp=null;
                s.Emit("lifeDown",seat,"全部生命牌翻回背面",amount:shown.Length);
            }
            break;
        case Operation.RepayExcessDon:
            if(a.Amount>0)ReturnDonCards(seat,seat,a.DonIds!);
            break;
        case Operation.AddDon:
            if(ins.ReturnExcessAtEnd==true){
                var repayment=new Ability(Timing.End,Operation.Sequence,1,Plan:new([new(Operation.RepayExcessDon)]));
                (s.AtEnd??=[]).Add(new(seat,q.Uid,q.Id,repayment));
            }
            var stack=p.Don!;
            stack.Move(s,seat,"deck",ins.RestedEntry==true?"rested":"active",stack.Ids("deck").Take(a.Amount).ToArray());break;
        case Operation.ReturnDonCost:case Operation.DetachDonCost:
            ReturnDonCards(seat,q.Owner,a.DonIds!,ins.Op==Operation.DetachDonCost);
            if(ins.Where!=null)RemoveForPayment(seat,a.Target,Operation.BottomCost);
            if(ins.ReturnThenTrashSelf==true)Remove(seat,q.Uid,false,trashed:true);
            if(ins.RestSource==true)RestUnit(seat,FindSource(q)!);
            break;
        case Operation.RushVsCharacter:FindSource(q)!.CharacterRush=true;break;
        case Operation.AttackTax:foreach(var unit in s.Sides[1-seat].Board)unit.AttackTax+=ins.Count;break;
        case Operation.Mill:Mill(seat,ins.Count);break;
        case Operation.TakeLifeCost:
            if(ins.RestSource==true){
                var source=FindSource(q)!;RestUnit(seat,source);
                if(q.Ability.Plan?.Once!=true)source.Used=false;
            }
            TakeLife(seat,a.Target==0);
            if(ins.TrashSource==true)Remove(seat,q.Uid,false,true);break;
        case Operation.LifeTopCost:PutLife(seat,a.Target);break;
        case Operation.OppTakeLife:if(a.Target<0)TakeLife(1-seat,false);break;
        case Operation.SendBottom when ins.Aim==Aim.Self:
            if(FindSource(q)!=null)Remove(seat,q.Uid,false,bottom:true);
            break;
        case Operation.FlipLifeCost:
            for(int depth=0;depth<ins.Count;depth++)ExposeLife(seat,true,depth);
            break;
        case Operation.LifePower:
            ExposeLife(seat,false);
            if(FindSource(q) is {} viewer)viewer.TurnPower+=pool[p.Life[^1]].Cost*ins.Value!.Value;
            break;
        case Operation.EndHeal:case Operation.EndReadyDon:{
            var ability=new Ability(Timing.End,Operation.Sequence,1,Plan:new([new(ins.Op==Operation.EndHeal?Operation.Heal:Operation.ReadyDon,ins.Count,Mandatory:ins.Op==Operation.EndHeal?true:null)]));
            (s.AtEnd??=[]).Add(new(seat,q.Uid,q.Id,ability));
            break;
        }
        case Operation.LockHandDeploy:p.HandDeployLocked=true;break;
        case Operation.LockPaidPlay:p.PaidPlayLocked=true;s.Emit("lockPaidPlay",seat,Effects.Describe(ins),q.Id,q.Uid);break;
        case Operation.TakeAllLifeCost:while(p.Life.Count>0)TakeLife(seat,false);break;
        case Operation.ReadyPermanent:
            if(a.Target>=0){
                Unit(a.Target).Rested=false;
                s.Emit("ready",seat,"重置 "+Name(a.Target),q.Id,q.Uid,a.Target);
            }
            break;
        case Operation.RivalDonCost:case Operation.GiveRivalDonFromField:case Operation.GiveEitherDon:
            GiveSharedDon(a);break;
        case Operation.WeakenByGiven:
            foreach(var u in s.Sides[1-seat].Board.Where(u=>u.GivenThisTurn>0)){
                int amount=-1000*u.GivenThisTurn;u.TurnPower+=amount;
                s.Emit("power",seat,Name(u.Uid)+$" 本回合力量 {amount}",q.Id,q.Uid,u.Uid,amount);
            }
            break;
        case Operation.EndFreeze:
            (s.AtEnd??=[]).Add(q with {Ability=new(Timing.End,Operation.Sequence,1,Plan:new([new(Operation.Freeze,Aim:Aim.EnemyUnit,Where:ins.Where)]))});
            break;
        case Operation.FreezeAny:
            foreach(int id in a.Targets!){
                if(id>=0)Unit(id).Frozen=true;else s.Sides[1-seat].Don!.Freeze(-1-id);
                s.Emit("freeze",seat,(id>=0?Name(id):"咚 #"+(-id-1))+" 下次刷新不重置",q.Id,q.Uid,id);
            }
            break;
        case Operation.SwapLeaderCombat:
            if(a.Target>=0){
                var ally=Unit(a.Target);
                (ally.CombatBase,p.Leader.CombatBase)=(BasePower(p.Leader),BasePower(ally));
                s.Emit("swapBase",seat,Effects.Describe(ins),q.Id,q.Uid,a.Target);
            }
            break;
        case Operation.FreezeUnitOrStage:
            if(a.Target>=0){
                var frozen=s.Sides[1-seat].Field().Single(u=>u.Uid==a.Target);
                frozen.Frozen=true;s.Emit("freeze",seat,frozen.Id+" 下次刷新不重置",q.Id,q.Uid,a.Target);
            }
            break;
        case Operation.ReadyAfterDuel:
            if(FindSource(q) is {BattledCharacter:true} duelist){
                duelist.Rested=false;duelist.BlockAttackThroughCost=ins.Count;
                s.Emit("ready",seat,Effects.Describe(ins),q.Id,q.Uid);
            }
            break;
        case Operation.LimitHighCostPlays:
            p.BlockPlayFromCost=Math.Min(p.BlockPlayFromCost??int.MaxValue,ins.Count);
            s.Emit("playLimit",seat,Effects.Describe(ins),q.Id,q.Uid);break;
        case Operation.AttachActiveCost:
            if(p.Don is {} supply)supply.Move(s,seat,"active","attached",a.DonIds!,target:a.Target);
            else {p.Active-=a.Amount;Unit(a.Target).Attached+=a.Amount;}
            if(ins.AlsoUnblockable==true)Unit(a.Target).Unblockable=true;
            if(ins.TrashSource==true)Remove(seat,q.Uid,false,true);
            GivenDon(seat,a.Amount);break;
        case Operation.LockCharacterReadyDon:
            p.CharacterReadyDonLocked=true;
            s.Emit("lockReadyDon",seat,"本回合己方人物效果不能重置咚",q.Id,q.Uid);break;
        case Operation.ReturnPairCost:
            Remove(seat,q.Uid,false,bottom:true);
            PayTrashCost(seat,[a.Target]);
            if(a.Targets![0]==1)(p.Draw[0],p.Draw[1])=(p.Draw[1],p.Draw[0]);
            break;
        case Operation.FreezeOne:
            if(a.Kind=="freezeDon")s.Sides[1-seat].Don!.Freeze(a.Amount);
            break;
        case Operation.Deploy:case Operation.DeployPermanent:
            if(a.Hand>=0){
                if(a.Target>=0)Remove(seat,a.Target,false);
                var unit=new Piece(s.Next++,LeaveHand(p,a.Hand),s.Turn){Pool=p.Don,Rested=ins.RestedEntry==true};
                if(pool[unit.Id].Kind==CardKind.Stage){
                    if(p.Stage!=null)MoveStage(seat,false);
                    p.Stage=unit;
                }else p.Board.Add(unit);
                s.Emit("enter",seat,unit.Id+" 从手牌登场",unit.Id,unit.Uid);
                Enqueue(seat,unit,Timing.Played,playedBy:q.Ability.When==Timing.Trigger?null:q.Id);
                FromHandEntry(seat,pool[unit.Id]);
            }
            break;
        case Operation.BottomCost:
            if(ins.RestSource==true && FindSource(q) is {} bottomPayer){RestUnit(seat,bottomPayer);bottomPayer.Used=false;}
            if(ins.BothStages==true && s.Sides[1-seat].Stage is {} stageFee && stageFee.Uid==a.Target){
                var owner=s.Sides[1-seat];
                owner.Stage=null;owner.Draw.Insert(0,stageFee.Id);owner.KnownBottom++;
                s.Emit("stageBottom",1-seat,stageFee.Id+" 作为费用放回牌库底",stageFee.Id,stageFee.Uid);
            }else if(p.Stage is {} stageCost && stageCost.Uid==a.Target){
                p.Stage=null;p.Draw.Insert(0,stageCost.Id);p.KnownBottom++;
                s.Emit("stageBottom",seat,stageCost.Id+" 作为费用放回牌库底",stageCost.Id,stageCost.Uid);
            }else RemoveForPayment(seat,a.Target,ins.Op);
            break;
        case Operation.FreezeDon:
            if(a.Kind=="freezeDon")s.Sides[1-seat].Don!.Freeze(a.Amount);
            break;
        case Operation.RecoverSelf:
            p.Trash.RemoveAt(p.Trash.LastIndexOf(q.Id));p.Hand.Add(q.Id);(p.ShownHand??=[]).Add(q.Id);
            s.Emit("recover",seat,q.Id+" 从废弃区加入手牌",q.Id,q.Uid);break;
        case Operation.BreakStageCost:MoveStage(seat,true);break;
        case Operation.GiveRivalDon:
            if(a.Target>=0){
                var rivalSupply=s.Sides[1-seat].Don!;
                var token=rivalSupply.Cards.Single(c=>c.Uid==a.Amount);
                rivalSupply.Move(s,1-seat,token.Zone,"attached",[token.Uid],target:a.Target);
                GivenDon(1-seat,1);
            }
            break;
        case Operation.ReadySelfOrDon:
            if(a.Amount>0)Resolve(seat,new(q.Ability.When,Operation.ReadyDon,a.Amount),-1,a.DonIds);
            if(a.Kind=="readySelf" && FindSource(q) is {} selfReady){
                selfReady.Rested=false;s.Emit("ready",seat,Name(selfReady.Uid)+" 重置",q.Id,q.Uid,selfReady.Uid);
            }
            break;
        case Operation.TransferDon:
            if(a.Target<0)break;
            var supplyForTransfer=p.Don!;
            foreach(var group in a.DonIds!.Select(id=>supplyForTransfer.Cards.Single(c=>c.Uid==id)).GroupBy(c=>c.Target))
                supplyForTransfer.Move(s,seat,"attached","attached",group.Select(c=>c.Uid).ToArray(),group.Key,a.Target);
            GivenDon(seat,a.Amount);
            break;
        case Operation.DiscardHand:
            while(p.Hand.Count>0){
                string discardedId=DiscardForEffect(seat,p.Hand.Count-1,q.Id);
                s.Emit("discard",seat,"弃置 "+discardedId,discardedId,q.Uid);
            }
            break;
        case Operation.LockBlockers:
            s.Sides[1-seat].BlockersLocked=true;
            s.Emit("blockLock",seat,"对方本回合不能发动阻挡",q.Id,q.Uid);break;
        case Operation.ReturnCost:
            if(ins.RestSource==true && FindSource(q) is {} returning){RestUnit(seat,returning);returning.Used=false;}
            RemoveForPayment(seat,a.Target,ins.Op);break;
        case Operation.SetFieldBase:
            foreach(var u in p.Board.Where(u=>OnBoard(u,seat,ins.Where)).ToArray()){
                u.TurnBase=ins.Value;
                s.Emit("setBase",seat,$"{Name(u.Uid)} 基础力量 {ins.Value}",q.Id,q.Uid,u.Uid,ins.Value!.Value);
            }
            break;
        case Operation.LeaderTurnBoost:p.Leader.TurnPower+=Reduction(ins,seat);break;
        case Operation.LeaderCombatBoost:if(s.Fight!=null)p.Leader.CombatPower+=ins.Value!.Value;break;
        case Operation.Search:case Operation.SearchHidden:case Operation.SearchTrash:BeginLook(q,ins);break;
        case Operation.Reveal:
            if(ins.RestSource==true && FindSource(q) is {} restReveal){RestUnit(seat,restReveal);restReveal.Used=false;}
            if(ins.AttachLeaderAsCost==true){
                p.Don!.Move(s,seat,"active","attached",a.DonIds!,target:p.Leader.Uid);
                GivenDon(seat,1);
            }
            var ids=a.Targets!.Select(i=>p.Hand[i]).Order(StringComparer.Ordinal).ToArray();
            RevealHand(p,ids);
            foreach(string id in ids)s.Emit("show",seat,"展示 "+id,id,q.Uid);
            break;
        case Operation.KnockOutCost:
            RemoveForPayment(seat,a.Target,ins.Op);break;
        case Operation.TrashAllyCost:
            if(a.Hand>=0){
                string paid=DiscardForEffect(seat,a.Hand,q.Id);
                s.Emit("discard",seat,"弃置 "+paid,paid,q.Uid);
                break;
            }
            if(ins.RestSource==true && FindSource(q) is {} allyPayer)RestUnit(seat,allyPayer);
            Remove(seat,a.Target,false,trashed:true);
            break;
        case Operation.DiscardTo:case Operation.EndDiscardTo:
            if(ins.Op==Operation.EndDiscardTo && q.Ability.When!=Timing.End){
                var end=new Ability(Timing.End,Operation.Sequence,1,Plan:new([ins]));
                (s.AtEnd??=[]).Add(new(seat,q.Uid,q.Id,end));
            }else if(a.Targets!=null){
                foreach(int h in a.Targets.OrderDescending()){
                    var discarded=DiscardForEffect(seat,h,q.Id);
                    s.Emit("discard",seat,"弃置 "+discarded,discarded,q.Uid);
                }
            }
            break;
        case Operation.DiscardAny:case Operation.DiscardCost:case Operation.Discard:
            if(ins.RestSource==true){
                var payer=FindSource(q)!;RestUnit(seat,payer);
                if(q.Ability.Plan?.Once!=true)payer.Used=false;
            }
            if(a.Target>=0 && ins.StageAlternative!=null)MoveStage(seat,false);
            if(ins.Op==Operation.DiscardAny || ins.Count>1)foreach(int h in a.Targets!.OrderDescending()){
                var discarded=DiscardForEffect(seat,h,q.Id);
                s.Emit("discard",seat,"弃置 "+discarded,discarded,q.Uid);
            }
            if(a.Hand>=0){
                var id=DiscardForEffect(seat,a.Hand,q.Id);
                s.Emit("discard",seat,"弃置 "+id,id,q.Uid);
            }
            if(ins.MillForDiscarded==true && a.Targets is {Length:>0})Mill(seat,a.Targets.Length);
            if(ins.TrashSource==true)Remove(seat,q.Uid,false,trashed:true);
            break;
        case Operation.RestCost:
            if(ins.ReturnWithRest!=null){
                RestUnit(seat,p.Field().Single(x=>x.Uid==a.Target));
                RemoveForPayment(seat,a.Targets![1],Operation.ReturnCost);
                break;
            }
            if(a.Target>=0)foreach(int uid in a.Targets??[a.Target])RestUnit(seat,p.Field().Single(x=>x.Uid==uid));
            if(ins.SourceOnly==true && q.Ability.Plan?.Once!=true && FindSource(q) is {} restPayer)restPayer.Used=false;
            break;
        case Operation.TrashSelf:
            if(p.Stage?.Uid==q.Uid)MoveStage(seat,false);
            else if(ins.Where!=null){Remove(seat,a.Target,false,true);Remove(seat,q.Uid,false,true);}
            else Remove(seat,q.Uid,false,true);
            break;
        case Operation.Revive:{
            int slot=p.Trash.LastIndexOf(q.Id);
            if(slot<0 || p.Board.Count>=5 || p.HandDeployLocked)break;
            var unit=new Piece(s.Next++,Pop(p.Trash,slot),s.Turn){Pool=p.Don,Rested=ins.RestedEntry==true};
            p.Board.Add(unit);s.Emit("enter",seat,q.Id+" 从废弃区登场",q.Id,unit.Uid);
            Enqueue(seat,unit,Timing.Played,playedBy:q.Id,fromTrash:true);break;
        }
        case Operation.StageKO:if(a.Target>=0)MoveStage(1-seat,true);break;
        case Operation.AttachRested:
            if(a.Target<0)break;
            if(p.Don is {} don)don.Move(s,seat,"rested","attached",a.DonIds!,target:a.Target);
            else {p.Rested-=a.Amount;Unit(a.Target).Attached+=a.Amount;}
            GivenDon(seat,a.Amount);
            break;
        case Operation.LeaderBonus:
            if(s.Sides[1-seat].Board.Count(x=>x.Rested)>=(ins.MinRestedEnemies??0)){
                ExtendPower(p.Leader,ins);
                s.Emit("power",seat,$"领袖力量 +{ins.Value} {Effects.Duration(ins)}",target:p.Leader.Uid,amount:ins.Value!.Value);
            }
            break;
        case Operation.SetBase when ins.Aim!=Aim.OwnField:
            if(ins.ThisTurn==true)p.Leader.TurnBase=ins.Value;
            else if(ins.Aim==Aim.Leader){p.Leader.ThroughBase=ins.Value;p.Leader.TurnBase=null;}
            else{
                p.Leader.TurnBase=ins.Value;
                if(FindSource(q) is {} source)source.TurnBase=ins.Value;
            }
            break;
        }
    }
}
