using System.Text.Json;

namespace CardLab;

internal static class SampledForkTests
{
    static void Check(bool ok,string why){
        if(!ok)throw new InvalidOperationException("sampled fork: "+why);
    }
    static void Reject(Action call,string code){
        try{call();}catch(RuleException e)when(e.Code==code){return;}
        throw new InvalidOperationException("expected rejection: "+code);
    }
    static Game Take(Game g,string kind)=>g.Step(g.Status.Actor,g.Revision,g.Actions.First(a=>a.Kind==kind).Key);
    static JsonElement Json(object x)=>JsonSerializer.SerializeToElement(x,Wire.Json);
    static void Compact(JsonElement full,JsonElement brief){
        Check(full.TryGetProperty("cards",out _) && !brief.TryGetProperty("cards",out _),"compact card table");
        Check(full.EnumerateObject().Count()==brief.EnumerateObject().Count()+1,"compact field count");
        foreach(var item in full.EnumerateObject())
            if(item.Name!="cards")Check(item.Value.GetRawText()==brief.GetProperty(item.Name).GetRawText(),
                "compact changed "+item.Name);
    }
    public static void Run(){
        StartingDeckTests.Run();
        Isolation();
        ClosedDecks();
        Protocol();
        DrillWindows();
        Console.WriteLine("PASS sampled search, hidden zones, uniform playouts, decision batches and replay isolation");
    }
    static void DrillWindows(){
        var server=new Server();
        JsonElement Call(object input){
            var reply=Json(server.Handle(Json(input)));
            if(!reply.GetProperty("ok").GetBoolean())throw new InvalidOperationException(reply.GetRawText());
            return reply.GetProperty("result");
        }
        const string game="exercises";
        Call(new{op="new",game,first=0,seed=11});
        var original=Call(new{op="replay",game});
        var source=Game.Load(original.Deserialize<Record>(Wire.Json)!);
        Reject(()=>source.DrillWindows(1,33,1,1,2),"range");
        Reject(()=>source.DrillWindows(int.MaxValue,2,1,1,2),"range");
        Reject(()=>source.DrillWindows(1,1,1,0,2),"samples");
        Reject(()=>source.DrillReplay(13,2,0),"first");
        Reject(()=>source.DrillReplay(13,0,Game.Limit+1),"range");
        Reject(()=>source.SampledFork(0,0,9,true).DrillReplay(11,0,1),"sampled");
        var req=new{op="drillWindows",game,seed=1001,count=3,first=1,salt=997,samples=1};
        var result=Call(req);
        Check(result.GetRawText()==Call(req).GetRawText(),"repeated drill sampling");
        var rows=result.GetProperty("rows").EnumerateArray().ToArray();
        Check(result.GetProperty("games").GetInt32()==req.count && rows.Length>0,"empty drill");
        var unique=new HashSet<(int,int)>();
        foreach(var row in rows){
            int seed=row.GetProperty("seed").GetInt32(),first=row.GetProperty("first").GetInt32();
            int revision=row.GetProperty("revision").GetInt32();
            Check(unique.Add((seed,revision)) && first==(req.first^((seed-req.seed)&1)),"duplicate drill or changed first");
            var view=row.GetProperty("view");
            var actions=view.GetProperty("actions");
            Check(actions.GetArrayLength()>1 && !view.TryGetProperty("cards",out _) &&
                !view.GetProperty("other").TryGetProperty("hand",out _),"drill projection");
            if(row.GetProperty("task").GetString()=="lethal"){
                var rival=view.GetProperty("other");
                Check(view.GetProperty("phase").GetString()=="main" && rival.GetProperty("life").GetInt32()<=1 &&
                    actions.EnumerateArray().Any(a=>a.GetProperty("kind").GetString()=="attack" &&
                        a.GetProperty("target").GetInt32()==rival.GetProperty("leader").GetProperty("uid").GetInt32()),
                        "wrong attack window");
            }else{
                Check(view.GetProperty("phase").GetString() is "block" or "counter" &&
                    view.GetProperty("battle").GetProperty("target").GetInt32()==
                        view.GetProperty("me").GetProperty("leader").GetProperty("uid").GetInt32(),"wrong defense window");
            }
        }
        // Enumerate every possible defense window independently of the
        // sampler and check the priority rule even when later tiers are full.
        for(int i=0;i<req.count;i++){
            int seed=req.seed+i,low=0;
            var gameRows=rows.Where(row=>row.GetProperty("seed").GetInt32()==seed).ToArray();
            var guards=gameRows.Where(row=>row.GetProperty("task").GetString()=="defense").ToArray();
            Check(guards.Length<=6 && gameRows.Length-guards.Length<=4,"drill size");
            var g=source.DrillReplay(seed,req.first^(i&1),0);
            var rng=new Random(unchecked(seed*31+29));
            while(g.Status.Actor!=-1){
                var actions=g.Actions;
                if(actions.Count>=2 && g.Status.Phase is "block" or "counter"){
                    var view=Json(g.Decision(true));
                    var me=view.GetProperty("me");
                    if(me.GetProperty("life").GetInt32()<=1 &&
                       me.GetProperty("leader").GetProperty("uid").GetInt32()==view.GetProperty("battle").GetProperty("target").GetInt32())
                        low++;
                }
                g=g.Step(g.Status.Actor,g.Revision,actions[rng.Next(actions.Count)].Key);
            }
            int selected=guards.Count(row=>row.GetProperty("view").GetProperty("me").GetProperty("life").GetInt32()<=1);
            Check(selected==Math.Min(low,6),"late defense priority");
        }
        foreach(var family in rows.GroupBy(x=>x.GetProperty("task").GetString())){
            var row=family.First();
            int seed=row.GetProperty("seed").GetInt32(),first=row.GetProperty("first").GetInt32();
            int revision=row.GetProperty("revision").GetInt32();
            var cursor=Call(new{op="drillReplay",game,seed,first,revision,to="exercise"});
            string expected=row.GetProperty("view").GetRawText();
            Check(cursor.GetProperty("view").GetRawText()==expected && expected==
                Call(new{op="decision",game="exercise",compact=true}).GetRawText(),"drill cursor mismatch");
            Call(new{op="drop",game="exercise"});
            var log=Call(new{op="drillReplay",game,seed,first,revision}).Deserialize<Record>(Wire.Json)!;
            var replayed=Game.Load(log);
            Check(Json(replayed.Decision(true)).GetRawText()==expected,"drill replay mismatch");
            for(int seat=0;seat<2;seat++){
                var events=replayed.Path().Take(revision)
                    .SelectMany(g=>Json(g.Decision(true)).GetProperty("events").EnumerateArray())
                    .Where(e=>e.GetProperty("audience").GetInt32() is -1 || e.GetProperty("audience").GetInt32()==seat)
                    .TakeLast(16).ToArray();
                var history=cursor.GetProperty("histories")[seat].GetRawText();
                Check(Json(events).GetRawText()==history &&
                    (seat!=replayed.Status.Actor || history==row.GetProperty("history").GetRawText()),"drill event leakage");
            }
        }
        Check(Call(new{op="replay",game}).GetRawText()==original.GetRawText(),"drill changed source");
    }
    public static Game Sample(Game game,int seed){
        var branch=game.SampledFork(game.Status.Actor,game.Revision,seed,true);
        branch.Audit();
        Check(Wire.Digest(game.Decision(true))==Wire.Digest(branch.Decision(true)),
            "sampling changed visible state or legal choices at "+game.Revision);
        return branch;
    }
    static void Isolation(){
        Game Opening(Setup setup)=>Take(Take(Take(new Game(setup,0,4),"keep"),"keep"),"end");
        var original=Opening(Samples.Demo());
        var setup=Samples.Demo();Array.Reverse(setup.Decks[0].Cards);
        var permuted=Opening(setup);
        var before=Wire.Digest(original.Export());
        Check(original.Observe(1).GetRawText()==permuted.Observe(1).GetRawText() &&
            original.Observe(0).GetRawText()!=permuted.Observe(0).GetRawText(),"hidden permutation fixture");
        Reject(()=>original.SampledFork(0,3,2,true),"actor");
        Reject(()=>original.SampledFork(1,2,2,true),"actor");
        Reject(()=>original.SampledFork(1,3,2,false),"knowledge");
        Reject(()=>original.SampledFork(1,3,2,true,Samples.Demo()),"knowledge");
        Reject(()=>original.Playout(2),"sampledOnly");
        var hypothesis=Samples.Demo();
        var marker=hypothesis.Cards.Single(c=>c.Id=="SCOUT") with {Id="HYPOTHETICAL",CopyLimit=50};
        hypothesis=hypothesis with {Cards=[..hypothesis.Cards,marker]};
        Array.Fill(hypothesis.Decks[0].Cards,marker.Id);
        var guessed=original.SampledFork(1,3,13,false,hypothesis);
        guessed.Audit();
        StartingDeckTests.Player(guessed.Observe(0),hypothesis);
        StartingDeckTests.Player(Json(Take(guessed,"end").Decision(true)),hypothesis);
        Check(guessed.Observe(0).GetProperty("me").GetProperty("hand").EnumerateArray().All(c=>c.GetString()==marker.Id)
            && original.Observe(1).GetRawText()==guessed.Observe(1).GetRawText(),"ignored independent deck hypothesis");
        var inHand=original.Observe(1).GetProperty("me").GetProperty("hand").EnumerateArray().Select(c=>c.GetString()).ToHashSet();
        var undrawn=Array.FindIndex(hypothesis.Cards,c=>c.Kind==CardKind.Character &&
            hypothesis.Decks[1].Cards.Contains(c.Id) && !inHand.Contains(c.Id));
        hypothesis.Cards[undrawn]=hypothesis.Cards[undrawn] with {Name="ALTERED"};
        Reject(()=>original.SampledFork(1,3,13,false,hypothesis),"knowledge");

        var root=original.SampledFork(1,3,13,true);
        Check(original.Observe(1).GetRawText()==root.Observe(1).GetRawText(),"changed actor's view");
        foreach(var sample in new[]{permuted.SampledFork(1,3,13,true),
            permuted.SampledFork(1,3,13,false,Samples.Demo()),Game.Load(original.Export()).SampledFork(1,3,13,true)}){
            sample.Audit();
            foreach(int seat in new[]{-1,0,1})
                Check(root.Observe(seat).GetRawText()==sample.Observe(seat).GetRawText(),"copied real secrets");
            Check(Wire.Digest(root.Playout(99))==Wire.Digest(sample.Playout(99)),"sampled result depends on real secrets");
        }
        Check(root.Observe(0).GetRawText()!=original.SampledFork(1,3,14,true).Observe(0).GetRawText(),"ignored sample seed");
        Reject(()=>root.Undo(),"range");
        Reject(()=>root.Export(),"sampled");
        var child=Take(root,"end");
        Check(child.Undo()==root,"cannot undo within sample");
        Reject(()=>child.Undo(2),"range");
        Reject(()=>child.Journal("judge"),"sampled");
        Reject(()=>child.Journal("public"),"sampled");
        Reject(()=>child.Export(),"sampled");
        var start=original.Undo(3).SampledFork(0,0,99,true);
        Check(start.Observe(1).GetProperty("events").EnumerateArray().All(
            e=>e.GetProperty("type").GetString()!="privateDraw"),"copied hidden opening draw events");
        Reject(()=>start.Export(),"sampled");
        Reject(()=>start.Undo(),"range");

        var view=child.Observe(0).GetRawText();
        var result=Json(child.Playout(257));
        Check(result.EnumerateObject().Count()==2 && result.GetRawText()==Json(child.Playout(257)).GetRawText() &&
            child.Observe(0).GetRawText()==view,"destructive or inconsistent playout");
        var g=child;var rng=new Random(257);
        while(g.Status.Winner<0){
            var actions=g.Actions;
            g=g.Step(g.Status.Actor,g.Revision,actions[rng.Next(actions.Count)].Key);
        }
        Check(result.GetProperty("winner").GetInt32()==g.Status.Winner &&
            result.GetProperty("steps").GetInt32()==g.Revision-child.Revision,"uniform policy differs from normal Step");
        Check(Json(g.Playout(77)).GetProperty("steps").GetInt32()==0,"played past terminal");
        Check(before==Wire.Digest(original.Export()),"mutated real history");
    }

    static void ClosedDecks(){
        var lib=CardLibrary.Current.Value;
        var setup=Program.Sample("st01"); // red against green
        var left=setup.Decks[0];
        var right=setup.Decks[1];
        var assumed=right with {Cards=Program.Sample("shanks").Decks[0].Cards};
        var different=right with {Cards=Program.Sample("mihawk").Decks[0].Cards};
        var guess=lib.Build(left,assumed);
        var a=new Game(setup,0,107);
        var b=new Game(lib.Build(left,different),0,107);
        foreach(var phase in new[]{"initial","mulligan","keep","end"}){
            if(phase!="initial"){a=Take(a,phase);b=Take(b,phase);}
            int who=a.Status.Actor;
            if(who==1)continue;
            Check(a.Observe(0).GetRawText()==b.Observe(0).GetRawText() &&
                a.Observe(1).GetRawText()!=b.Observe(1).GetRawText(),"closed sample fixture");
            var before=Wire.Digest(a.Export());
            var proposed=assumed.Cards.ToArray();
            var world=a.ClosedFork(0,a.Revision,405,proposed);
            proposed[0]="INVALID";
            world.Audit();
            Reject(()=>world.Export(),"sampled");
            StartingDeckTests.Player(world.Observe(1),guess);
            Check(world.Observe(0).GetRawText()==a.Observe(0).GetRawText(),"closed actor projection");
            var other=b.ClosedFork(0,b.Revision,405,assumed.Cards);
            var again=a.ClosedFork(0,a.Revision,405,assumed.Cards.Reverse().ToArray());
            foreach(var seat in new[]{0,1,-1}){
                string raw=world.Observe(seat).GetRawText();
                Check(raw==other.Observe(seat).GetRawText() && raw==again.Observe(seat).GetRawText(),
                    "closed sample depends on hidden deck, seed or list order");
            }
            Check(Wire.Digest(world.Playout(111))==Wire.Digest(other.Playout(111)),"closed playout depends on real deck");
            Check(before==Wire.Digest(a.Export()),"closed sample changed live game");
            Reject(()=>a.ClosedFork(1,a.Revision,82,assumed.Cards),"actor");
            Reject(()=>a.ClosedFork(0,a.Revision+1,82,assumed.Cards),"actor");
            Reject(()=>a.ClosedFork(0,a.Revision,82,left.Cards),"knowledge");
            Reject(()=>a.ClosedFork(0,a.Revision,82,proposed),"knowledge");
            StartingDeckTests.Player(a.ClosedFork(0,a.Revision,82,right.Cards).Observe(1),setup);
            Check(a.ClosedFork(0,a.Revision,405,assumed.Cards).Observe(1).GetRawText()!=
                a.ClosedFork(0,a.Revision,406,assumed.Cards).Observe(1).GetRawText(),"closed seed ignored");
        }
        // Same ID with different definitions cannot be silently substituted for
        // the actor's known deck, even if the changed card has yet to be drawn.
        var changed=Wire.Copy(setup);
        int index=Array.FindIndex(changed.Cards,c=>c.Id==left.Cards[0]);
        changed.Cards[index]=changed.Cards[index] with {Name="custom"};
        Reject(()=>new Game(changed,0,107).ClosedFork(0,0,1,right.Cards),"knowledge");

        var rng=new Random(712);
        bool rejected=false,trigger=false;
        for(int t=0;t<3;t++){
            var g=new Game(setup,t%2,rng.Next());
            while(g.Status.Actor>=0){
                int seat=g.Status.Actor;
                var test=g.ClosedFork(seat,g.Revision,42,setup.Decks[1-seat].Cards);
                test.Audit();
                Check(Wire.Digest(g.Decision(true))==Wire.Digest(test.Decision(true)),"closed actor's hidden information changed");
                trigger|=g.Status.Phase=="trigger";
                if(!rejected && seat==0 && g.Observe(0).GetProperty("other").GetProperty("board").GetArrayLength()>0){
                    Reject(()=>g.ClosedFork(0,g.Revision,42,assumed.Cards),"knowledge");
                    rejected=true;
                }
                var actions=g.Actions;
                g=g.Step(seat,g.Revision,actions[rng.Next(actions.Count)].Key);
            }
        }
        Check(rejected && trigger,"no visible rival/trigger fixture");
    }

    static void Protocol(){
        var server=new Server();
        JsonElement Call(object request,string? error=null){
            var response=Json(server.Handle(Json(request)));
            if(error!=null){
                Check(!response.GetProperty("ok").GetBoolean() &&
                    response.GetProperty("error").GetProperty("code").GetString()==error,"expected "+error);
                return default;
            }
            Check(response.GetProperty("ok").GetBoolean(),response.GetRawText());
            return response.GetProperty("result");
        }
        const string game="live";
        var cards=Program.Sample("st01").Decks[1].Cards;
        Call(new{op="new",game="closed",first=0,seed=9,sample="st01"});
        void Invalid(object request)=>Call(request,"knowledge");
        Invalid(new{op="sampledFork",game="closed",to="belief",revision=0,seat=0,seed=3,rivalDeck=cards[..49]});
        Invalid(new{op="sampledFork",game="closed",to="belief",revision=0,seat=0,seed=3,rivalDeck=new int[50]});
        Invalid(new{op="sampledFork",game="closed",to="belief",revision=0,seat=0,seed=3,rivalDeck=cards,assumeDecks="open"});
        Invalid(new{op="sampledFork",game="closed",to="belief",revision=0,seat=0,seed=3,rivalDeck=cards,hypothesis=Program.Sample("st01")});
        Invalid(new{op="estimate",game="closed",revision=0,seat=0,seed=3,rivalDeck=cards});
        Call(new{op="sampledFork",game="closed",to="belief",revision=0,seat=0,seed=3,rivalDeck=cards});
        Call(new{op="replay",game="belief"},"sampled");
        Call(new{op="drop",game="belief"});
        Call(new{op="drop",game="closed"});
        Call(new{op="new",game,first=0,seed=11});
        var first=Call(new{op="decision",game});
        Check(first.GetRawText()==Call(new{op="observe",game,seat=0}).GetRawText(),"decision differs from observe");
        Compact(first,Call(new{op="decision",game,compact=true}));
        var key=first.GetProperty("actions")[0].GetProperty("key").GetString();
        Call(new{op="playout",game,seed=9},"sampledOnly");
        Call(new{op="act",game,seat=0,revision=0,key,compact=1},"invalidRequest");
        Call(new{op="act",game,seat=0,revision=0,key="bad"},"illegal");
        var events=Call(new{op="batch",requests=new object[]{
            new{op="sampledFork",game,to="s",seat=0,revision=0,seed=87,assumeDecks="open"},
            new{op="act",game="s",seat=0,revision=0,key,compact=true},
            new{op="decision",game="s"},
            new{op="playout",game="s",seed=37},
            new{op="drop",game="s"}
        }});
        Check(events.EnumerateArray().All(e=>e.GetProperty("ok").GetBoolean()),events.GetRawText());
        Compact(events[2].GetProperty("result"),events[1].GetProperty("result"));
        Check(events[0].GetProperty("result").GetRawText()==Call(new{op="status",game}).GetRawText() &&
            first.GetRawText()==Call(new{op="decision",game}).GetRawText(),"batch changed source");
        var next=Call(new{op="act",game,seat=0,revision=0,key,analysis=new{score=0.2}});
        Check(next.GetRawText()==Call(new{op="observe",game,seat=1}).GetRawText(),"act returned wrong seat");
        var log=Call(new{op="replay",game}).Deserialize<Record>(Wire.Json)!;
        var g=Game.Load(log);
        Check(log.Steps[0].Analysis?.GetProperty("score").GetDouble()==0.2 &&
            g.Observe(1).GetRawText()==next.GetRawText(),"act replay");
        var rng=new Random(110);
        while(g.Status.Winner<0){
            var actions=g.Actions;var move=actions[rng.Next(actions.Count)];
            var donIds=move.Don is {} don?don.Eligible.Reverse().Take(don.Count).ToArray():null;
            next=Call(new{op="act",game,seat=g.Status.Actor,revision=g.Revision,key=move.Key,donIds,compact=true});
            g=g.Step(g.Status.Actor,g.Revision,move.Key,donIds:donIds);
            if(g.Status.Winner<0)Compact(g.Observe(g.Status.Actor),next);
        }
        var end=Json(new{actor=-1,g.Revision,g.Status.Winner,g.Status.Turn,g.Status.Phase,g.Status.Reason});
        Check(next.GetRawText()==end.GetRawText() && next.GetRawText()==Call(new{op="decision",game}).GetRawText(),
            "terminal response");
        Check(Call(new{op="replay",game}).GetRawText()==Json(g.Export()).GetRawText(),"act payment IDs in replay");
    }
}
