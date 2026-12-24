using System.Text.Json;
namespace CardLab;
internal static class IntegrationTests
{
    static void Require(bool ok,string problem){if(!ok)throw new Exception(problem);}
    static void Reject(Action test)
    {
        try{test();}catch(RuleException){return;}
        throw new Exception("expected rejection");
    }
    static Game Take(Game g,string kind)=>g.Step(g.Status.Actor,g.Revision,g.Actions.First(a=>a.Kind==kind).Key);
    static JsonElement Journal(Game g,string who)=>JsonSerializer.SerializeToElement(g.Journal(who),Wire.Json);
    public static void Run()
    {
        foreach(string id in CardLibrary.Excluded.Keys){
            var fixture=Samples.Demo().Decks[0];
            Reject(()=>CardLibrary.Current.Value.Build(fixture with {Leader=id},fixture,true));
        }
        // Include initialized leaders and physical DON in the historical snapshot.
        var aState=new StarterTwentyTests.Table().S;
        var oldState=Wire.ReplayDigest(aState,Rulebook.PhysicalDon);
        var newState=Wire.ReplayDigest(aState,Rulebook.Version);
        aState.Sides[0].HighestEvent=6;
        aState.Sides[1].CharacterKO=true;
        aState.Direct=new(1,"main",null,0,false,null,null);
        Require(oldState==Wire.ReplayDigest(aState,Rulebook.PhysicalDon) &&
            newState!=Wire.ReplayDigest(aState,Rulebook.Version),"per-version replay state");
        var input=Samples.Demo();
        var blue=Samples.Blue(Program.Table);
        var start=new Game(input,0,4);
        input.Decks[0].Cards[0]="ALTERED";
        var branch=Take(Take(start,"keep"),"keep");
        Require(branch.Status.Turn==1 && !branch.Actions.Any(m=>m.Kind=="attack"),"first turn");
        Require(branch.Observe(0).GetProperty("me").GetProperty("activeDon").GetInt32()==1,"initial DON");
        var b=Take(branch,"end");
        Require(b.Status.Actor==1 && b.Observe(1).GetProperty("me").GetProperty("handCount").GetInt32()==6 &&
            b.Observe(1).GetProperty("me").GetProperty("activeDon").GetInt32()==2 && b.Actions.All(m=>m.Kind!="attack"),"second opening");
        Require(b.Undo(3)==start && !start.Export().Setup.Decks[0].Cards.Contains("ALTERED"),"persistent history");
        Reject(()=>b.Step(0,3,"end"));
        Reject(()=>b.Step(1,2,"end"));
        Reject(()=>b.Estimate(1,3,1,1,false));
        var open=Wire.Digest(b.Estimate(1,3,123,2,true));
        var again=Wire.Digest(Game.Load(b.Export()).Estimate(1,3,123,2,true));
        Require(open==again,"reproducible sampled worlds");
        var assumption=Samples.Demo();
        var alt=Samples.Demo();
        Array.Reverse(alt.Decks[0].Cards);
        var other=Take(Take(Take(new Game(alt,0,4),"keep"),"keep"),"end");
        Require(b.Observe(1).GetRawText()==other.Observe(1).GetRawText(),"hidden permutation changed public facts");
        Require(b.Observe(0).GetRawText()!=other.Observe(0).GetRawText(),"test failed to permute private state");
        Require(Wire.Digest(b.Estimate(1,3,123,3,false,assumption))==Wire.Digest(other.Estimate(1,3,123,3,false,assumption)),
            "hypothetical samples affected by real opponent hand");
        var secret=b.Step(1,3,b.Actions[0].Key,JsonSerializer.SerializeToElement(new{comment="private-sentinel"}));
        foreach(var seat in new[]{"public","p0","p1"}){
            var journal=Journal(secret,seat);
            Require(!journal.TryGetProperty("replay",out _)&&!journal.GetRawText().Contains("private-sentinel"),"leaked annotation");
            foreach(var frame in journal.GetProperty("frames").EnumerateArray()){
                var v=frame.GetProperty("view");
                Require(!frame.TryGetProperty("privateState",out _)&&!frame.TryGetProperty("views",out _),"leaked state");
                Require(!v.GetProperty("other").TryGetProperty("hand",out _),"other hand visible");
                if(seat=="public")Require(!v.GetProperty("me").TryGetProperty("hand",out _) &&
                    !v.GetProperty("actions").EnumerateArray().Any() && !frame.TryGetProperty("decision",out _),"public secret");
            }
        }
        Require(Journal(secret,"judge").GetRawText().Contains("private-sentinel"),"lost private notes");
        var log=secret.Export();
        Reject(()=>Game.Load(log with {Seed=777}));
        log.Steps[1]=log.Steps[1] with {Check="mismatch"};Reject(()=>Game.Load(log));
        var corrupted=Samples.Demo();Array.Fill(corrupted.Decks[0].Cards,"SCOUT");Reject(()=>Rulebook.Validate(corrupted));
        long total=0;
        for(int i=0;i<128;i++){
            var g=new Game(i%4<2?blue:Samples.Demo(),i%2,1023+i);
            var rng=new Random(413+i);
            while(g.Status.Actor>=0){
                g.Audit();
                g=g.Step(g.Status.Actor,g.Revision,g.Actions[rng.Next(g.Actions.Count)].Key);
            }
            g.Audit();total+=g.Revision;
            var copy=Game.Load(Wire.Copy(g.Export()));
            Require(copy.Status==g.Status && copy.Observe(0).GetRawText()==g.Observe(0).GetRawText(),"full replay");
        }
        Console.WriteLine($"PASS 128 matches / {total} decisions, conservation, undo, replay, privacy and rollout isolation");
        DuelReplays();
    }

    static void DuelReplays()
    {
        const int gamesPerOrder=16;
        foreach(string source in new[]{"duel","reverse","ace","shanks","newgate","baji","luffy","mihawk","yamato","rbace","sabo","st01","st02","st03","st04","st05","st06","st07","st08","st09"}){
            var setup=Program.Sample(source);
            bool reverse=source=="reverse";
            int steps=0,explicitCount=0,nonDefault=0;
            for(int round=0;round<gamesPerOrder;round++){
                int seed=51401+round+(reverse?gamesPerOrder:0);
                var game=new Game(setup,round%2,seed,source);
                var rng=new Random(seed+1000);
                var receipts=new List<(int Step,int[] Ids)>();
                while(game.Status.Actor>=0){
                    game.Audit();
                    var legal=game.Actions;
                    var action=legal[rng.Next(legal.Count)];
                    int[]? ids=null;
                    if(action.Don is {} req && rng.Next(2)==0){
                        var eligible=req.Eligible.ToArray();
                        rng.Shuffle(eligible);
                        ids=eligible[..req.Count];
                        if(!ids.SequenceEqual(req.Eligible.Take(req.Count)))nonDefault++;
                        receipts.Add((game.Revision,ids));
                    }
                    game=game.Step(game.Status.Actor,game.Revision,action.Key,donIds:ids);
                }
                game.Audit();
                var log=Wire.Copy(game.Export());
                string label=$"{source} seed={seed}";
                Require(game.Status.Winner is 0 or 1 && log.Rules==Rulebook.Version &&
                    log.Steps.Length==game.Revision,label+" incomplete duel");
                foreach(var (index,ids) in receipts)
                    Require(log.Steps[index].DonIds?.SequenceEqual(ids)==true,label+" DON receipt at "+index);
                var replay=Game.Load(log);
                replay.Audit();
                Require(replay.Status==game.Status,label+" terminal status");
                foreach(int view in new[]{-1,0,1})
                    Require(replay.Observe(view).GetRawText()==game.Observe(view).GetRawText(),label+" final view "+view);
                steps+=game.Revision;
                explicitCount+=receipts.Count;
            }
            Require(nonDefault>0,source+" did not exercise non-default DON selection");
            Console.WriteLine($"PASS {source}: {gamesPerOrder} {Rulebook.Version} games / {steps} decisions / {explicitCount} explicit DON choices ({nonDefault} non-default)");
        }
    }
}
