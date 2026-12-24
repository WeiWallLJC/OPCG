using Table=CardLab.StarterTwentyTests.Table;
using static CardLab.DarkTests;
namespace CardLab;

internal static class TenthDarkTests
{
    public static void Run(){
        Validate(TenthDark.Ids);
        var t=new Table("OP04-039");
        var enemy=t.Spawn(t.Them,"OP08-083");
        t.Play("OP10-081");t.Do("restCost");Select(t,enemy);
        t.Do("effect");Check(t.Us.Trash.Count==2 && t.Us.Leader.Rested && t.Them.Board.Count==0,"Usopp mills two");
        var dress=t.Spawn(t.Us,"OP10-088");
        Check(t.Moves.All(m=>m.Kind!="activate" || m.Source!=dress.Uid),"another Dressrosa character cannot replace leader or stage");
        t.Play("OP04-096");Use(t,dress);t.Do("restCost");t.Do("effect");t.Do("effect");
        Check(dress.Rested && t.Us.Stage!.Rested && t.Us.Trash.Count==4 && t.Us.Hand.Count==1,"Nami pays herself plus a Dressrosa stage");
        t=new Table();var luffy=t.Spawn(t.Them,"OP10-118");
        foreach(int remaining in new[]{1,0}){
            t.Play("OP08-117");t.Do("trashLifeCost");Select(t,luffy);
            Check(t.Them.Board.Count==remaining,"first opposing effect KO only");
        }
        t=new Table("OP10-099");
        var law=t.Spawn(t.Us,"OP10-119",true);
        t.Do("end");t.Do("showLife");Select(t,law);
        Check(!law.Rested && law.BlockerThrough>0 && t.Us.FaceUp!.Contains(1),"Kid readies eligible Supernova and gives blocker");
        t=new Table();var first=t.Spawn(t.Them,"OP08-099");first.TurnCost=-5;
        var other=t.Spawn(t.Them,"OP08-092");t.Play("OP10-098");
        Check(t.Moves.All(m=>m.Targets?.Length!=2),"Liberation uses printed costs for both targets");
        t=new Table("OP04-039");var chopper=t.Spawn(t.Us,"OP10-087");t.Them.Hand.AddRange(Enumerable.Repeat("ST01-003",4));
        Use(t,chopper);t.Do("restCost");t.Do("unmet");
        Check(t.S.Phase=="main"&&t.Us.Trash.Count==0&&t.Them.Hand.Count==4,"less than five cards prevents mill too");
    }
}
