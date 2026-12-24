using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class TenthGreenTests
{
    static void Check(bool ok,string why){if(!ok)throw new InvalidOperationException("OP10- "+why);}
    static void Pick(Table t,Piece u)=>t.Do("select",m=>m.Target==u.Uid);
    public static void Run(){
        foreach(var id in TenthGreen.Ids){
            var card=CardLibrary.Current.Value.Ready[id];Effects.CheckCard(card);
            foreach(var a in card.Abilities??[])Effects.Validate(card,a);
        }
        foreach(var first in new[]{0,1}){
            var t=new Table();
            var src=t.Spawn(t.Us,"OP10-026");t.Us.Trash.Add("OP10-027");t.Us.Hand.Add("OP01-040");
            t.Do("activate",a=>a.Source==src.Uid);t.Do("returnPair",a=>a.Targets![0]==first);t.Do("deploy",a=>a.Hand==0);
            Check(t.Us.Board.Single().Id=="OP01-040" && t.Us.Trash.Count==0 && t.Us.Draw[first]=="OP10-027" &&
                t.Us.Draw[1-first]=="OP10-026" && t.Us.KnownBottom==2,"Kin'emon chooses bottom order");
        }
        var u=new Table();var kin=u.Spawn(u.Us,"OP10-027");u.Us.Trash.AddRange(["OP10-026","OP10-027"]);
        u.Do("activate",m=>m.Source==kin.Uid);Check(u.Moves.Count(m=>m.Kind=="returnPair")==2,"exact Kin'emon power");
        u.Do("decline");Check(u.Us.Board.Contains(kin) && u.Us.Trash.Count==2,"declining pays neither card");
        var law=new Table("OP10-022");law.Do("attach",a=>a.Target==1);
        var small=law.Spawn(law.Us,"OP10-026");law.Spawn(law.Us,"OP10-027");
        Check(!law.Moves.Any(m=>m.Kind=="activate" && m.Source==1),"need total cost 5");
        law.Spawn(law.Us,"OP10-037");law.Us.Life[^1]="OP01-025";
        law.Do("activate",a=>a.Source==1);law.Do("returnCost",a=>a.Target==small.Uid);
        Check(law.Us.KnownLife?.Contains(1)==true,"life reveal after payment");
        law.Do("playLife");Check(law.Us.Life.Count==1 && law.Us.Board.Any(x=>x.Id=="OP01-025"),"Law plays from life");
        var v=new Table();var smoker=v.Spawn(v.Us,"OP10-030");v.Play("OP10-027");v.Do("activate",a=>a.Source==smoker.Uid);
        v.Do("select",a=>a.Amount==1);v.Do("effect");Check(v.Us.CharacterReadyDonLocked && v.Us.Rested==1,"Smoker ready once");
        v.Do("activate",a=>a.Source==smoker.Uid);v.Do("select");v.Do("effect");Check(v.Us.Rested==1,"Smoker restricts character effects");
    }
}
