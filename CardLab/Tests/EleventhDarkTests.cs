using Table=CardLab.StarterTwentyTests.Table;
using static CardLab.DarkTests;
namespace CardLab;

internal static class EleventhDarkTests
{
    public static void Run(){
        Validate(EleventhDark.Ids);
        var t=new Table();var foe=t.Spawn(t.Them,"OP08-099");
        t.Them.Draw.Add("OP08-092");t.Play("OP11-081");
        Check(!View(t,0).ToString().Contains("OP08-092"),"declaration before reveal");
        t.Do("declareCost",m=>m.Target==5);
        Check(t.Them.PublicTop && View(t,-1).ToString().Contains("OP08-092"),"declaration reveals top");
        Select(t,foe);
        Check(t.Them.Trash.Contains(foe.Id),"declared cost matches original");
        t=new Table();t.Us.Trash=["OP11-017"];t.Us.Hand=["ST01-003"];
        t.Play("OP11-092");t.Do("discardCost");t.Do("effect");t.Do("fromTrash",m=>m.Amount==1);
        Check(t.Us.Board.Count==2,"Helmeppo deploys a SWORD character");
        t.Do("end");t.Do("bottomSelf");Check(t.Us.Draw[0]=="OP11-017" && t.Us.Board.Count==1,"revived character returns at end");
        t=new Table();t.Them.Trash=["OP11-017","OP11-098","OP11-097","OP11-099"];
        t.Play("OP11-091");t.Do("effect");Check(t.Moves.Length==3,"Berry Good touches only Events");
        foreach(int n in new[]{2,1,3})t.Do("recycle",m=>m.Target==n);
        Check(t.Them.Trash.Single()=="OP11-017" && t.Them.Draw[2]=="OP11-097","rival controls order");
        t=new Table();var bege=t.Spawn(t.Them,"OP11-101");foe=t.Spawn(t.Them,"OP10-107");
        t.Play("OP08-117");t.Do("trashLifeCost");Select(t,foe);t.Do("saveToLife");
        Check(t.Them.Life.Last()==foe.Id && t.Them.FaceUp!.Contains(2) && bege.Reacted,"Bege redirects an opposing removal");
        if(CardLibrary.Current.Value.Ready.ContainsKey("OP11-022")){
            t=new Table("OP11-022");var guard=t.Spawn(t.Us,"OP11-107",true);t.Us.FaceUp=[1];
            Use(t,guard);t.Do("flipDown");t.Do("effect");t.Do("end");t.Do("readySelf");
            Check(!guard.Rested,"Neptunian delayed ready");
        }
        t=new Table();var camie=t.Spawn(t.Us,"OP11-102");
        Counter(t,"OP09-097");Select(t,t.Us.Leader);t.Do("effect");
        Check(camie.Reacted && t.Them.Life.Count==1 && t.Us.Life.Count==1,"Camie sees opponent event once");
        Table Ordered(int i,int j){
            var x=new Table();x.Them.Trash.AddRange(["OP18-115","ST01-003","OP17-117","OP16-117"]);x.Play("OP11-091");x.Do("effect");
            Check(x.S.Actor==1 && !x.Moves.Any(m=>m.Target==1),"target owner chooses only event cards");
            foreach(int k in new[]{i,j,3})x.Do("recycle",m=>m.Target==k);return x;
        }
        var a=Ordered(0,2);var b=Ordered(2,0);
        Check(a.Them.Draw[2]!=b.Them.Draw[2]&&View(a,0).ToString()==View(b,0).ToString()&&View(a,-1).ToString()==View(b,-1).ToString(),"not even recycle events disclose bottom order");
        t=new Table();camie=t.Spawn(t.Us,"OP11-102");t.Them.Leader=new(2,"OP05-098",0){Pool=t.Them.Don};
        t.Them.Life=["OP06-115"];t.Them.Hand=["ST01-003","ST01-004"];
        t.Do("attack",m=>m.Source==1);t.Do("pass");t.Do("resolve");t.Do("trigger");
        t.Do("heal",m=>m.Target==1);t.Do("discard",m=>m.Hand==0);
        Check(t.S.Actor==0&&t.Them.Life.Count==1,"Camie after trigger before Enel");
        t.Do("unmet");Check(t.S.Actor==1,"Enel resolves after Camie");
        t.Do("effect");t.Do("discard");Check(t.Them.Life.Count==2&&t.Us.Life.Count==2&&t.S.Phase=="main","damage window resumes after both sides");
        t=new Table();camie=t.Spawn(t.Us,"OP11-102");t.Them.Life=["ST01-003","OP05-115"];
        t.Them.Hand=["ST01-003","ST01-004"];
        t.Do("attack",m=>m.Source==1);t.Do("pass");t.Do("resolve");t.Do("trigger");t.Do("discardCost");t.Do("heal",m=>m.Target==1);
        t.Do("effect");Check(t.Us.Life.Count==1&&t.Them.Life.Count==1&&camie.Reacted,"Camie uses post-heal life count");
    }
}
