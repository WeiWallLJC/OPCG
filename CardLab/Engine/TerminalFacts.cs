namespace CardLab;

internal sealed partial class Referee
{
    // Only probe operations whose result depends on public counts, visible
    // pieces or the actor's own offer. Never roll through a reveal or simulate
    // a rival response. The copied referee still applies locks, timing,
    // replacements, pending end effects and alternate victory conditions.
    bool CanFinish(Choice a)
    {
        int remaining=Mine.Draw.Count;
        int rival=s.Sides[1-s.Actor].Draw.Count;
        bool DrawsLast(Ability? ability)=>ability is {Plan:null,Op:Operation.Draw} &&
            ability.Amount>=remaining || ability?.Plan?.Steps[0] is {Op:Operation.Draw or Operation.Mill} first &&
            first.Count>=remaining;
        bool turnEnds=s.Sides[s.ExtraTurns>0?s.Owner:1-s.Owner].Draw.Count==1 ||
            s.Sides[0].DeckOutPending || s.Sides[1].DeckOutPending;
        switch(a.Kind){
        case "resolve":
            return Mine.Life.Count==0 && s.Fight?.To==Mine.Leader.Uid;
        case "end":return turnEnds;
        case "activate":return DrawsLast(At(pool[Unit(a.Source).Id],Timing.Main));
        case "play":case "replace":
            var card=pool[Mine.Hand[a.Hand]];
            return DrawsLast(At(card,card.Kind==CardKind.Event?Timing.Main:Timing.Played));
        case "trigger":return DrawsLast(At(pool[s.RevealedToOwner!],Timing.Trigger));
        case "counterEvent":return DrawsLast(At(pool[Mine.Hand[a.Hand]],Timing.Counter));
        }
        if(s.Phase!="effect")return false;
        bool boundary=s.Resume=="finishTurn" && turnEnds ||
            s.Resume=="refresh" && s.Sides[s.Owner].Draw.Count==1;
        if(s.Look is {} look)return look.Count>=remaining || boundary;
        if(s.Loss!=null)return remaining==1 || rival==1 || boundary;
        if(s.OtherDecision!=null)return a.Kind=="otherHeal" && rival==1 || boundary;
        if(s.LifeLook!=null || s.LifeSort!=null || s.RestWindows!=null)return boundary;
        var pending=s.Flow?.Effect??s.Queue.FirstOrDefault(q=>q.Uid==a.Source);
        if(pending?.Ability.Plan is not {} plan)
            return boundary || a.Kind=="effect" && DrawsLast(pending?.Ability);
        var step=plan.Steps[s.Flow?.Index??0];
        // These instructions can choose whether to continue based on unknown
        // cards. Even a later automatic turn draw would leak that result.
        if(step.Op is Operation.DeclareRivalCost or Operation.RevealTop or Operation.RevealEnemyHand ||
           step is {Op:Operation.Mill,Where:not null} && boundary && step.Count<remaining)return false;
        if(boundary || step.MillForDiscarded==true && a.Targets?.Length>=remaining)return true;
        return step.Op switch{
            Operation.DirectDamage=>s.Sides[step.SelfDamage==true?s.Actor:1-s.Actor].Life.Count==0,
            Operation.Draw or Operation.DrawTo or Operation.CycleForBoard=>a.Amount>=remaining,
            Operation.Heal or Operation.DrawOrHeal=>remaining==1,
            Operation.Mill=>step.Count>=remaining,
            Operation.MillEither=>step.Count>=Math.Min(remaining,rival),
            Operation.RevealRivalAndDraw=>rival==1,
            Operation.ResetOpponentHand=>step.Count>=rival,
            Operation.RedrawHand or Operation.BottomHandRedraw=>remaining==0,
            _=>false
        };
    }

    bool DefenseDecision()=>s.Fight?.To==Mine.Leader.Uid && Mine.Life.Count==0 &&
        s.Actor!=s.Owner && (s.Phase is "block" or "counter" ||
            s.Phase=="effect" && s.Resume=="counter" && s.DamageAttacker==null &&
            s.OtherDecision==null && s.Look==null && s.Loss==null && s.RestWindows==null &&
            s.LifeSort==null && s.LifeLook==null);

    bool PublicDefenseMove(Choice a)
    {
        if(s.Phase=="block")return a.Kind=="pass";
        if(s.Phase=="counter"){
            if(a.Kind=="counter")return true;
            if(a.Kind!="counterEvent")return false;
            var ability=At(pool[Mine.Hand[a.Hand]],Timing.Counter);
            // Scheduling a plan does not yet execute its steps.
            return ability?.Plan!=null || ability?.Op==Operation.CombatBoost;
        }
        var pending=s.Flow?.Effect??s.Queue.FirstOrDefault(q=>q.Uid==a.Source);
        if(pending?.Ability.When!=Timing.Counter)return false;
        if(a.Kind is "unmet" or "decline")return true;
        return SelectOp(a.Source) is Operation.CombatBoost or Operation.ReducePower or
            Operation.CombatPerCard or Operation.CombatPerDon or Operation.DiscardCost or
            Operation.Discard or Operation.PayDon;
    }

    // All costs have already been paid. Only compare battle-only boosts
    // followed by settlement or a draw independent of the selected target.
    // Report current power only. Never execute a subsequent draw here.
    bool? GuardAfterBoost(Choice move)
    {
        if(move.Kind!="select" || move.Cost!=0 || move.Hand>=0 ||
           s.Phase!="effect" || !DefenseDecision() || CanReplaceDamage(s.Actor) || DrillGap()<0)
            return null;
        var pending=s.Flow?.Effect??s.Queue.FirstOrDefault(q=>q.Uid==move.Source);
        int i=s.Flow?.Index??0;
        if(pending?.Ability.When!=Timing.Counter || pending.Ability.Plan is not {} plan ||
           plan.Steps[i] is not {Op:Operation.CombatBoost,Aim:Aim.OwnField,AlsoTurnPower:null,ProtectCharacter:null} ||
           plan.Steps.Skip(i+1).Any(x=>x.Op!=Operation.Draw || x.ExcludePrior==true))
            return null;
        var branch=s.Copy();
        var runner=new Referee(pool,branch);
        runner.Apply(move);
        if(branch.Actor!=s.Actor || branch.Fight?.To!=s.Fight!.To ||
           branch.Phase!="counter" && !(branch.Flow is {} next && next.Effect==pending && next.Index==i+1))
            return null;
        return runner.DrillGap()<0;
    }

    // A proof of defeat requires ALL continuations to fail. Returning false
    // also covers unknowns (new cards, another player's turn to decide, or
    // exhausting the work allowance). No branch score or hidden draw is used.
    bool ForcesDamageLoss(Choice a,ref int remaining)
    {
        if(remaining--<=0 || !PublicDefenseMove(a))return false;
        var branch=s.Copy();
        var runner=new Referee(pool,branch);
        runner.Apply(a);
        if(branch.Actor!=s.Actor || !runner.DefenseDecision())return false;
        if(branch.Phase=="counter" && (runner.DrillGap()<0 || runner.CanReplaceDamage(s.Actor)))
            return false;
        var next=runner.Legal();
        if(next.Length==0)return false;
        foreach(var reply in next){
            if(reply.Kind=="resolve")continue; // The hit and absence of replacement were checked above.
            if(reply.Don is {} don && don.Count<don.Eligible.Length && don.Zone!="active")return false;
            if(!runner.ForcesDamageLoss(reply,ref remaining))return false;
        }
        return true;
    }

    (int Winner,string Reason,bool Forced)? Outcome(Choice move)
    {
        if(move.Kind=="block")return BlockResult() is {} b?(b.Winner,b.Reason,false):null;
        if(move.Kind=="acceptDamage")return AcceptedDamageResult() is {} d?(d.Winner,d.Reason,false):null;
        // A single fact per key must hold for every concrete DON selection.
        if(move.Don is {} don && don.Count<don.Eligible.Length && don.Zone!="active")return null;
        if(CanFinish(move)){
            var branch=s.Copy();
            var runner=new Referee(pool,branch);
            runner.Apply(move);
            if(branch.Winner>=0)return (branch.Winner,branch.Reason,false);
            // Playing a card may enqueue a mandatory draw rather than
            // immediately consume the last card. Do not cross a choice.
            if(move.Kind is "play" or "replace" or "activate" or "trigger" or "counterEvent" &&
               branch.Actor==s.Actor && branch.Phase=="effect" && branch.Flow==null &&
               branch.Queue is [var only] && only.Owner==s.Actor &&
               only.Ability.Plan?.Steps[0].Op is Operation.Draw or Operation.Mill &&
               runner.Legal() is [{Kind:"effect",Don:null} mandatory]){
                runner.Apply(mandatory);
                if(branch.Winner>=0 && branch.Reason is "deckOut" or "deckOutWin")
                    return (branch.Winner,branch.Reason,true);
            }
        }
        if(move.Kind!="resolve" && DefenseDecision()){
            // Bound the cost of exhaustive negative proofs on wide hands.
            // This never limits legal moves or counts actions in the game.
            int remaining=128;
            if(ForcesDamageLoss(move,ref remaining))return (s.Owner,"damage",true);
        }
        return null;
    }
}
