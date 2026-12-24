using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class SeventeenthGreenTests
{
    static void Check(bool ok,string why){if(!ok)throw new InvalidOperationException("OP17- "+why);}
    static void Pick(Table t,Piece u)=>t.Do("select",m=>m.Target==u.Uid);
    public static void Run(){
        foreach(var id in SeventeenthGreen.Ids){
            var card=CardLibrary.Current.Value.Ready[id];Effects.CheckCard(card);
            foreach(var a in card.Abilities??[])Effects.Validate(card,a);
        }
        var t=new Table("OP17-039");var edward=t.Spawn(t.Us,"OP17-040");t.Us.Hand.Add("OP17-023");
        t.Do("attack",a=>a.Source==1);t.Do("discardCost",a=>a.Source==edward.Uid);t.Do("effect");
        Check(t.Us.Leader.CombatPower==3000 && edward.Reacted,"leader attacks with Edward");
        t=new Table();t.Them.Leader=new(2,"OP17-039",0){Pool=t.Them.Don};
        edward=t.Spawn(t.Them,"OP17-040");t.Them.Hand.Add("OP17-023");t.Do("attack",a=>a.Source==1);
        t.Do("discardCost");t.Do("effect");Check(t.Them.Leader.CombatPower==3000 && edward.Reacted,"leader attacked with Edward");
        t=new Table();var target=t.Spawn(t.Them,"OP17-023");t.Play("OP17-038");t.Do("restCost",m=>m.Cost==4);Pick(t,target);
        Check(target.Rested && t.Us.Rested==4,"exact four-card payment");
    }
}
