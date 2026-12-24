using Table=CardLab.StarterTwentyTests.Table;
using static CardLab.BlueTables;
namespace CardLab;

internal static class FifteenthBlueTests
{
    public static void Run(){
        const string Enel="OP15-058";
        var s=new State{Phase="mulligan"};var game=new Referee(CardLibrary.Current.Value.Ready,s);
        game.Start([new(Enel,Enumerable.Repeat(Duck,50).ToArray()),new(Crew,Enumerable.Repeat(Duck,50).ToArray())],0);
        void Apply(string kind,int? n=null)=>game.Apply(game.Legal().Single(x=>x.Kind==kind && (n==null || x.Amount==n)));
        Apply("keep");Apply("keep");
        var p=s.Sides[0];Check(p.Don!.Cards.Length==6 && s.Sides[1].Don!.Cards.Length==10 && !game.Legal().Any(a=>a.Kind=="activate"),"separate six and ten DON rules, no first turn use");
        Apply("end");Apply("end");
        var duck=new Piece(s.Next++,Duck,1){Pool=p.Don};p.Board.Add(duck);
        Apply("activate");Apply("addDon",1);Apply("addDon",2);Apply("attachRested",2);p.Don.Audit(0,p);
        Check(p.Total==6 && duck.Attached==2 && p.Don.Count("deck")==0 && p.Copy().TurnsTaken==2,"Enel caps ramp at six physical DON");
        Apply("end");Apply("end");Apply("activate");Apply("addDon",0);Apply("addDon",0);Apply("attachRested",0);
        Check(p.Total==6,"no phantom DON after refresh");
        var t=new Table();var amazon=t.Spawn(t.Them,"OP15-059");Attack(t);t.Do("restSelf");t.Do("effect");t.Do("returnActive");
        Check(amazon.Rested && t.Us.Total==9 && t.Us.Leader.TurnPower==0,"Amazon opponent returns one specific active DON");
        t=new();t.Spawn(t.Them,"OP15-059");Attack(t);t.Do("restSelf");t.Do("effect");t.Do("refuse");Pick(t,t.Us.Leader);
        Check(t.Us.Total==10 && t.Us.Leader.TurnPower==-2000,"Amazon applies penalty after refusal");
        t=new();var leo=t.Spawn(t.Them,"OP15-052");var victim=t.Spawn(t.Them,Duck);t.Play("ST03-015");Pick(t,victim);t.Do("saveAllyBottom",m=>m.Target==leo.Uid);
        Check(t.Them.Board.Contains(victim) && t.Them.Draw[0]==leo.Id,"Leo may pay with itself");
        t=new(Enel);t.Play("OP15-074");Return(t);t.Do("effect");Pick(t,null);
        Check(t.Us.Hand.Count==1 && t.Us.Total==9,"Enel event draw");
        t=new();var shura=t.Spawn(t.Us,"OP15-067");t.Spawn(t.Us,"OP15-070");t.Spawn(t.Them,"ST01-006");
        Attack(t,shura);Check(!t.Moves.Any(a=>a.Kind=="block"),"Fuza makes Shura unblockable");
    }
}
