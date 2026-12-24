using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class NinthGreenTests
{
    static void Check(bool ok,string why){if(!ok)throw new InvalidOperationException("OP09- "+why);}
    static void Pick(Table t,Piece u)=>t.Do("select",m=>m.Target==u.Uid);
    public static void Run(){
        foreach(var id in NinthGreen.Ids){
            var card=CardLibrary.Current.Value.Ready[id];Effects.CheckCard(card);
            foreach(var a in card.Abilities??[])Effects.Validate(card,a);
        }
        var t=new Table("OP09-001");
        t.Us.Hand.Add("OP09-012");t.Play("OP09-010");t.Do("deploy",a=>a.Hand==0);
        Check(t.Us.Board.Count==2,"Bonk Punch plays Monster");
        var enemy=t.Spawn(t.Them,"OP09-010");
        t.Play("OP09-019");Pick(t,enemy);
        Check(enemy.TurnPower==-3000 && t.Us.Hand.Count==0,"enemy power is evaluated after reduction");
        t=new Table("OP09-022");
        t.Play("OP09-025");Check(t.Us.Board.Single().Rested,"Lim paid play");
        t.Us.Hand.Add("OP09-025");t.Do("activate",a=>a.Source==1);t.Do("addDon",a=>a.Amount==0);t.Do("deploy",a=>a.Hand==0);
        Check(t.Us.Board.Count==2 && t.Us.Board.All(u=>u.Rested),"Lim effect play");
    }
}
