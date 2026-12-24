using Table=CardLab.StarterTwentyTests.Table;
using static CardLab.BlueTables;
namespace CardLab;

internal static class SixteenthBlueTests
{
    public static void Run(){
        const string Admiral="OP16-060",Kuzan="OP16-063",Prisoner="OP16-042";
        var t=new Table(Admiral);t.Us.Hand=[Kuzan,Kuzan,"OP16-073","OP16-065"];
        Activate(t,t.Us.Leader);t.Do("returnActive");t.Do("deploy",a=>a.Hand==0);
        Check(!t.Moves.Any(a=>a.Kind=="deploy" && a.Hand==0),"Sengoku cannot play two Kuzans");
        t.Do("deploy",a=>a.Hand==1);t.Do("deploy",a=>a.Hand==1);
        Check(t.Us.Board.Select(u=>u.Id).Distinct().Count()==3 && t.Us.Total==2,"Sengoku spends eight active DON for three different Admirals");
        t=new(Admiral);Attach(t,t.Us.Leader,3);Check(!t.Moves.Any(a=>a.Kind=="activate"),"Sengoku cannot pay with attached DON");
        t=new();t.Us.Draw=[Duck,Nami,Duck,Prisoner,Prisoner];t.Play("OP16-059");t.Do("pay");t.Do("effect");
        t.Do("playSeen",a=>a.Amount==1);t.Do("playSeen",a=>a.Amount==1);
        while(t.Moves.Any(a=>a.Kind=="bottom"))t.Do("bottom",a=>a.Amount==1);
        Check(t.Us.Board.Count==2 && t.Us.Draw.Count==3 && t.Us.Active==2,"play two from a single five-card window");
        t=new();t.Spawn(t.Them,Prisoner);t.Spawn(t.Them,Prisoner);Counter(t,"OP16-057");Pick(t,t.Them.Leader);
        Check(t.S.Fight!.Boost==4000,"two prisoner cards unlock counter");
        t=new();SetDon(t,0,7);t.Play("OP16-073");Add(t);Add(t);t.Do("end");Return(t,2);t.Do("readySelf");t.Do("effect");
        Check(t.Us.Board.Single().BlockerThrough>=t.S.Turn && t.Us.Total==7,"Borsalino keeps blocker through rival turn");
    }
}
