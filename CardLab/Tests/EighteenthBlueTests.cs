using Table=CardLab.StarterTwentyTests.Table;
using static CardLab.BlueTables;
namespace CardLab;

internal static class EighteenthBlueTests
{
    public static void Run(){
        const string Gunko="OP18-060",Saint="OP18-065",Knight="OP18-064",Boat="OP18-078";
        var t=new Table(Gunko);t.Us.Trash=[Knight];t.Play(Saint);Return(t);t.Do("fromTrash",a=>a.Amount==1);
        t.Do("effect",a=>a.Source==t.Us.Leader.Uid);t.Do("discard",a=>a.Hand==0);t.Do("decline");
        Check(t.Us.Hand.Count==1 && t.Us.Leader.Reacted && !t.Us.Leader.Used,"trash entry does not consume leader's main effect");
        Activate(t,t.Us.Leader);t.Do("discardCost");Add(t);
        Check(t.Us.Total==10 && t.Us.Hand.Count==0,"Gunko uses the character's base power");
        t=new();var provider=t.Spawn(t.Them,"OP18-069");var victim=t.Spawn(t.Them,"OP18-072",true);KO(t,victim,2);t.Do("saveReturnDon");
        Check(provider.Rested && t.Them.Board.Contains(victim) && t.Them.Total==9,"Franky Family requires both rest and return");
        t=new();victim=t.Spawn(t.Them,"OP18-068",true);KO(t,victim,5);t.Do("saveReturnDon");
        Check(victim.Reacted && t.Them.Board.Contains(victim) && t.Them.Total==9,"Senor Pink battle replacement paid once");
        t=new();t.Us.Hand=[Boat];t.Us.Trash=["OP18-075"];t.Play("OP18-070");Return(t);t.Do("discard");t.Do("recover",a=>a.Amount==1);t.Do("recover",a=>a.Amount==1);
        Check(t.Us.Hand.Count==2 && t.Us.Trash.Count==0,"Tom recovers both stages including payment");
        t=new();t.Spawn(t.Us,Duck);t.Play(Boat);t.Do("effect");Add(t,0);Activate(t,t.Us.Stage!);t.Do("restSelf");
        t.Do("attachRested",a=>a.Target==t.Us.Leader.Uid);
        Check(!t.Moves.Any(a=>a.Target==t.Us.Leader.Uid),"one DON per Mini-Merry recipient");
        t.Do("attachRested",a=>a.Amount==1);
        Check(t.Us.Board.Single().Attached==1 && t.Us.Leader.Attached==1,"Mini-Merry assigns distinct DON");
        t=new();var mine=t.Spawn(t.Us,Duck);var rival=t.Spawn(t.Them,Nami);t.Play("OP18-051");t.Do("pay");t.Do("select",a=>a.Targets is {Length:2} ids && ids.Contains(mine.Uid) && ids.Contains(rival.Uid));
        Check(t.Us.Draw[0]==Duck && t.Them.Draw[0]==Nami,"bottom each side's target in its own deck");
        t=new();t.Play("OP18-046");t.Do("effect");t.Do("attachRested",a=>a.Target==t.Us.Leader.Uid && a.Amount==2);
        t.Do("attachRested",a=>a.Amount==2);
        Check(t.Us.Leader.Attached==2 && t.Us.Board.Single().Attached==2,"Mr.0 distributes two DON to each unit");
    }
}
