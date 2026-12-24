using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class FourteenthGreenTests
{
    static void Check(bool ok,string why){if(!ok)throw new InvalidOperationException("OP14- "+why);}
    static void Pick(Table t,Piece u)=>t.Do("select",m=>m.Target==u.Uid);
    public static void Run(){
        foreach(var id in FourteenthGreen.Ids){
            var card=CardLibrary.Current.Value.Ready[id];Effects.CheckCard(card);
            foreach(var a in card.Abilities??[])Effects.Validate(card,a);
        }
        var t=new Table();var law=t.Spawn(t.Them,"OP14-009");t.Them.Hand=["OP14-012","OP14-014"];
        t.Do("attack",m=>m.Source==1);t.Do("discardCost");t.Do("swapLeaderBase",m=>m.Target==law.Uid);
        Check(t.Them.Leader.CombatBase==10000 && law.CombatBase==5000,"swap base power only during battle");
        t.Do("pass");t.Do("resolve");Check(t.Them.Leader.CombatBase==null && law.CombatBase==null,"battle base expires");
        t=new Table();var u=t.Spawn(t.Us,"OP14-014");var target=t.Spawn(t.Them,"OP14-014",true);
        t.Play("OP14-037");t.Do("restCost",m=>m.Cost==1 && m.Targets?.Contains(u.Uid)==true);Pick(t,target);
        Check(t.Us.Leader.Rested && u.Rested && t.Us.Rested==2 && t.Them.Board.Count==0,"three-card mixed payment");
        t=new Table();var issho=t.Spawn(t.Us,"OP14-021");
        t.Them.Stage=new Piece(t.S.Next++,"ST01-017",1){Rested=true,Pool=t.Them.Don};
        t.Do("attack",m=>m.Source==issho.Uid);t.Do("takeLife");t.Do("freezeField",m=>m.Target==t.Them.Stage.Uid);
        Check(t.Them.Stage.Frozen,"freeze a rested stage");
    }
}
