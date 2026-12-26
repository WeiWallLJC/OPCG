namespace CardLab;

internal sealed partial class Referee
{
    // This is only a public indication of further threats. After this battle,
    // changes to the field, locks and payment requirements can still intervene.
    internal bool OtherReadyAttacker()=>s.Sides[s.Owner].Units().Any(u=>
        u.Uid!=s.Fight!.From && !u.Rested && u.NoRestThrough<=0 && u.NoAttackThrough<=0 &&
        (u.Born!=s.Turn || Keywords(u,s.Owner).HasFlag(Keyword.Rush)));
}

public sealed partial class Game
{
    sealed record TurnCandidate(Game Position,string Task,int Life,bool Multiple);

    TurnCandidate? TurnWindow()
    {
        if(state.Winner>=0 || choices.Value.Length<2)return null;
        var target=state.Sides[1-state.Owner];
        int life=target.Life.Count;
        if(life==0)return null;
        if(state.Phase=="main" && state.Owner==state.Actor){
            int count=choices.Value.Count(a=>a.Kind=="attack" && a.Target==target.Leader.Uid);
            if(count==0 || count==1 && state.Sides[state.Owner].Active==0)return null;
            return new(this,"offense",life,count>1);
        }
        if(state.Phase is "block" or "counter" && state.Actor!=state.Owner &&
            state.Fight?.To==target.Leader.Uid && referee.DrillGap()>=0 && referee.OtherReadyAttacker())
            return new(this,"guard",life,true);
        return null;
    }

    static IEnumerable<TurnCandidate> TurnSelection(List<TurnCandidate> pool,int seed)
    {
        var candidates=pool.ToArray();
        new Random(unchecked(seed*7919+7063)).Shuffle(candidates);
        foreach(var group in candidates.GroupBy(x=>x.Task)){
            // One per Life band, then fill missing slots from the same
            // shuffled candidates, favoring lower Life and multi-attacker turns.
            var ranked=group.OrderByDescending(x=>x.Multiple).ThenBy(x=>Math.Min(x.Life,3)).ToArray();
            var bands=ranked.DistinctBy(x=>Math.Min(x.Life,3));
            foreach(var item in bands.Concat(ranked).Distinct().Take(3))yield return item;
        }
    }

    // For each sampled world, replay every first move with the same stream
    // of uniform follow-up actions. The only target is the final winner.
    internal object TurnScore(int seed,int trials,int budget=256)
    {
        if(trials is <1 or >16 || budget<=0 || Revision>=Limit)
            throw new RuleException("samples","回合推演需要 1 到 16 次采样及有效的剩余步数");
        var plan=Plan(state.Actor,Revision,true,null);
        var roots=choices.Value;
        var wins=new int[roots.Length];
        var cuts=new int[roots.Length];
        int remaining=Math.Min(budget,Limit-Revision)-1;
        var random=new Random(seed);
        for(int j=0;j<trials;j++){
            var world=SampleState(plan,(ulong)random.NextInt64());
            var available=new Referee(plan.Catalog,world).Legal();
            if(available.Length!=roots.Length)throw new RuleException("drill","采样后动作数量改变");
            int stream=random.Next();
            for(int i=0;i<roots.Length;i++){
                if(available[i].Key!=roots[i].Key)throw new RuleException("drill","采样后动作顺序改变");
                var branch=world.Copy();
                var r=new Referee(plan.Catalog,branch);
                r.Apply(available[i]);
                try{Finish(branch,r,new Random(stream),remaining);}
                catch(RuleException e) when(e.Code=="limit"){cuts[i]++;continue;}
                if(branch.Winner==state.Actor)wins[i]++;
            }
        }
        return new{trials,wins,cuts};
    }

    internal object TurnWindows(int seed,int count,int first,int samples,int salt,bool score=true)
    {
        if(count is <1 or >32 || seed>int.MaxValue-count+1)
            throw new RuleException("range","每次采集 1 到 32 局，种子不能越界");
        if(samples is <1 or >16)throw new RuleException("samples","每个局面采样 1 到 16 次");
        List<object> rows=[];
        for(int i=0;i<count;i++){
            int gameSeed=seed+i,start=first^(i&1);
            List<TurnCandidate> candidates=[];
            foreach(var g in DrillPath(gameSeed,start))
                if(g.TurnWindow() is {} item)candidates.Add(item);
            foreach(var item in TurnSelection(candidates,gameSeed).OrderBy(x=>x.Position.Revision)){
                var g=item.Position;
                int? scoreSeed=score?unchecked(1000003*gameSeed+8191*g.Revision+4789*salt+start):null;
                rows.Add(new{item.Task,seed=gameSeed,first=start,g.Revision,scoreSeed,
                    view=g.Decision(true),history=g.DrillHistory(g.state.Actor),
                    score=scoreSeed.HasValue?g.TurnScore(scoreSeed.Value,samples):null});
            }
        }
        return new{games=count,rows};
    }
}
