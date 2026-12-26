namespace CardLab;

internal sealed partial class Referee
{
    // These are facts about legal choices in the current actor's view.
    // Never annotate stored actions: these are not part of the replay hash.
    internal bool HandSearch()=>s.Look is {Ordering:false, Step:{
        Op:Operation.Search or Operation.SearchHidden, TrashSelected:not true,
        TrashRemaining:not true, DrawOnMiss:not true, OrderRemainder:not true}};

    internal Operation? SelectOp(int source)
    {
        if(s.Phase!="effect" || s.Look!=null)return null;
        var flow=s.Flow;
        var pending=flow?.Effect??s.Queue.FirstOrDefault(q=>q.Owner==s.Actor && q.Uid==source);
        return pending?.Ability.Plan?.Steps[flow?.Index??0].Op;
    }

    bool EmptyTargets(Choice move)
    {
        if(move.Cost==0 && move.Hand<0)return false;
        var main=At(pool[Unit(move.Source).Id],Timing.Main);
        if(main?.Plan is not {Alternative:null,Steps:[{
            Aim:Aim.EnemyUnit or Aim.EnemyField,
            Op:Operation.Freeze or Operation.Rest or Operation.KnockOut or Operation.RestFreeze
        }]})return false;
        // Query the actual post-payment offer, including any discard reactions.
        // This limited class contains only field targets and no intervening draw.
        var branch=s.Copy();
        var runner=new Referee(pool,branch);
        runner.Apply(move);
        if(branch.Actor!=s.Actor || branch.Queue is not [var paid] ||
           paid.Uid!=move.Source || paid.Ability.When!=Timing.Main)return false;
        var choices=runner.Legal();
        return choices.Any(a=>a.Kind=="select") &&
            choices.All(a=>a.Kind=="decline" || a.Kind=="select" && a.Targets is []);
    }

    Dictionary<string,object>? ChoiceFacts(Choice[] legal)
    {
        if(s.Phase is not ("effect" or "main" or "block" or "counter" or "trigger"))return null;
        Dictionary<string,object>? facts=null;
        foreach(var move in legal){
            Dictionary<string,object>? fact=move.Kind switch{
                "activate" when EmptyTargets(move)=>new(){["emptyTargets"]=true},
                "search" when HandSearch()=>new(){["handGain"]=move.Targets?.Length??(move.Amount>0?1:0)},
                "select"=>SelectOp(move.Source) switch{
                    Operation.ReadyDon=>new(){["donGain"]=move.Amount},
                    Operation.Rest=>new(){["operation"]="rest"},
                    Operation.Freeze=>new(){["operation"]="freeze"},
                    _=>null
                },
                _=>null
            };
            if(GuardAfterBoost(move) is bool guard)(fact??=[])["guardNow"]=guard;
            if(Outcome(move) is {} result){
                var prefix=result.Forced?"forced":"terminal";
                (fact??=[])[prefix+"Outcome"]=result.Winner==s.Actor?1:-1;
                fact[prefix+"Reason"]=result.Reason;
            }
            if(fact!=null)(facts??=[])[move.Key]=fact;
        }
        return facts;
    }
}

public sealed partial class Game
{
    sealed record BasicCandidate(Game Position,string Task,int Band);

    BasicCandidate? BasicsWindow()
    {
        if(state.Winner>=0 || choices.Value.Length<2)return null;
        var moves=choices.Value;
        if(state.Phase=="counter" && state.Fight?.To==state.Sides[state.Actor].Leader.Uid &&
            moves.Any(a=>a.Kind=="counter")){
            int gap=referee.DrillGap();
            int sum=moves.Where(a=>a.Kind=="counter").Sum(a=>a.Amount);
            return new(this,"counter",gap<0?0:sum<=gap?1:2);
        }
        if(state.Phase=="main"){
            bool attack=moves.Any(a=>a.Kind=="attack");
            int band=!attack?0:state.Sides[state.Actor].Active==0?1:2;
            return new(this,"main",band);
        }
        if(state.Phase!="effect")return null;
        if(referee.HandSearch() && moves.All(a=>a.Kind=="search"))
            return new(this,"search",0);
        if(moves.Any(a=>a.Kind!="select" || a.Source!=moves[0].Source))return null;
        var op=referee.SelectOp(moves[0].Source);
        if(op==Operation.ReadyDon)return new(this,"ready",0);
        if(op is Operation.Rest or Operation.Freeze &&
           moves.SelectMany(a=>a.Targets??[]).Distinct().Count()>=2)
            return new(this,"target",op==Operation.Rest?0:1);
        return null;
    }

    internal object BasicsWindows(int seed,int count,int first,int samples,int salt,bool score=true)
    {
        if(count is <1 or >32 || seed>int.MaxValue-count+1)
            throw new RuleException("range","每次采集 1 到 32 局，种子不能越界");
        if(samples is <1 or >16)throw new RuleException("samples","每个局面采样 1 到 16 次");
        List<object> rows=[];
        for(int i=0;i<count;i++){
            int gameSeed=seed+i,start=first^(i&1);
            var pool=DrillPath(gameSeed,start).Select(g=>g.BasicsWindow()).OfType<BasicCandidate>().ToArray();
            new Random(unchecked(gameSeed*7919+7927)).Shuffle(pool);
            var selected=pool.GroupBy(x=>x.Task).SelectMany(group=>
                group.DistinctBy(x=>x.Band).Concat(group).Distinct().Take(group.Key is "main" or "counter"?3:2));
            foreach(var item in selected.OrderBy(x=>x.Position.Revision)){
                var g=item.Position;
                int? scoreSeed=score && item.Task!="counter"?
                    unchecked(1000003*gameSeed+8191*g.Revision+4789*salt+start):null;
                rows.Add(new{item.Task,seed=gameSeed,first=start,g.Revision,scoreSeed,
                    view=g.Decision(true),history=g.DrillHistory(g.state.Actor),
                    score=scoreSeed.HasValue?g.TurnScore(scoreSeed.Value,samples):null});
            }
        }
        return new{games=count,rows};
    }
}
