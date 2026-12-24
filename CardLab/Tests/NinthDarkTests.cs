using Table=CardLab.StarterTwentyTests.Table;
using static CardLab.DarkTests;
namespace CardLab;

internal static class NinthDarkTests
{
    public static void Run(){
        Validate(NinthDark.Ids);
        var t=new Table("OP09-081");t.Play("OP09-093");var teach=t.Us.Board.Single();
        var rival=t.Spawn(t.Them,"OP08-099");Use(t,teach);Select(t,t.Them.Leader);Select(t,rival);
        Check(t.Them.Leader.Silenced && rival.Silenced,"Teach silences both");
        t.Do("end");Check(!t.Them.Leader.Silenced && rival.Silenced && t.Moves.All(m=>m.Source!=rival.Uid||m.Kind!="attack"),"Teach's durations differ");
        t.Do("end");Check(!rival.Silenced && t.Moves.All(m=>m.Source!=teach.Uid||m.Kind!="activate"),"entry turn only");
        t=new Table("OP09-081");
        var devon=t.Spawn(t.Us,"OP09-084");Use(t,devon);
        Check(t.Moves.Length==3,"Devon keyword menu");
        t.Do("keyword",m=>m.Target==(int)Keyword.Blocker);t.Do("end");
        t.Do("attack",m=>m.Source==2);t.Do("block",m=>m.Source==devon.Uid);t.Do("resolve");t.Do("end");
        Check(devon.TimedKeywords==Keyword.None,"Devon expires after rival turn");
        t=new Table();rival=t.Spawn(t.Them,"OP08-083");t.Them.Hand=["OP08-099"];
        t.Play("OP09-101");t.Do("noLife");
        Check(t.S.Phase=="main" && t.Them.Hand.Count==1,"Kuzan must pay");
        t.Play("OP09-101");t.Do("addBottom",m=>m.Target==rival.Uid);t.Do("effect");t.Do("discard");
        Check(t.Them.Life[0]==rival.Id && t.Them.FaceUp!.Contains(0) && t.Them.Hand.Count==0,"Kuzan places then forces discard");
        t=new Table();t.Them.Hand=["OP08-099","OP08-078","OP08-090"];
        var small=t.Spawn(t.Us,"OP09-092");Use(t,small);t.Do("restSelf");t.Do("effect");t.Do("discard",m=>m.Hand==0);
        Check(t.Us.Hand.Count==1,"hand deficit measured before drawing");
        t=new Table();t.Them.Life.AddRange(["OP08-099","OP08-099"]);
        t.S.Owner=1;t.S.Phase="trigger";t.S.RevealedToOwner="OP09-114";
        Check(t.Moves.All(m=>m.Kind!="trigger"),"combined life exceeds five");
        t.Them.Life.RemoveAt(0);t.Do("trigger");t.Do("select");
        Check(t.Us.Board.Single().Id=="OP09-114","Lindbergh life gate");
        t=new Table("OP09-081");rival=t.Spawn(t.Them,"OP08-084");t.Play("OP09-098");Select(t,rival);
        Check(rival.Silenced && t.Them.Board.Contains(rival),"Black Hole does not KO above four");
        t=new Table();Counter(t,"OP09-097");Select(t,t.Us.Leader);
        Check(t.Us.Leader.Silenced && t.Us.Leader.TurnPower==-4000,"Black Vortex shares target");
    }
}
