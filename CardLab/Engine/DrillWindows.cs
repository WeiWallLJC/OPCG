namespace CardLab;

internal sealed partial class Referee
{
    // Current, public values only. This is for stratifying exercises, not
    // for choosing an action, scoring a move, or anticipating card effects.
    internal int DrillPower(Piece piece,int seat)=>Power(piece,seat);
    internal int DrillGap()=>Power(Unit(s.Fight!.From),s.Owner)-Power(Unit(s.Fight.To),1-s.Owner);
}

public sealed partial class Game
{
    // Replay and sampling use this exact same random legal policy. The other
    // two random streams (window selection and scoring) never affect play.
    IEnumerable<Game> DrillPath(int seed,int first)
    {
        if(sampledAt!=null)throw new RuleException("sampled","不能用假设分支导出真实训练轨迹");
        var game=new Game(setup,first,seed,source,rules);
        var rng=new Random(unchecked(seed*31+29));
        while(true){
            yield return game;
            if(game.state.Winner>=0)yield break;
            var moves=game.choices.Value;
            game=game.Step(game.state.Actor,game.Revision,moves[rng.Next(moves.Length)].Key);
        }
    }

    // Mirrors learner.search.advance_history. An event must have been
    // delivered to that revision's actor AND be visible to the requested
    // seat. The current revision's events are already in Decision().
    Fact[] DrillHistory(int seat)
    {
        List<Fact> result=new(16);
        for(var p=parent;p!=null && result.Count<16;p=p.parent){
            var events=p.state.Events;
            for(int i=events.Count-1;i>=0 && result.Count<16;i--){
                var e=events[i];
                if(e.Audience<0 || e.Audience==seat && p.state.Actor==seat)result.Add(e);
            }
        }
        result.Reverse();
        return result.ToArray();
    }

    internal Game DrillReplay(int seed,int first,int revision)
    {
        if(revision<0 || revision>Limit)throw new RuleException("range","局面编号超出范围");
        return DrillPath(seed,first).FirstOrDefault(g=>g.Revision==revision)
            ?? throw new RuleException("range","该局已在指定局面前结束");
    }
    internal object DrillCursor()=>new{view=Decision(true),histories=new[]{DrillHistory(0),DrillHistory(1)}};

    enum Stratum { Direct, Setup, LastLife, Single, More, Block, Counter, Safe }
    Stratum? DrillStratum()
    {
        if(state.Winner>=0 || choices.Value.Length<2)return null;
        var side=state.Sides[1-state.Owner];
        if(state.Phase=="main" && side.Life.Count<=1){
            var attacks=choices.Value.Where(c=>c.Kind=="attack" && c.Target==side.Leader.Uid);
            if(!attacks.Any())return null;
            if(side.Life.Count==1)return Stratum.LastLife;
            int power=referee.DrillPower(side.Leader,1-state.Owner);
            return attacks.Any(a=>a.Amount>=power)?Stratum.Direct:Stratum.Setup;
        }
        if(state.Fight?.To!=side.Leader.Uid || state.Actor==state.Owner)return null;
        if(state.Phase=="block")return Stratum.Block;
        if(state.Phase!="counter")return null;
        int gap=referee.DrillGap();
        if(gap<0)return Stratum.Safe;
        if(side.Life.Count!=0)return Stratum.Counter;
        return choices.Value.Any(a=>a.Kind=="counter" && a.Amount>gap)?Stratum.Single:Stratum.More;
    }

    static IEnumerable<Game> DrillSelection(List<(Game game,Stratum stratum)> items,int seed)
    {
        // Uniform within each stratum. Exhaust the scarce 0/1-life defense
        // windows before considering early-turn examples.
        var pool=items.ToArray();
        new Random(unchecked(seed*7919+117)).Shuffle(pool);
        var taken=new HashSet<Game>();
        IEnumerable<Game> Select((Game game,Stratum stratum)[] subset,int limit,Stratum[] slots,Stratum[] fill)
        {
            foreach(var tier in slots){
                var (pick,_)=subset.FirstOrDefault(x=>x.stratum==tier && !taken.Contains(x.game));
                if(pick!=null){taken.Add(pick);yield return pick;if(--limit==0)yield break;}
            }
            foreach(var (g,tier) in subset)
                if(fill.Contains(tier) && taken.Add(g)){yield return g;if(--limit==0)yield break;}
        }
        foreach(var g in Select(pool,4,[Stratum.Direct,Stratum.Setup,Stratum.LastLife,Stratum.Direct],
                                  [Stratum.Direct,Stratum.Setup,Stratum.LastLife]))yield return g;
        int left=6;
        foreach(bool lowLife in new[]{true,false}){
            var group=pool.Where(p=>(p.game.state.Sides[1-p.game.state.Owner].Life.Count<=1)==lowLife).ToArray();
            foreach(var g in Select(group,left,
                [Stratum.Single,Stratum.More,Stratum.Block,Stratum.Counter,Stratum.Safe,Stratum.Single],
                lowLife?[Stratum.Single,Stratum.More,Stratum.Block,Stratum.Counter,Stratum.Safe]:
                        [Stratum.Single,Stratum.More,Stratum.Block,Stratum.Counter])){
                yield return g;
                if(--left==0)yield break;
            }
        }
    }

    internal object DrillWindows(int seed,int count,int first,int samples,int salt,bool score=true)
    {
        if(count is <1 or >32 || seed>int.MaxValue-count+1)
            throw new RuleException("range","每次采集 1 到 32 局，种子不能越界");
        if(samples is <1 or >16)throw new RuleException("samples","每个局面采样 1 到 16 次");
        List<object> rows=[];
        for(int i=0;i<count;i++){
            int gameSeed=seed+i,start=first^(i&1);
            List<(Game,Stratum)> candidates=[];
            foreach(var g in DrillPath(gameSeed,start))
                if(g.DrillStratum() is {} tier)candidates.Add((g,tier));
            foreach(var g in DrillSelection(candidates,gameSeed).OrderBy(g=>g.Revision)){
                var task=g.state.Phase=="main"?"lethal":"defense";
                int? scoreSeed=score?unchecked(1000003*gameSeed+8191*g.Revision+4789*salt+start):null;
                rows.Add(new{task,seed=gameSeed,first=start,g.Revision,scoreSeed,
                    view=g.Decision(true),history=g.DrillHistory(g.state.Actor),
                    score=scoreSeed.HasValue?g.DrillScore(task,scoreSeed.Value,samples):null});
            }
        }
        return new{games=count,rows};
    }
}
