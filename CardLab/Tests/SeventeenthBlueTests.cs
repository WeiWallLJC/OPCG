using Table=CardLab.StarterTwentyTests.Table;
using static CardLab.BlueTables;
namespace CardLab;

internal static class SeventeenthBlueTests
{
    public static void Run(){
        const string Rocks="OP17-118",Wang="OP17-041",Kyo="OP17-045",Base="OP17-043",Kaido="OP17-063";
        var t=new Table();t.Us.Hand=[Wang,Wang,"OP17-057",Base,"OP17-054"];t.Play(Rocks);t.Do("effect");t.Do("deploy",a=>a.Hand==0);
        Check(t.Moves.Any(a=>a.Hand==1) && !t.Moves.Any(a=>a.Hand==0),"Xebec includes stage but excludes duplicate names");
        t.Do("deploy",a=>a.Hand==1);
        Check(t.Us.Stage?.Id=="OP17-057" && t.Us.Board.Count==2,"Xebec summons a character and a stage");
        t=new();t.Us.Hand=[Base,"OP17-049",Wang];t.Play(Rocks);t.Do("effect");t.Do("deploy",a=>a.Hand==0);
        Check(!t.Moves.Any(a=>a.Hand==0) && t.Moves.Any(a=>a.Hand==1),"Xebec caps total cost at nine");
        t=new();t.Them.Hand=[Wang];t.Spawn(t.Them,Kaido);Attack(t);t.Do("pass");t.Do("counter");
        Check(t.S.Fight!.Boost==1000,"Kaido gives zero-counter characters a counter");
        t=new("OP17-058");SetDon(t,0,7);t.Us.Hand=[Duck,Duck];t.Play("OP17-077");t.Do("discardCost");Add(t,3);
        Check(t.Us.Active==3 && t.Us.Total==10 && t.Us.Hand.Count==0,"Kundali pays both cards and three extra DON");
        t=new();var victim=t.Spawn(t.Them,Duck);t.Us.Hand=[Wang,Base,Kyo];t.Play("OP17-042");t.Do("reveal");Pick(t,victim);
        Check(victim.TurnPower==-3000 && t.Us.ShownHand?.Count==3,"reveal three Rocks cards before reduction");
        t=new();t.Us.Hand=[Duck];t.Spawn(t.Them,Duck);t.Spawn(t.Them,Nami);t.Play(Wang);t.Do("discardCost");t.Do("select");
        Check(t.Moves.Any(a=>a.Kind=="orderFieldBottom") && t.S.Actor==1,"opponent orders the two one-cost cards");
        t=new();t.Them.Hand=[Duck,Duck];t.Play("OP17-049");t.Do("effect");t.Do("allowPenalty");t.Do("effect");
        Check(t.Us.Hand.Count==2 && t.Them.Hand.Count==2,"Linlin lets Rival decline discarding and allow draw");
    }
}
