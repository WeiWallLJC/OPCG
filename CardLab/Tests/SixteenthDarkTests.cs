using Table=CardLab.StarterTwentyTests.Table;
using static CardLab.DarkTests;
namespace CardLab;

internal static class SixteenthDarkTests
{
    public static void Run(){
        Validate(SixteenthDark.Ids);
        var t=new Table("OP16-080");Trigger(t,"OP16-106");t.Do("effect");Select(t,t.Us.Leader);
        Check(t.Us.Leader.TurnBase==7000 && t.Us.Hand.Count==1,"Wolf sets base power");
        t=new Table();t.Us.Trash.Add("OP09-099");Trigger(t,"OP16-102");t.Do("effect");t.Do("fromTrash",m=>m.Amount>0);
        Check(t.Us.Stage?.Id=="OP09-099","Fullalead from trash");
        t=new Table();t.Us.Draw[^1]="OP16-119";t.Play("OP16-119");t.Do("effect");t.Do("search",m=>m.Amount==1);
        Check(t.Us.KnownToSelf!.Contains(2)&&t.Us.FaceUp?.Contains(2)!=true,"Teach private life");
        Check(View(t,1).GetProperty("other").GetProperty("knownLife").GetArrayLength()==0,"hidden from other side");
        t=new Table();t.Us.Trash.Add("OP16-117");Trigger(t,"OP16-117");t.Do("recover",m=>m.Amount==1);
        Check(t.Us.Hand.Single()=="OP16-117","recover older event");
        Table Hidden(int slot,bool known){
            var x=new Table();x.Us.Draw[^1]="OP14-080";x.Us.Draw[^2]="OP14-082";x.Us.Draw[^3]="OP14-084";
            x.Us.PublicTop=known;x.Us.RivalTop=!known;x.Play("OP16-119");x.Do("effect");x.Do("search",m=>m.Amount==slot);return x;
        }
        foreach(bool known in new[]{true,false}){
            var left=Hidden(1,known);var right=Hidden(2,known);
            Check(View(left,1).ToString()==View(right,1).ToString()&&View(left,-1).ToString()==View(right,-1).ToString(),"hidden top choice while ordering");
            Check(View(left,0).ToString()!=View(right,0).ToString(),"controller sees own choice");
            left.Do("bottom",m=>m.Amount==1);right.Do("bottom",m=>m.Amount==2);
            Check(View(left,1).ToString()==View(right,1).ToString()&&View(left,-1).ToString()==View(right,-1).ToString(),"hidden selection and bottom order after shuffle");
        }
        t=new Table();t.Them.Leader=new(2,"OP16-080",0){Pool=t.Them.Don};t.Them.Hand.AddRange(["OP16-119","ST01-003"]);
        var pirate=t.Spawn(t.Them,"OP16-103");var nonPirate=t.Spawn(t.Them,"ST01-003");
        t.Do("attack",m=>m.Source==1&&m.Target==2);Check(t.S.Actor==1,"Teach acts during opponent attack");
        t.Do("discardCost");Check(!t.Moves.Any(m=>m.Target==nonPirate.Uid),"no redirect to unrelated character");Select(t,pirate);
        Check(t.S.Fight?.To==pirate.Uid&&t.S.Actor==1&&t.S.Phase=="block"&&t.Them.Leader.Reacted,"one redirection and resume battle");
        t=new Table("OP16-080");t.S.Phase="trigger";t.S.RevealedToOwner="OP16-103";t.S.Direct=new(0,"main",null,0,false,null,null);
        t.Do("trigger");t.Do("unmet");Check(t.Us.Hand.Count==0&&t.Us.Trash.Contains("OP16-103"),"Van Augur can trigger but has no effect on own turn");
    }
}
