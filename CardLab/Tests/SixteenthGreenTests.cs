using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class SixteenthGreenTests
{
    static void Check(bool ok,string why){if(!ok)throw new InvalidOperationException("OP16- "+why);}
    static void Pick(Table t,Piece u)=>t.Do("select",m=>m.Target==u.Uid);
    public static void Run(){
        foreach(var id in SixteenthGreen.Ids){
            var definition=CardLibrary.Current.Value.Ready[id];Effects.CheckCard(definition);
            foreach(var a in definition.Abilities??[])Effects.Validate(definition,a);
        }
        var t=new Table();t.Us.Hand=["OP12-030","OP12-036"];t.Play("OP16-002");
        t.Do("reveal");t.Do("effect");Check(t.Us.Hand.Count==3,"only exact power 8000 is eligible");
        var card=t.Spawn(t.Us,"OP16-034");t.Spawn(t.Us,"OP16-034");t.Spawn(t.Us,"OP16-036");
        t.Do("attach",m=>m.Target==card.Uid);
        Check(t.Moves.Single(m=>m.Kind=="attack" && m.Source==card.Uid).Amount==4000,"same-name characters count once");
        t=new Table();card=t.Spawn(t.Us,"OP16-036");
        t.Do("attack",a=>a.Source==card.Uid);t.Do("effect");
        Check(card.TurnBase==5000 && card.ThroughBase==null,"Bon Kurei copies for this turn only");
    }
}
