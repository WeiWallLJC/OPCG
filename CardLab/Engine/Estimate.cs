namespace CardLab;

// Both the search API and the uniform rollout probe sample the same information set.
// Hidden draws, hands and Life come from deck lists and a fresh, caller-supplied seed.
public sealed partial class Game
{
    sealed record SamplingPlan(Setup Environment,Dictionary<string,Card> Catalog,
        List<string>[] Unseen,int[] KnownTop,int[] KnownBottom,string[]? InspectedDeck,
        IReadOnlyDictionary<string,int>? AssumedRival,bool Closed);

    // The same immutable position is often sampled hundreds of times during search.
    // Plans never contain a sampled draw. Cache at most one closed hypothesis
    // at this position, independently of the explicit open-list sampler.
    SamplingPlan? openPlan,closedPlan;

    SamplingPlan Plan(int seat,int revision,bool openDecks,Setup? hypothesis)
    {
        if(seat<0 || seat!=state.Actor || revision!=Revision)
            throw new RuleException("actor","仅能从当前决策方估计");
        if(openDecks==(hypothesis!=null))
            throw new RuleException("knowledge","须明确双方构筑已知，或给出一组独立的构筑假设");
        if(openDecks && openPlan!=null)return openPlan;
        var env=setup;
        var catalog=cards;
        if(hypothesis!=null){
            env=Wire.Copy(hypothesis);
            Rulebook.Validate(env);
            catalog=env.Cards.ToDictionary(c=>c.Id);
            if(!env.Decks[seat].Cards.Order(StringComparer.Ordinal).SequenceEqual(setup.Decks[seat].Cards.Order(StringComparer.Ordinal)))
                throw new RuleException("knowledge","不能更换观察方已知的自身构筑");
        }
        return MakePlan(seat,env,catalog,openDecks,false);
    }

    SamplingPlan MakePlan(int seat,Setup env,Dictionary<string,Card> catalog,bool openDecks,bool closed)
    {
        var knownPool=new List<string>[2];
        int[] topCounts=new int[2],bottomCounts=new int[2];
        // A whole-deck search reveals its contents but not the order. Keep
        // those cards separate from unknown Life, even in small decks.
        string[]? inspectedDeck=null;
        bool searchesDeck=state.Look?.Effect.Owner==seat &&
            state.Look.Step.Op is Operation.DeployFromDeck or Operation.SearchDeck;
        for(int i=0;i<2;i++){
            var p=state.Sides[i];var deck=env.Decks[i];
            var known=p.Field().Select(u=>u.Id).Concat(p.Trash).ToList();
            int knownLives=0;
            for(int j=0;j<p.Life.Count;j++)if(Referee.KnownLifeAt(p,j,i,seat,state.LifeLook)){known.Add(p.Life[j]);knownLives++;}
            if(i==seat){
                known.AddRange(p.Hand);
                if(state.DamagedSeat==i && state.RevealedToOwner!=null)known.Add(state.RevealedToOwner);
                // A rollout must not replace a player's private search window or
                // the suffix they just arranged. They can overlap near deck-out.
                topCounts[i]=Math.Max(p.PublicTop?1:0,Math.Max(p.KnownTop,
                    state.Look?.Effect.Owner==seat && !searchesDeck?state.Look.Count:0));
                bottomCounts[i]=Math.Min(p.KnownBottom,p.Draw.Count-topCounts[i]);
                known.AddRange(p.Draw.TakeLast(topCounts[i]));
                known.AddRange(p.Draw.Take(bottomCounts[i]));
                if(searchesDeck){
                    inspectedDeck=p.Draw.Skip(bottomCounts[i]).Take(p.Draw.Count-topCounts[i]-bottomCounts[i])
                        .Order(StringComparer.Ordinal).ToArray();
                    known.AddRange(inspectedDeck);
                }
            }else{
                if(state.DamagedSeat==i && state.RevealedPublic && state.RevealedToOwner!=null)known.Add(state.RevealedToOwner);
                if(p.PublicTop || p.RivalTop){known.Add(p.Draw[^1]);topCounts[i]=1;}
                if(p.SeenByRival is {} shown)known.AddRange(shown);
            }
            if(!openDecks){
                // Own deck definitions and cards shown in the current event log
                // remain known even when a particular copy is now in a hidden zone.
                IEnumerable<string> visible=known;
                if(i==seat)visible=visible.Concat(setup.Decks[i].Cards)
                    .Concat(state.Events.Where(e=>(e.Audience<0||e.Audience==seat)&&e.Card!=null).Select(e=>e.Card!));
                if(closed && i==seat){
                    visible=visible.Concat(state.Queue.Select(q=>q.Id)).Concat((state.AtEnd??[]).Select(q=>q.Id));
                    if(state.Flow!=null)visible=visible.Append(state.Flow.Effect.Id);
                }
                if(deck.Leader!=p.Leader.Id || visible.Distinct().Any(id=>!catalog.TryGetValue(id,out var offered) ||
                    !cards.TryGetValue(id,out var actual) || (closed?!StandardDefinition(actual):Wire.Digest(actual)!=Wire.Digest(offered))))
                    throw new RuleException("knowledge","假设与可见卡片定义不符");
            }
            var left=deck.Cards.Order(StringComparer.Ordinal).ToList();
            foreach(var id in known.Skip(1))if(!left.Remove(id))
                throw new RuleException("knowledge","假设缺少可见卡片 "+id);
            int unseenDraw=i==seat && searchesDeck?0:p.Draw.Count-topCounts[i]-bottomCounts[i];
            int concealedLife=i!=seat && state.DamagedSeat==i && !state.RevealedPublic && state.RevealedToOwner!=null?1:0;
            if(left.Count!=concealedLife+unseenDraw+p.Life.Count-knownLives+(i==seat?0:p.Hand.Count-(p.SeenByRival?.Count??0)))
                throw new RuleException("knowledge","假设的剩余牌数量不符");
            knownPool[i]=left;
        }
        var plan=new SamplingPlan(env,catalog,knownPool,topCounts,bottomCounts,inspectedDeck,
            openDecks?null:Side.MainDeckCounts(env.Decks[1-seat]),closed);
        if(openDecks)openPlan=plan;
        if(closed)closedPlan=plan;
        return plan;
    }

    State SampleState(SamplingPlan plan,ulong random)
    {
        int seat=state.Actor;
        var world=state.Copy();
        // A later decision in this world may belong to the hypothetical opponent.
        if(plan.AssumedRival!=null)world.Sides[1-seat].StartingDeck=plan.AssumedRival;
        if(plan.Closed){
            // Do not carry over a rival's private notes. Only the root actor's
            // observation and publicly revealed positions constrain these worlds.
            var self=world.Sides[seat];var rival=world.Sides[1-seat];
            self.RivalTop=false;self.KnownToRival=null;self.PrivatelySeen=null;
            rival.KnownToSelf=null;rival.KnownTop=rival.PublicTop?1:0;rival.KnownBottom=0;
        }
        world.Random=random;
        for(int i=0;i<2;i++){
            var p=world.Sides[i];
            int top=plan.KnownTop[i], bottom=plan.KnownBottom[i];
            var left=new List<string>(plan.Unseen[i]);world.Shuffle(left);
            int unknown=0;
            if(i==seat && plan.InspectedDeck!=null){
                var middle=plan.InspectedDeck.ToList();
                world.Shuffle(middle);
                for(int j=0;j<middle.Count;j++)p.Draw[bottom+j]=middle[j];
            }else for(int j=bottom;j<p.Draw.Count-top;j++)p.Draw[j]=left[unknown++];
            for(int j=0;j<p.Life.Count;j++)
                if(!Referee.KnownLifeAt(p,j,i,seat,state.LifeLook))p.Life[j]=left[unknown++];
            if(i!=seat){
                if(state.DamagedSeat==i && !state.RevealedPublic && state.RevealedToOwner!=null)world.RevealedToOwner=left[unknown++];
                p.Hand=[..left.Skip(unknown),..p.SeenByRival??[]];
                if(p.SeenByRival!=null)world.Shuffle(p.Hand);
            }
        }
        return world;
    }

    Game(Game origin,SamplingPlan plan,int samplingSeed)
    {
        // Keep the public cursor and rules but never retain a link to the actual game.
        Revision=origin.Revision;sampledAt=Revision;
        first=origin.first;seed=samplingSeed;source=origin.source;rules=origin.rules;
        setup=plan.Environment;cards=plan.Catalog;
        state=origin.SampleState(plan,(ulong)new Random(samplingSeed).NextInt64());
        state.Events.AddRange(origin.state.Events.Where(e=>e.Audience<0 || e.Audience==state.Actor));
        referee=new(cards,state);
        choices=new(referee.Legal);
    }

    public Game SampledFork(int seat,int revision,int samplingSeed,bool openDecks,Setup? hypothesis=null)
        =>new(this,Plan(seat,revision,openDecks,hypothesis),samplingSeed);

    // Uniform over legal action keys, with the same default DON selection as Step.
    // Only the policy uses this RNG. Any effect shuffles use the sampled world's RNG.
    static int Finish(State branch,Referee r,Random stream,int remaining)
    {
        int steps=0;
        while(branch.Winner<0){
            if(steps>=remaining)throw new RuleException("limit","评估分支未结束，未返回估计");
            var moves=r.Legal();
            r.Apply(moves[stream.Next(moves.Length)]);
            branch.Events.Clear();
            steps++;
        }
        return steps;
    }

    public object Playout(int policySeed)
    {
        if(sampledAt==null)throw new RuleException("sampledOnly","仅采样分支可以执行随机推演");
        var branch=state.Copy();
        int steps=Finish(branch,new Referee(cards,branch),new Random(policySeed),Limit-Revision);
        return new{winner=branch.Winner,steps};
    }

    public object Estimate(int seat,int revision,int samplingSeed,int samples,bool openDecks,Setup? hypothesis=null,string[]? keys=null)
    {
        var plan=Plan(seat,revision,openDecks,hypothesis);
        var catalog=plan.Catalog;
        var legal=choices.Value.Select(x=>x.Key).ToHashSet(StringComparer.Ordinal);
        var candidates=keys??choices.Value.Select(x=>x.Key).ToArray();
        if(samples is <1 or >4096 || candidates.Length==0 || (long)samples*candidates.Length>8192 ||
            candidates.Distinct().Count()!=candidates.Length || candidates.Any(k=>!legal.Contains(k)))
            throw new RuleException("samples","候选必须合法且不重复，单次最多 8192 个样本分支");
        var wins=new int[candidates.Length];
        var random=new Random(samplingSeed);
        for(int trial=0;trial<samples;trial++){
            var world=SampleState(plan,(ulong)random.NextInt64());
            var available=new Referee(catalog,world).Legal().ToDictionary(x=>x.Key);
            int rolloutSeed=random.Next();
            for(int i=0;i<candidates.Length;i++){
                var branch=world.Copy();var r=new Referee(catalog,branch);
                var stream=new Random(rolloutSeed);
                r.Apply(available[candidates[i]]);
                Finish(branch,r,stream,Limit-Revision-1);
                if(branch.Winner==seat)wins[i]++;
            }
        }
        object Row(string key,int i){
            double p=(double)wins[i]/samples,z=1.96,d=1+z*z/samples;
            double center=(p+z*z/(2*samples))/d;
            double half=z*Math.Sqrt(p*(1-p)/samples+z*z/(4.0*samples*samples))/d;
            return new{key,wins=wins[i],samples,rate=p,lower95=Math.Max(0,center-half),upper95=Math.Min(1,center+half)};
        }
        return new{seat,revision,policy="uniform-random-v1",knowledge=openDecks?"openDecks":"hypothesis",
            sampler="uniform-unseen-v1",samplingSeed,estimates=candidates.Select(Row).ToArray()};
    }
}
