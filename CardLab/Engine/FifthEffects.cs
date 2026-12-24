namespace CardLab;

internal sealed partial class Referee
{
    static void ExtendPower(Piece unit,Instruction step){
        unit.ThroughPower+=step.Value!.Value;
        if(step.UntilOwnStart==true)unit.PowerUntilStart+=step.Value.Value;
    }

    // At the boundary the finishing seat and the next seat can be identical.
    // A future end scheduled for the other player moves out one turn in that
    // case. A future end scheduled for this player moves in one turn instead.
    int AfterEnd(int deadline){
        if(deadline<=s.Turn)return 0;
        if(s.ExtraTurns==0)return deadline;
        return deadline==s.Turn+1?deadline+1:deadline-1;
    }
    void ExpireDurations(Side side,Piece unit){
        bool ownEnd=side==s.Sides[s.Owner];
        bool ownStart=s.ExtraTurns>0?ownEnd:!ownEnd;
        if(ownEnd){unit.UntilOwnEnd=0;unit.AttackTax=0;}
        else {unit.ThroughCost=0;unit.ThroughPower=unit.PowerUntilStart;}
        if(ownStart){unit.ThroughPower-=unit.PowerUntilStart;unit.PowerUntilStart=0;}
        if(unit.BaseUntilStart?ownStart:!ownEnd){unit.ThroughBase=null;unit.BaseUntilStart=false;}
        unit.NoAttackUntilEnd=AfterEnd(unit.NoAttackUntilEnd);
        unit.BlockerThrough=AfterEnd(unit.BlockerThrough);
        unit.SilenceThrough=AfterEnd(unit.SilenceThrough);
        unit.Silenced=unit.SilenceThrough>0;
        if(!ownEnd)unit.TimedKeywords=Keyword.None;
        unit.NoRestThrough=AfterEnd(unit.NoRestThrough);
        if(unit.NoAttackUntilRivalStart>0)unit.NoAttackUntilRivalStart=ownStart?s.Turn+1:0;
        if(unit.EffectShieldThrough>0)unit.EffectShieldThrough=ownStart?0:s.Turn+1;
        unit.AllEffectsShieldEnd=AfterEnd(unit.AllEffectsShieldEnd);
        unit.GroupBattleShield=AfterEnd(unit.GroupBattleShield);
        unit.RivalEffectsShieldEnd=AfterEnd(unit.RivalEffectsShieldEnd);
        if(ownStart || !unit.BattleShieldUntilStart){
            unit.BattleShieldThrough=0;unit.BattleShieldUntilStart=false;
        }else unit.BattleShieldThrough=s.Turn+1;
    }

    void NotifyCharacters(int seat,Timing timing,int? excludeUid=null){
        foreach(var unit in s.Sides[seat].Board){
            if(unit.Uid==excludeUid || At(pool[unit.Id],timing)==null || s.Queue.Any(q=>q.Uid==unit.Uid && q.Ability.When==timing))continue;
            Enqueue(seat,unit,timing);
        }
    }

    // Reaching zero is recorded at the transition, even when the Trigger
    // restores life. Resolve the Trigger before offering the queued reaction.
    void FlushZeroLife(int seat){
        if(!s.ZeroLifeAfterDamage)return;
        s.ZeroLifeAfterDamage=false;
        Enqueue(seat,s.Sides[seat].Leader,Timing.ZeroLife);
    }

    void OfferBatchReplacement(List<Choice> moves,Removal loss){
        int seat=loss.Seat;
        var p=s.Sides[seat];
        var leader=p.Leader;
        if(IsKO(loss) && !leader.Reacted && ActiveText(leader) is {SaveGroupByPower:{} group} text &&
            leader.Attached>=(text.MinAttached??0)){
            // The counter and all battle modifiers still count at the point of KO.
            int[] covered=loss.Targets.Where(id=>Effects.Matches(pool[Unit(id).Id],Unit(id),group,
                loss.Defense??Power(Unit(id),seat),BasePower(Unit(id)),FieldCost(Unit(id)))).ToArray();
            if(covered.Length>0)moves.Add(new($"saveGroup:{leader.Uid}","saveGroup",
                "以本回合力量 -1000 代替击倒 "+string.Join("、",covered.Select(Name)),leader.Uid,Targets:covered));
        }
        foreach(var unit in p.Board){
            if(!loss.Targets.Contains(unit.Uid) || unit.Reacted || unit.Silenced)continue;
            var mod=pool[unit.Id].Modifiers;
            var filter=loss.Battle!=true && loss.OwnEffect!=true?mod?.RestToPreventRivalRemoval:null;
            if(IsKO(loss))filter??=mod?.RestForSurvival;
            if(filter!=null)
                foreach(var payer in p.Board.Where(x=>CanRest(x) && OnBoard(x,seat,filter)))
                    moves.Add(new($"saveRestOnce:{unit.Uid}:{payer.Uid}","saveRestOnce",
                        "横置 "+Name(payer.Uid)+" 代替离场 "+Name(unit.Uid),unit.Uid,Target:payer.Uid));
            if(mod?.SaveByLifeUnless is {} exception && p.Life.Count>0 &&
                !s.Sides.Any(side=>side.Board.Any(c=>pool[c.Id].Named(exception))))
                moves.Add(new($"saveLife:{unit.Uid}:1","saveLife","弃置最上方生命代替 "+Name(unit.Uid)+" 离场",unit.Uid,Amount:1));
        }
    }

    void ResolveBatchOrder(Removal loss,int id){
        // Record public departures in stable order. Neither the choice of
        // order nor its intermediate selections belong in a public receipt.
        int[] chosen=[..loss.Ordered??[],id];
        if(chosen.Length<loss.Targets.Length-1){
            s.Loss=loss with {Ordered=chosen};
            return;
        }
        string[] result=chosen.Concat(loss.Targets.Except(chosen)).Select(uid=>Unit(uid).Id).Reverse().ToArray();
        AcceptLoss(loss);
        var deck=s.Sides[loss.Seat].Draw;
        for(int i=0;i<result.Length;i++)deck[i]=result[i];
    }

    void RemoveForPayment(int seat,int target,Operation op){
        // A replacement that saves the cost card cancels the paid effect.

        RemoveBatch(seat,[target],bounce:op==Operation.ReturnCost,bottom:op==Operation.BottomCost,
            ownEffect:true,costTarget:target);
    }

    void ResolveShufflePayment(int seat,int[] ordered){
        var p=s.Sides[seat];
        foreach(int position in ordered.OrderDescending()){
            string id=Pop(p.Trash,position);
            p.Draw.Add(id);
            s.Emit("returnToDeck",seat,id+" 从废弃区回到牌库",id);
        }
        s.Shuffle(p.Draw);
        p.KnownTop=p.KnownBottom=0;
        p.PublicTop=false;
        s.Emit("shuffle",seat,"洗牌");
    }

    void ResolveChoiceRemoval(Pending q,Choice a){
        if(a.Target<0)return;
        bool own=s.Sides[q.Owner].Board.Any(u=>u.Uid==a.Target);
        RemoveBatch(own?q.Owner:1-q.Owner,[a.Target],bounce:a.Kind=="returnCharacter",bottom:a.Kind=="bottomCharacter",ownEffect:own,
            lifeBottom:a.Kind switch{"addTop"=>false,"addBottom"=>true,_=>(bool?)null},source:q);
    }

    static readonly Filter UnrestrictedBlockers=new();
    bool BlockerForbidden(Piece defender,int seat,Filter? restriction){
        if(restriction==null)return false;
        // Qualified restrictions apply to characters. "Cannot activate
        // Blocker" without a qualifier also prevents a Leader from blocking.
        if(defender==s.Sides[seat].Leader && restriction.Kind==null && restriction!=UnrestrictedBlockers)return false;
        return OnBoard(defender,seat,restriction);
    }

    bool SkipStageRefresh(Piece u,int seat){
        if(!s.Sides[seat].Board.Contains(u))return false;
        foreach(var p in s.Sides)
            if(p.Stage is {} stage && ActiveText(stage)?.FreezeRefresh is {} filter &&
                OnBoard(u,seat,filter))return true;
        return false;
    }
}
