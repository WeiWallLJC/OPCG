using Table=CardLab.StarterTwentyTests.Table;
using static CardLab.DarkTests;
namespace CardLab;

internal static class SeventeenthDarkTests
{
    public static void Run(){
        Validate(SeventeenthDark.Ids);
        var t=new Table();var small=t.Spawn(t.Them,"ST01-003");var large=t.Spawn(t.Them,"ST01-005");var other=t.Spawn(t.Them,"ST01-004");
        t.Play("OP17-119");Check(!t.Moves.Any(m=>m.Targets?.Length>2 || m.Targets?.Contains(large.Uid)==true&&m.Targets.Contains(other.Uid)),"Loki total cost cap");
        t.Do("select",m=>m.Targets?.SequenceEqual([small.Uid,large.Uid])==true);Check(t.Them.Board.Single()==other,"Loki KO group");
        t=new Table("OP17-099");t.Us.Hand.AddRange(["ST01-003","ST01-004"]);t.Them.Hand.Add("ST01-005");
        t.Do("attack",m=>m.Source==1);t.Do("discardCost",m=>m.Hand==0);t.Do("effect");
        Check(t.S.Actor==1,"opponent decides");t.Do("randomLoss");Check(t.Them.Hand.Count==0&&t.Us.Hand.Count==1,"branch ends");
        t=new Table();t.Them.Hand.AddRange(["ST01-003","ST01-004","ST01-005"]);Trigger(t,"OP17-117");t.Do("effect");t.Do("chooseDiscard");
        for(int i=0;i<3;i++)t.Do("discard",m=>m.Hand==i);
        Check(t.Them.Hand.Count==0 && t.S.Phase=="main","discard instead of KO");
        t=new Table();t.Spawn(t.Us,"OP17-103");t.Play("OP17-112");t.Do("effect");t.Do("mode",m=>m.Amount==2);t.Do("oppTake",m=>m.Target!=0);
        Check(t.Us.Hand.Count==1&&t.Them.Life.Count==1,"Linlin draws before choice");
        int Power()=>View(t,0).GetProperty("me").GetProperty("board")[0].GetProperty("power").GetInt32();
        Check(Power()==8000,"trigger base 4000 to 8000 during own turn");t.S.Owner=t.S.Actor=1;Check(Power()==4000,"base aura expires");
        t=new Table();var zoro=t.Spawn(t.Them,"OP17-095");var fellow=t.Spawn(t.Them,"ST01-003");t.Them.Trash.AddRange(["ST01-003","ST01-004","ST01-005"]);
        t.Play("OP17-119");t.Do("select",m=>m.Targets?.SequenceEqual([zoro.Uid,fellow.Uid])==true);foreach(int i in new[]{3,1,2})t.Do("saveTrash",m=>m.Amount==i);
        Check(t.Them.Board.Contains(zoro)&&t.Them.Board.Contains(fellow)&&!zoro.Reacted&&t.Them.Trash.Count==0,"one payment protects both simultaneous removals");
        t=new Table("OP17-099");t.Us.Hand.AddRange(["ST01-003","OP18-082"]);t.Them.Hand.Add("OP14-082");
        t.Do("attack",m=>m.Source==1);t.Do("discardCost",m=>m.Hand==0);t.Do("effect");
        Check(t.S.Actor==1&&!View(t,1).ToString().Contains("OP18-082"),"opponent sees no hidden payer card");
        t.Do("allowHeal");Check(t.S.Actor==0,"effect owner chooses own discard");t.Do("discard");t.Do("heal",m=>m.Target==1);
        Check(t.Us.Hand.Count==0&&t.Us.Life.Count==3&&t.Them.Hand.Single()=="OP14-082"&&t.S.Actor==1&&t.S.Phase=="block","Linlin returns priority to defender");
        Table StartDiscard(){
            var z=new Table();z.Them.Hand.AddRange(["OP17-109","OP18-103","OP18-108","OP18-117"]);
            Trigger(z,"OP17-117");z.Do("effect");z.Do("chooseDiscard");return z;
        }
        var first=StartDiscard();var second=StartDiscard();
        first.Do("discard",m=>m.Hand==1);second.Do("discard",m=>m.Hand==3);
        Check(first.Them.Hand.Count==4&&View(first,0).ToString()==View(second,0).ToString()&&View(first,-1).ToString()==View(second,-1).ToString(),"no partial private discard leak");
        t=new Table();var target=t.Spawn(t.Them,"ST01-003");Trigger(t,"OP17-117");t.Do("effect");
        Check(t.S.Actor==1&&t.Moves.All(m=>m.Kind!="chooseDiscard"),"cannot underpay 3-card cost");
        t.Do("allowPenalty");Check(t.S.Actor==0,"trigger owner selects target");Select(t,target);
        Check(t.Them.Board.Count==0&&t.S.Phase=="main"&&t.S.Actor==1,"return after forced choice");
    }
}
