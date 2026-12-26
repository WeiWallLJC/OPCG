using System.Text.Json;

namespace CardLab;

internal static class StartingDeckTests
{
    static JsonElement Json(object value)=>JsonSerializer.SerializeToElement(value,Wire.Json);
    static void Check(bool ok,string reason)
    {
        if(!ok)throw new InvalidOperationException("Starting deck: "+reason);
    }

    internal static void Player(JsonElement view,Setup setup)
    {
        int seat=view.GetProperty("seat").GetInt32();
        var deck=setup.Decks[seat];
        var counts=view.GetProperty("me").GetProperty("startingDeck");
        var rows=counts.EnumerateObject().ToArray();
        Check(!view.GetProperty("other").TryGetProperty("startingDeck",out _),"rival list exposed");
        Check(rows.Select(p=>p.Name).SequenceEqual(deck.Cards.Distinct().Order(StringComparer.Ordinal)),
            "missing, unordered, or extra entries");
        Check(rows.All(p=>p.Value.GetInt32()==deck.Cards.Count(id=>id==p.Name)),"copy counts");
        if(view.TryGetProperty("cards",out var cards))
            Check(rows.All(p=>cards.GetProperty(p.Name).GetProperty("id").GetString()==p.Name),"own definitions");
    }

    public static void Run()
    {
        var setup=Program.Sample("baji"); // 22 copies of one card, distinct colors on the two sides.
        var start=new Game(setup,0,4);
        var game=start;
        foreach(var kind in new[]{"mulligan","keep","end"})
            game=game.Step(game.Status.Actor,game.Revision,game.Actions.First(a=>a.Kind==kind).Key);
        foreach(var g in new[]{start,game,game.Undo(),Game.Load(game.Export())}){
            Player(Json(g.Decision(true)),setup);
            Player(Json(g.Decision(false)),setup);
            foreach(var seat in new[]{0,1}){
                var view=g.Observe(seat);
                Player(view,setup);
                var ids=view.GetProperty("cards");
                Check(!setup.Decks[1-seat].Cards.Any(id=>ids.TryGetProperty(id,out _)),"rival definitions");
            }
        }
        foreach(var seat in new[]{0,1})
            foreach(var frame in Json(game.Journal("p"+seat)).GetProperty("frames").EnumerateArray())
                Player(frame.GetProperty("view"),setup);
        foreach(var privateFree in new[]{game.Observe(-1),Json(game.Journal("public")),Json(game.Journal("judge")),Json(game.Export())})
            Check(!privateFree.GetRawText().Contains("\"startingDeck\":"),"extra data in public, judge or replay");

        var demo=Samples.Demo();
        var initial=new Game(demo,0,4,"demo");
        // Recorded before adding the derived counts to the player projection.
        Check(initial.Export().Initial=="7692A421638AEBD38596DE467C0587626A90E01937F1D390C06B5455F8CD744E","replay digest");
        Array.Reverse(demo.Decks[0].Cards);
        var reordered=new Game(demo,0,4,"demo");
        Player(reordered.Observe(0),demo);
        Check(initial.Observe(0).GetProperty("me").GetProperty("startingDeck").GetRawText()==
            reordered.Observe(0).GetProperty("me").GetProperty("startingDeck").GetRawText(),"initial order exposed");
    }
}
