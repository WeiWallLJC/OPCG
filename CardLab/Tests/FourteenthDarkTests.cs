using Table=CardLab.StarterTwentyTests.Table;
using static CardLab.DarkTests;
namespace CardLab;

internal static class FourteenthDarkTests
{
    static void DoubleAttackAfterLifeCost()
    {
        foreach(bool extra in new[]{false,true}){
            var t=new Table();
            t.Them.Life=extra?["ST01-003","ST01-004","OP14-104"]:["ST01-004","OP14-104"];
            t.Them.Trash.Add("OP11-106");
            t.Us.Leader.DoubleAttack=true;
            t.Do("attack",m=>m.Source==1 && m.Target==2);
            t.Do("pass");t.Do("resolve");
            Check(t.S.Damage==1 && t.S.RevealedToOwner=="OP14-104","Moria triggers on the first life");
            t.Do("trigger");t.Do("fromTrash",m=>m.Amount==1);
            t.Do("takeLife",m=>m.Target==1);t.Do("select",m=>m.Target<0);
            Check(t.Them.Hand.SequenceEqual(["ST01-004"]),"Zeus actually paid life");
            if(extra){
                Check(t.S.Phase=="trigger" && t.S.RevealedToOwner=="ST01-003","second damage still applies when life remains");
                t.Do("take");
            }
            Check(t.Them.Life.Count==0 && t.S.Winner<0 && t.S.Damage==0 && t.S.Phase=="main"
                  && t.S.Actor==0 && t.S.RevealedToOwner==null,"finish double attack without rechecking lethal");
            var next=t.Spawn(t.Us,"ST01-012");
            next.TurnPower=10000;
            t.Do("attack",m=>m.Source==next.Uid && m.Target==2);
            t.Do("pass");t.Do("resolve");
            Check(t.S.Winner==0 && t.S.Reason=="damage","a new hit at zero life still wins");
        }
    }

    public static void Run(){
        Validate(FourteenthDark.Ids);
        DoubleAttackAfterLifeCost();
        var t=new Table();t.Us.Trash.Add("OP14-082");Trigger(t,"OP14-082");
        Check(!t.Moves.Any(m=>m.Amount==2),"cannot select triggering copy");
        t.Do("fromTrash",m=>m.Amount==1);Check(t.Us.Board.Single().Rested,"revive rested");
        t=new Table();t.Us.Hand.Add("OP14-082");t.Us.Trash.Add("OP14-109");t.Play("OP14-104");
        t.Do("mode",m=>m.Amount==2);
        Check(t.Moves.All(m=>m.Hand<0),"life only from trash");t.Do("addFaceLife",m=>m.Amount==1);
        Check(t.Us.Life[^1]=="OP14-109","Moria moves to life");
        t=new Table("OP14-080");t.Us.Hand.AddRange(["ST01-003","ST01-004","ST01-005","ST01-006"]);
        t.Do("attack",m=>m.Source==1 && m.Target==2);
        Check(t.Moves.Count(m=>m.Kind=="discardCost")==4,"all discard trios");
        t.Do("discardCost",m=>m.Targets!.SequenceEqual([0,2,3]));t.Do("heal",m=>m.Target==1);
        Check(t.Us.Hand.Single()=="ST01-004" && t.Us.Life.Count==3,"Gecko Moria heal");
        t=new Table();var rival=t.Spawn(t.Them,"OP14-092",true);var heavy=t.Spawn(t.Us,"OP14-120");
        t.Them.Trash.AddRange(["ST01-003","ST01-004","ST01-005"]);
        t.Do("attack",m=>m.Source==heavy.Uid && m.Target==rival.Uid);t.Do("pass");t.Do("resolve");
        foreach(int index in new[]{2,1,3})t.Do("saveTrash",m=>m.Amount==index);
        Check(t.Them.Board.Contains(rival)&&t.Them.Trash.Count==0&&rival.Reacted,"Mr 3 once per turn");
        t=new Table();var defender=t.Spawn(t.Them,"OP14-115",true);
        t.Do("attack",m=>m.Source==1 && m.Target==defender.Uid);t.Do("pass");t.Do("resolve");
        t.Do("heal",m=>m.Target==1);t.Do("effect");Check(t.S.Phase=="trigger"&&t.S.Actor==1&&t.S.RevealedToOwner=="ST01-012","self damage resolves top life");
        t.Do("take");Check(t.S.Phase=="main"&&t.Them.Hand.Single()=="ST01-012","resume after damage");
        t=new Table();t.Play("OP14-105");t.Us.Hand.AddRange(["OP14-105","OP14-103","OP14-115","OP14-082"]);
        Use(t,t.Us.Board.Single());t.Do("reveal");t.Do("attachRested",m=>m.Target==1);
        Check(!t.Moves.Any(m=>m.Target==1)&&t.Us.Leader.Attached==1,"single DON per recipient");
    }
}
