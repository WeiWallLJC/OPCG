using Table=CardLab.StarterTwentyTests.Table;
using static CardLab.BlueTables;
namespace CardLab;

internal static class TwelfthBlueTests
{
    public static void Run(){
        var t=new Table("OP12-041");t.Us.Hand=["OP12-059",Duck];
        Activate(t,t.Us.Leader);Return(t);t.Do("handEvent",a=>a.Hand==0);t.Do("effect");
        Check(t.Us.Active==9 && t.Us.Trash.Contains("OP12-059") && t.Us.Hand.Count==2,"Sanji uses one event from hand without paying its printed cost");
        t=new("OP12-061");Activate(t,t.Us.Leader);Return(t);t.Do("effect");
        Check(!t.Us.Leader.Reacted && t.Us.NextPlayDiscount?.Amount==2,"Law discount and KO substitution are independent");
        t.Us.Hand=["OP12-073"];var move=t.Moves.Single(a=>a.Kind=="play");t.Do("play");Add(t);t.Do("select");
        Check(t.Us.NextPlayDiscount==null && t.Us.Active==10-move.Cost,"Law spends reduction and adds one active DON");
        t=new();Enemy(t,"OP12-061");var law=t.Spawn(t.Them,Law,true);KO(t,law,2);t.Do("saveAllyByLife");
        Check(t.Them.Hand.Count==1 && t.Them.Life.Count==1 && t.Them.Board.Contains(law),"Rosinante can substitute for a battle KO");
        t=new();var sanji=t.Spawn(t.Them,"OP12-070");t.Play("ST03-015");Pick(t,sanji);t.Do("saveReturnDon");
        Check(t.Them.Total==9 && t.Them.Board.Contains(sanji),"Sanji returns a specific DON instead of returning to hand");
        t=new();var protector=t.Spawn(t.Them,"OP12-048");var ally=t.Spawn(t.Them,"OP12-051");t.Them.Hand=[Duck];
        t.Play("ST03-015");Pick(t,ally);t.Do("saveDiscard");
        Check(protector.Rested && t.Them.Hand.Count==0 && t.Them.Board.Contains(ally),"protect a blue Navy character by resting and discarding");
        t=new();SetDon(t,1,8);var victim=t.Spawn(t.Them,Duck);t.Play("OP12-075");Pick(t,victim);t.Do("effect");
        Check(t.S.Actor==1,"opponent decides whether to take DON");Add(t);
        Check(t.Them.Total==9 && t.Them.Board.Count==0 && t.S.Actor==0,"optional rival ramp");
        t=new();t.Them.Trash=["OP12-059","OP12-059","OP12-059","OP12-059"];Counter(t,"OP12-059");Pick(t,t.Them.Leader);
        Check(t.S.Fight!.Boost==4000,"Concasser checks trash events");
    }
}
