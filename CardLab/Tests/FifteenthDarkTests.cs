using Table=CardLab.StarterTwentyTests.Table;
using static CardLab.DarkTests;
namespace CardLab;

internal static class FifteenthDarkTests
{
    public static void Run(){
        Validate(FifteenthDark.Ids);
        var t=new Table();t.Spawn(t.Us,"OP15-092");
        int Power()=>View(t,0).GetProperty("me").GetProperty("board")[0].GetProperty("power").GetInt32();
        int Leader()=>View(t,0).GetProperty("me").GetProperty("leader").GetProperty("power").GetInt32();
        Check(Power()==7000,"base before 10");t.Us.Trash.AddRange(Enumerable.Repeat("ST01-003",10));
        Check(Power()==9000,"10 trash");t.Us.Trash.AddRange(Enumerable.Repeat("ST01-003",10));
        Check(Leader()==5000,"20 own turn");t.S.Owner=t.S.Actor=1;Check(Leader()==7000,"20 opponent turn");
        t.Us.Trash.AddRange(Enumerable.Repeat("ST01-003",10));Check(Power()==10000,"30 trash");
        t=new Table();t.Spawn(t.Us,"OP15-080");t.Spawn(t.Us,"OP14-104");Check(Power()==7000,"Oars powered");
        t.Spawn(t.Us,"OP15-080");Check(Power()==0,"duplicate Oars disabled");
        t=new Table();t.Us.Trash.Add("ST01-004");t.Play("OP15-086");t.Do("fromTrash",m=>m.Amount>0);
        Check(t.Us.Board.Last().Rush,"Nami rush");
        t=new Table();var target=t.Spawn(t.Them,"ST01-003");t.Play("OP15-100");t.Do("takeLife");Select(t,target);
        Check(t.Us.Board.Count==0 && t.Us.Life.Count==1 && t.Them.Board.Count==0,"payment removes user and takes life");
        t=new Table();t.Them.Leader=new(2,"OP15-098",0){Pool=t.Them.Don};var ally=t.Spawn(t.Them,"OP15-114",true);
        var fighter=t.Spawn(t.Us,"OP14-104");t.Do("attack",m=>m.Source==fighter.Uid&&m.Target==ally.Uid);
        t.Do("pass");t.Do("resolve");t.Do("saveAllyByLife");Check(t.Them.Board.Contains(ally)&&t.Them.Life.Count==1&&!t.Them.Leader.Reacted,"Sky life save repeatable");
        t=new Table();var oars=t.Spawn(t.Them,"OP15-080",true);t.Them.Trash.AddRange(["OP15-080","OP14-082"]);
        t.Do("attack",m=>m.Source==1&&m.Target==oars.Uid);t.Do("pass");t.Do("resolve");
        foreach(int slot in new[]{1,2,3})t.Do("orderTrash",m=>m.Amount==slot);
        Check(t.Them.Board.Count==0&&t.Them.Trash.Count==0&&t.S.Phase=="main","Oars may bottom itself and then cannot play");
    }
}
