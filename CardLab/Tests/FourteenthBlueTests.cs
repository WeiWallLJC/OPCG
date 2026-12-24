using Table=CardLab.StarterTwentyTests.Table;
using static CardLab.BlueTables;
namespace CardLab;

internal static class FourteenthBlueTests
{
    public static void Run(){
        var t=new Table("OP14-060");var victim=t.Spawn(t.Them,Duck);t.Play("OP14-069");Return(t,3);t.Do("mode",a=>a.Amount==2);Pick(t,victim);
        Check(victim.NoRestThrough>t.S.Turn,"Doflamingo non-KO branch");
        t=new();var protector=t.Spawn(t.Them,"OP14-061");var target=t.Spawn(t.Them,"OP14-063");
        t.Play("ST03-015");Pick(t,target);t.Do("saveReturnDon");
        Check(protector.Reacted && t.Them.Board.Contains(target) && t.Them.Total==9,"Vergo protects allied family");
        t.Play("ST03-015");Pick(t,target);
        Check(!t.Them.Board.Contains(target),"one protection per turn");
        t=new();Enemy(t,"OP14-060");target=t.Spawn(t.Them,"OP14-063");var other=t.Spawn(t.Them,Duck);
        Attack(t);Return(t);Check(!t.Moves.Any(a=>a.Target==other.Uid),"redirect excludes non-family");Pick(t,target);
        Check(t.S.Fight!.To==target.Uid,"redirect to family character");
        t=new();var buffalo=t.Spawn(t.Them,"OP14-070");SetDon(t,0,9);Attach(t,t.Us.Leader);t.Play("OP13-066");Pick(t,buffalo);t.Do("effect");
        Return(t);t.Do("readySelf");Check(!buffalo.Rested && t.Them.Total==9,"Buffalo reacts specifically to rival character rest");
        t=new();Enemy(t,"OP14-060");t.Them.Hand=["OP14-078"];Attack(t);t.Do("decline");t.Do("pass");t.Do("counterEvent");Return(t);Pick(t,t.Them.Leader);
        Check(t.Them.Leader.TurnPower==2000 && t.S.Fight!.Boost==2000,"Bullet String battle and turn bonuses");
        t=new("OP14-079");target=t.Spawn(t.Them,Duck);t.Play("ST03-015");Pick(t,target);
        Check(t.Them.Board.Contains(target),"Crocodile prevents own bounce of rival");
        t=new("OP14-079");target=t.Spawn(t.Them,Duck);t.Spawn(t.Us,"OP12-069");
        Activate(t,t.Us.Leader);t.Do("koCost");Pick(t,target);t.Do("effect");
        Check(t.Us.Board.Count==0 && t.Us.Trash.Count==3 && target.TurnCost==-10,"Crocodile pays an allied KO and mills two");
        t=new();Enemy(t,"OP14-041");t.Do("end");Attach(t,t.Them.Leader);t.Do("end");
        var kuja=t.Spawn(t.Them,"OP01-078",true);KO(t,kuja,1);t.Do("oppTake");
        Check(t.Us.Life.Count==1,"Hancock punishes loss of a matching character");
    }
}
