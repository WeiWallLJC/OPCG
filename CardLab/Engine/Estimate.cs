namespace CardLab;

// This optional probe never runs during Step. Its policies choose uniformly, not intelligently.
// It uses deck-list hypotheses only, never the actual draw order or hidden hand contents.
public sealed partial class Game
{
    public object Estimate(int seat,int revision,int samplingSeed,int samples,bool openDecks,Setup? hypothesis=null,string[]? keys=null)
    {
        if(seat<0 || seat!=state.Actor || revision!=Revision)
            throw new RuleException("actor","仅能从当前决策方估计");
        if(openDecks==(hypothesis!=null))
            throw new RuleException("knowledge","须明确双方构筑已知，或给出一组独立的构筑假设");
        var env=hypothesis==null?setup:Wire.Copy(hypothesis);
        Rulebook.Validate(env);
        if(!env.Decks[seat].Cards.Order(StringComparer.Ordinal).SequenceEqual(setup.Decks[seat].Cards.Order(StringComparer.Ordinal)))
            throw new RuleException("knowledge","不能更换观察方已知的自身构筑");
        var catalog=env.Cards.ToDictionary(c=>c.Id);
        var candidates=keys??Actions.Select(x=>x.Key).ToArray();
        if(samples is <1 or >4096 || candidates.Length==0 || samples*candidates.Length>8192 ||
            candidates.Distinct().Count()!=candidates.Length || candidates.Any(k=>!Actions.Any(c=>c.Key==k)))
            throw new RuleException("samples","候选必须合法且不重复，单次最多 8192 个样本分支");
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
                topCounts[i]=Math.Max(p.KnownTop,state.Look?.Effect.Owner==seat && !searchesDeck?state.Look.Count:0);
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
            if(deck.Leader!=p.Leader.Id || known.Distinct().Any(id=>!catalog.ContainsKey(id) || Wire.Digest(cards[id])!=Wire.Digest(catalog[id])))
                throw new RuleException("knowledge","假设与可见卡片定义不符");
            var left=deck.Cards.Order(StringComparer.Ordinal).ToList();
            foreach(var id in known.Skip(1))if(!left.Remove(id))
                throw new RuleException("knowledge","假设缺少可见卡片 "+id);
            int unseenDraw=i==seat && searchesDeck?0:p.Draw.Count-topCounts[i]-bottomCounts[i];
            int concealedLife=i!=seat && state.DamagedSeat==i && !state.RevealedPublic && state.RevealedToOwner!=null?1:0;
            if(left.Count!=concealedLife+unseenDraw+p.Life.Count-knownLives+(i==seat?0:p.Hand.Count-(p.SeenByRival?.Count??0)))
                throw new RuleException("knowledge","假设的剩余牌数量不符");
            knownPool[i]=left;
        }
        var wins=new int[candidates.Length];
        var random=new Random(samplingSeed);
        for(int trial=0;trial<samples;trial++){
            var world=state.Copy();world.Random=(ulong)random.NextInt64();
            for(int i=0;i<2;i++){
                var p=world.Sides[i];
                var left=new List<string>(knownPool[i]);world.Shuffle(left);
                int unknown=p.Draw.Count-topCounts[i]-bottomCounts[i];
                if(i==seat && inspectedDeck!=null){
                    var middle=inspectedDeck.ToList();
                    world.Shuffle(middle);
                    p.Draw=[..p.Draw.Take(bottomCounts[i]),..middle,..p.Draw.TakeLast(topCounts[i])];
                    unknown=0;
                }else p.Draw=[..p.Draw.Take(bottomCounts[i]),..left.Take(unknown),..p.Draw.TakeLast(topCounts[i])];
                for(int j=0;j<p.Life.Count;j++)if(!Referee.KnownLifeAt(p,j,i,seat,state.LifeLook))p.Life[j]=left[unknown++];
                if(i!=seat){
                    if(state.DamagedSeat==i && !state.RevealedPublic && state.RevealedToOwner!=null)world.RevealedToOwner=left[unknown++];
                    p.Hand=[..left.Skip(unknown),..p.SeenByRival??[]];
                    if(p.SeenByRival!=null)world.Shuffle(p.Hand);
                }
            }
            var available=new Referee(catalog,world).Legal().ToDictionary(x=>x.Key);
            int rolloutSeed=random.Next();
            for(int i=0;i<candidates.Length;i++){
                var branch=world.Copy();var r=new Referee(catalog,branch);
                var stream=new Random(rolloutSeed);
                r.Apply(available[candidates[i]]);
                int ply=0;
                while(branch.Winner<0){
                    if(++ply>Limit)throw new RuleException("limit","评估分支未结束，未返回估计");
                    var moves=r.Legal();
                    r.Apply(moves[stream.Next(moves.Length)]);
                    branch.Events.Clear();
                }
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
