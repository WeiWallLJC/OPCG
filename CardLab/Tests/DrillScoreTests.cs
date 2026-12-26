using System.Text.Json;

namespace CardLab;

internal static class DrillScoreTests
{
    const int Trials=3;
    static void Check(bool ok,string reason){
        if(!ok)throw new InvalidOperationException("Drill score: "+reason);
    }

    // Deterministic regression fixtures only, never generated as learning data.
    static Setup TestDeck(string[] defense,int power=5000)
    {
        static Card Unit(string id,int counter=0,Keyword keywords=Keyword.None)=>
            new(id,CardKind.Character,["Red"],1,5000,counter,Keywords:keywords,CopyLimit:50);
        Card[] cards=[
            new("NORTH",CardKind.Leader,["Red"],Life:1,Power:power),
            new("SOUTH",CardKind.Leader,["Red"],Life:1,Power:5000),
            Unit("UNIT"),Unit("GUARD",1000),Unit("BIG",2000),Unit("BLOCK",keywords:Keyword.Blocker),
            new("FOUR",CardKind.Event,["Red"],1,CopyLimit:50,
                Abilities:[new(Timing.Counter,Operation.CombatBoost,4000,Aim.Defender)])
        ];
        return new(cards,[new("NORTH",Enumerable.Repeat("UNIT",50).ToArray()),new("SOUTH",defense)]);
    }

    static int Index(Game game,string kind,int? amount=null)=>
        Array.FindIndex(game.Actions.ToArray(),a=>a.Kind==kind && (amount==null || a.Amount==amount));

    static Game Pick(Game game,params string[] steps)
    {
        foreach(var kind in steps){
            var move=game.Actions.First(x=>x.Kind==kind);
            game=game.Step(game.Status.Actor,game.Revision,move.Key);
        }
        return game;
    }
    static Game Opening(string defender,int power=5000,bool board=false,bool block=false)
    {
        var g=Pick(new Game(TestDeck(Enumerable.Repeat(defender,50).ToArray(),power),0,16),"keep","keep");
        if(board)g=Pick(g,"play");
        g=Pick(g,"end");
        if(block)g=Pick(g,"play");
        return Pick(g,"end");
    }
    static (double[] Values,int[] Wins,int[] Rollouts) Score(Game g,string task)
    {
        var before=Wire.Digest(g.Export());
        var score=JsonSerializer.SerializeToElement(g.DrillScore(task,119,Trials),Wire.Json);
        Check(Wire.Digest(g.Export())==before && score.GetRawText()==
            JsonSerializer.Serialize(g.DrillScore(task,119,Trials),Wire.Json),"mutable or nondeterministic labels");
        g.Audit();
        var values=score.GetProperty("values").Deserialize<double[]>()!;
        var upper=score.GetProperty("upper").Deserialize<double[]>()!;
        var wins=score.GetProperty("wins").Deserialize<int[]>()!;
        var unknown=score.GetProperty("unknown").Deserialize<int[]>()!;
        var success=score.GetProperty("success").Deserialize<double[]>()!;
        var rolls=score.GetProperty("rolloutWins").Deserialize<int[]>()!;
        var cuts=score.GetProperty("rolloutCuts").Deserialize<int[]>()!;
        int attempts=score.GetProperty("rolloutTrials").GetInt32();
        Check(attempts==(task=="lethal"?2*Trials:0) &&
            rolls.Length==values.Length && cuts.Length==values.Length,"paired rollout counts");
        Check(values.Length==g.Actions.Count,"action alignment");
        for(int i=0;i<values.Length;i++){
            Check(wins[i]>=0 && unknown[i]>=0 && wins[i]+unknown[i]<=Trials,"unresolved count");
            Check(rolls[i]>=0 && cuts[i]>=0 && rolls[i]+cuts[i]<=attempts,"rollout denominator");
            Check(success[i]==wins[i]/(double)Trials,"success denominator");
            Check(0<=values[i] && values[i]<=upper[i] && upper[i]<=1,"minimax interval");
            if(task=="lethal")Check(values[i]==success[i] && upper[i]==(wins[i]+unknown[i])/(double)Trials,"proof bounds");
            else {
                double resource=1.0/(Trials+2);
                Check(values[i]>=success[i]*(1-resource)-1e-10 &&
                      upper[i]<=(wins[i]+unknown[i])/(double)Trials*(1-resource)+resource+1e-10,
                      "one extra successful sample must outweigh all resource differences");
            }
        }
        return (values,wins,rolls);
    }
    internal static void Run()
    {
        var attack=Opening("UNIT");
        var first=Score(attack,"lethal");
        Check(first.Wins[Index(attack,"attack")]==0,"cannot one-shot one Life with one bare attacker");
        Check(first.Rollouts.All(x=>x==0),"rollouts must stop at the turn boundary");
        var last=Pick(attack,"attack","pass","resolve","take","end","end");
        var one=Score(last,"lethal");
        Check(one.Wins[Index(last,"attack")]==Trials && one.Wins[Index(last,"end")]==0,"direct lethal");
        Check(one.Rollouts[Index(last,"attack")]==2*Trials && one.Rollouts[Index(last,"end")]==0,
            "all unopposed lethal continuations must win");
        var two=Opening("UNIT",board:true);
        Check(Score(two,"lethal").Wins[Index(two,"attack")]>0,"two-attack line from one Life");

        var guard=Pick(Opening("GUARD"),"attack","pass");
        var defense=Score(guard,"defense");
        Check(defense.Wins[Index(guard,"resolve")]==0 && defense.Wins[Index(guard,"counter")]==Trials,"tie hits, +1000 defends");
        var safe=Pick(guard,"counter");
        var avoid=Score(safe,"defense");
        Check(avoid.Wins.All(x=>x==Trials) && avoid.Values[Index(safe,"resolve")]>avoid.Values[Index(safe,"counter")],
            "already safe and another card spent");
        var eventWindow=Pick(Opening("FOUR",8000),"attack","pass");
        var events=Score(eventWindow,"defense");
        Check(events.Wins[Index(eventWindow,"counterEvent")]==Trials && events.Wins[Index(eventWindow,"resolve")]==0,
            "live counter event and available DON");
        var block=Pick(Opening("BLOCK",block:true),"attack");
        var blocked=Score(block,"defense");
        Check(blocked.Wins[Index(block,"pass")]==0 && blocked.Wins[Index(block,"block")]==Trials,"blocker redirect");
        var mixed=TestDeck([..Enumerable.Repeat("BIG",25),..Enumerable.Repeat("GUARD",25)]);
        var hidden=Pick(new Game(mixed,0,20),"keep","keep","end","end");
        var both=Pick(hidden,"attack","pass");
        var spend=Score(both,"defense");
        Check(spend.Values[Index(both,"counter",1000)]>spend.Values[Index(both,"counter",2000)],"consumed counter resource");
        Array.Reverse(mixed.Decks[1].Cards);
        var swapped=Pick(new Game(mixed,0,20),"keep","keep","end","end");
        Check(Wire.Digest(hidden.Decision(true))==Wire.Digest(swapped.Decision(true)) &&
              Wire.Digest(hidden.Observe(1))!=Wire.Digest(swapped.Observe(1)) &&
              Wire.Digest(hidden.DrillScore("lethal",9,Trials))==Wire.Digest(swapped.DrillScore("lethal",9,Trials)),
              "true private hand leaked into sampled targets");
        var blank=TestDeck(["GUARD",..Enumerable.Repeat("UNIT",49)],9000);
        var hard=Enumerable.Range(1,100).Select(i=>Pick(new Game(blank,0,i),"keep","keep","end","end","attack","pass"))
            .First(g=>Index(g,"counter")>=0);
        var fail=Score(hard,"defense");
        Check(fail.Wins.All(x=>x==0) && fail.Values[Index(hard,"resolve")]>fail.Values[Index(hard,"counter")],
            "no defense succeeds, compare spent resources");
        Console.WriteLine("PASS paired lethal and defense drill objectives, resource ties, hidden worlds");
    }
}
