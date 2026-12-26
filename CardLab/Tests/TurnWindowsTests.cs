using System.Text.Json;

namespace CardLab;

internal static class TurnWindowsTests
{
    static JsonElement Json(object obj)=>JsonSerializer.SerializeToElement(obj,Wire.Json);
    static void Check(bool condition,string reason){
        if(!condition)throw new InvalidOperationException("Turn windows: "+reason);
    }

    static void PairedTargets()
    {
        // The other player's hand and Life differ but neither is visible.
        Game Opening(Setup setup){
            var g=new Game(setup,0,4);
            foreach(var kind in new[]{"keep","keep","end","end"})
                g=g.Step(g.Status.Actor,g.Revision,g.Actions.First(a=>a.Kind==kind).Key);
            return g;
        }
        var setup=Samples.Demo();
        var original=Opening(setup);
        Array.Reverse(setup.Decks[1].Cards);
        var permuted=Opening(setup);
        Check(Wire.Digest(original.Decision(true))==Wire.Digest(permuted.Decision(true)) &&
            Wire.Digest(original.Observe(1))!=Wire.Digest(permuted.Observe(1)),"hidden permutation fixture");
        var before=Wire.Digest(original.Export());
        var score=Json(original.TurnScore(407,3,Game.Limit));
        Check(score.GetRawText()==Json(permuted.TurnScore(407,3,Game.Limit)).GetRawText(),
            "labels depend on actual hidden cards");
        // The general estimate API provides an independent paired rollout
        // implementation. It uses the same RNG schedule and always finishes.
        var estimates=Json(original.Estimate(0,original.Revision,407,3,true)).GetProperty("estimates");
        for(int i=0;i<estimates.GetArrayLength();i++){
            Check(estimates[i].GetProperty("key").GetString()==original.Actions[i].Key &&
                estimates[i].GetProperty("wins").GetInt32()==score.GetProperty("wins")[i].GetInt32() &&
                score.GetProperty("cuts")[i].GetInt32()==0,"unequal sampled worlds or random streams");
        }
        var cut=Json(original.TurnScore(407,3,1));
        Check(cut.GetProperty("cuts").EnumerateArray().All(x=>x.GetInt32()==3) &&
            cut.GetProperty("wins").EnumerateArray().All(x=>x.GetInt32()==0),"step limit counted as result");
        Check(before==Wire.Digest(original.Export()),"source modified");
    }

    public static void Run()
    {
        PairedTargets();
        var server=new Server();
        JsonElement Call(object message){
            var reply=Json(server.Handle(Json(message)));
            if(!reply.GetProperty("ok").GetBoolean())throw new InvalidOperationException(reply.GetRawText());
            return reply.GetProperty("result");
        }
        const string game="turns";
        var setup=Samples.Demo();
        Call(new{op="new",game,seed=2,first=0});
        foreach(var op in new[]{"turnWindows","drillWindows"}){
            var scored=Call(new{op,game,seed=1001,count=3,first=1,samples=1,salt=2}).GetProperty("rows");
            var blind=Call(new{op,game,seed=1001,count=3,first=1,samples=2,salt=9,score=false}).GetProperty("rows");
            Check(scored.GetArrayLength()>0 && blind.GetArrayLength()==scored.GetArrayLength(),"blind sample size");
            for(int i=0;i<blind.GetArrayLength();i++){
                var row=blind[i];
                StartingDeckTests.Player(row.GetProperty("view"),setup);
                Check(!row.TryGetProperty("score",out _) && !row.TryGetProperty("scoreSeed",out _) &&
                    row.EnumerateObject().All(p=>p.Value.GetRawText()==scored[i].GetProperty(p.Name).GetRawText()),
                    "blind sample changed or contains targets");
                var score=scored[i].GetProperty("score");
                if(op=="drillWindows")continue;
                var v=row.GetProperty("view");
                var moves=v.GetProperty("actions");
                var other=v.GetProperty("other");
                var me=v.GetProperty("me");
                Check(moves.GetArrayLength()>1 && !other.TryGetProperty("hand",out _) &&
                    score.GetProperty("trials").GetInt32()==1 &&
                    score.GetProperty("wins").GetArrayLength()==moves.GetArrayLength() &&
                    score.GetProperty("cuts").GetArrayLength()==moves.GetArrayLength(),"actor projection or action order");
                if(row.GetProperty("task").GetString()=="offense"){
                    int hits=moves.EnumerateArray().Count(a=>a.GetProperty("kind").GetString()=="attack" &&
                        a.GetProperty("target").GetInt32()==other.GetProperty("leader").GetProperty("uid").GetInt32());
                    Check(v.GetProperty("phase").GetString()=="main" && other.GetProperty("life").GetInt32()>0 &&
                        hits>0 && (hits>1 || me.GetProperty("activeDon").GetInt32()>0),"offense eligibility");
                }else{
                    var battle=v.GetProperty("battle");
                    Check(row.GetProperty("task").GetString()=="guard" && me.GetProperty("life").GetInt32()>0 &&
                        v.GetProperty("phase").GetString() is "block" or "counter" &&
                        battle.GetProperty("attackPower").GetInt32()>=battle.GetProperty("defensePower").GetInt32() &&
                        battle.GetProperty("target").GetInt32()==me.GetProperty("leader").GetProperty("uid").GetInt32() &&
                        other.GetProperty("board").EnumerateArray().Prepend(other.GetProperty("leader"))
                            .Any(u=>!u.GetProperty("rested").GetBoolean() && !u.GetProperty("noRest").GetBoolean() &&
                                !u.GetProperty("noAttack").GetBoolean() &&
                                u.GetProperty("uid").GetInt32()!=battle.GetProperty("attacker").GetInt32()),
                        "guard without current or follow-up threat");
                }
            }
            if(op=="drillWindows")continue;
            var groups=blind.EnumerateArray().GroupBy(x=>x.GetProperty("task").GetString()).ToArray();
            Check(groups.Length==2,"expected offense and guard examples");
            foreach(var group in groups){
                Check(group.GroupBy(x=>x.GetProperty("seed").GetInt32()).All(g=>
                    g.Count()<=3 && g.Select(r=>r.GetProperty("revision").GetInt32()).Distinct().Count()==g.Count()),
                    "too many or duplicate rows");
                var row=group.First();
                var cursor=Call(new{op="drillReplay",game,to=group.Key,seed=row.GetProperty("seed"),
                                   first=row.GetProperty("first"),revision=row.GetProperty("revision")});
                var view=cursor.GetProperty("view");
                Check(view.GetRawText()==row.GetProperty("view").GetRawText() &&
                    cursor.GetProperty("histories")[view.GetProperty("actor").GetInt32()].GetRawText()==
                    row.GetProperty("history").GetRawText(),"failed to replay blind observation");
            }
        }
        Console.WriteLine("PASS turn windows, paired terminal outcomes, hidden zones and score-free replay");
    }
}
