using Table=CardLab.StarterTwentyTests.Table;
using static CardLab.DarkTests;
namespace CardLab;

internal static class ThirteenthDarkTests
{
    public static void Run(){
        Validate(ThirteenthDark.Ids);
        var t=new Table();var elder=t.Spawn(t.Us,"OP13-084");
        t.Spawn(t.Us,"OP13-080");t.Us.Trash=Enumerable.Repeat("ST01-003",10).ToList();
        var board=View(t,0).GetProperty("me").GetProperty("board");
        Check(board[0].GetProperty("power").GetInt32()==7000 && board[1].GetProperty("power").GetInt32()==7000,"Ju Peter sets base at ten");
        t.Us.Trash.RemoveAt(0);
        Check(View(t,0).GetProperty("me").GetProperty("board")[0].GetProperty("power").GetInt32()==5000,"base aura is live");
        t=new Table();t.Us.Trash=["OP05-097","OP13-099"];t.Play("OP13-092");
        Check(t.Moves.Count(m=>m.Amount>0)==1,"revive only cost one Mary Geoise stage");
        t.Do("fromTrash",m=>m.Amount==1);Check(t.Us.Stage?.Id=="OP05-097","revival to stage slot");
        t=new Table("OP13-100");t.Play("OP13-106");t.Do("attachRested",m=>m.Amount==1 && m.Target==1);
        Check(t.Us.Leader.Reacted && t.Us.Leader.Attached+t.Us.Board.Single().Attached==1,"leader notices a character with Trigger");
        if(CardLibrary.Current.Value.Ready.ContainsKey("OP13-079")){
            t=new Table("OP13-079");var group=t.Spawn(t.Us,"OP13-082");
            t.Spawn(t.Us,"OP13-080");t.Us.Trash=["OP13-080","OP13-084"];t.Us.Hand=["OP13-091"];
            Use(t,group);t.Do("discardCost");t.Do("effect");t.Do("fromTrash",m=>m.Amount==1);
            Check(t.Moves.Count(m=>m.Amount>0)==2,"Elders group enforces distinct names across the discarded board");
            t.Do("fromTrash",m=>m.Amount==0);Check(t.Us.Board.Single().Id=="OP13-080","stopping cancels remaining deployments");
        }
    }
}
