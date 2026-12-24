using Table=CardLab.StarterTwentyTests.Table;
using static CardLab.DarkTests;
namespace CardLab;

internal static class EighteenthDarkTests
{
    public static void Run(){
        Validate(EighteenthDark.Ids);
        var t=new Table("OP03-076");t.Us.Hand.Add("OP18-115");t.Play("OP18-099");
        t.Do("addFaceLife",m=>m.Hand==0&&m.Amount==1);
        Check(t.Us.Life[0]=="OP18-115"&&t.Us.FaceUp!.Contains(0)&&View(t,1).GetProperty("other").GetProperty("knownLife").GetArrayLength()==1,"public CP bottom life");
        t=new Table("OP03-076");t.Us.Hand.AddRange(["OP18-105","OP18-110","ST01-003"]);var target=t.Spawn(t.Them,"ST01-003");
        Trigger(t,"OP18-105");Check(t.Moves.All(m=>m.Hand is -1 or 1),"Spandam cannot invoke himself");
        t.Do("reveal",m=>m.Hand==1);t.Do("effect");Select(t,target);
        Check(t.Us.Hand.Count==4&&t.Us.ShownHand!.Contains("OP18-110")&&!t.Them.Board.Contains(target),"trigger from revealed hand");
        t=new Table();var knight=t.Spawn(t.Us,"OP18-119");var dog=t.Spawn(t.Us,"OP18-085");Use(t,dog);t.Do("effect");t.Do("turnKeyword",m=>m.Amount==3);
        Check(knight.Unblockable&&t.Us.Hand.Single()=="OP18-085","return then keyword");
        var ready=CardLibrary.Current.Value.Ready;
        Check(ready.ContainsKey("OP18-079"),"Spandam leader");
        {
            t=new Table("OP18-079");t.Us.Hand.AddRange(["OP18-108","ST01-003"]);
            Use(t,t.Us.Leader);t.Do("discardCost");t.Do("heal",m=>m.Target==1);
            Check(t.Us.Leader.Rested&&t.Us.Rested==2&&t.Us.Life.Count==3&&t.Us.Hand.Single()=="ST01-003","leader payment");
            t=new Table("OP18-079");t.Spawn(t.Us,"OP18-098");t.Spawn(t.Them,"ST01-004");t.Us.Draw.AddRange(["OP18-098","OP18-104","OP18-106","OP18-111","OP18-112"]);
            t.Play("OP18-117");t.Do("payAllLife");t.Do("effect");t.Do("effect");
            Check(t.Us.Life.Count==0&&t.Us.Board.Count+t.Them.Board.Count==0,"Buster Call clears characters");
            Check(View(t,1).GetProperty("other").GetProperty("search").ValueKind==System.Text.Json.JsonValueKind.Null,"deck privacy");
            t.Do("deckPlay",m=>m.Label.Contains("废弃区")&&m.Label.Contains("OP18-098"));
            Check(!t.Moves.Any(m=>m.Label.Contains("OP18-098")),"no duplicate names across zones");
            foreach(string id in new[]{"OP18-104","OP18-106","OP18-111","OP18-112"})t.Do("deckPlay",m=>m.Label.Contains(id));
            Check(t.Us.Board.Count==5&&t.S.Look==null&&t.S.Phase=="main","deploy and shuffle");
        }
        t=new Table("OP18-079");t.Us.Hand.AddRange(["OP17-071","OP18-115"]);
        Trigger(t,"OP18-105");Check(!View(t,1).ToString().Contains("OP17-071"),"no hand candidates shown to rival");
        t.Do("reveal",m=>m.Hand==0);
        Check(t.Us.Hand.Single()=="OP18-115"&&t.Us.Board.Single().Id=="OP17-071"&&!t.Us.Trash.Contains("OP17-071"),"invoked Play Self moves the revealed hand copy");
        Check(t.Moves.Any(m=>m.Kind=="decline"),"hand trigger queues On Play");t.Do("decline");
        Check(t.S.Phase=="main"&&t.S.Actor==1,"return control after invoked trigger");
        t=new Table("OP18-079");var a=t.Spawn(t.Them,"ST01-003");Trigger(t,"OP18-109");
        t.Do("mode",m=>m.Amount==2);Select(t,a);Check(a.Rested,"CP rest branch");
        t=new Table("OP18-079");t.Us.Hand.AddRange(["OP18-110","OP17-071"]);t.Us.Draw[^1]="OP18-113";
        Trigger(t,"OP18-105");t.Do("reveal",m=>m.Hand==0);t.Do("effect");
        Check(View(t,1).ToString().Contains("OP18-110")&&!View(t,1).ToString().Contains("OP18-113")&&!View(t,-1).ToString().Contains("OP17-071"),"show only selected copy");
    }
}
