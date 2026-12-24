using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class EighteenthGreenTests
{
    static void Check(bool ok,string why){if(!ok)throw new InvalidOperationException("OP18- "+why);}
    static void Pick(Table t,Piece u)=>t.Do("select",m=>m.Target==u.Uid);
    public static void Run(){
        foreach(var id in EighteenthGreen.Ids){
            var card=CardLibrary.Current.Value.Ready[id];Effects.CheckCard(card);
            foreach(var a in card.Abilities??[])Effects.Validate(card,a);
        }
        var t=new Table("OP18-001");t.Play("OP18-004");var karoo=t.Us.Board.Single();
        Check(t.Moves.Single(m=>m.Kind=="attack" && m.Source==karoo.Uid).Amount==5000,"Animal and Alabasta gain Rush and power");
        t.Do("attach",a=>a.Target==karoo.Uid);t.Do("attach",a=>a.Target==karoo.Uid);
        t.Spawn(t.Them,"OP18-024");t.Do("attack",a=>a.Source==karoo.Uid);
        Check(!t.Moves.Any(m=>m.Kind=="block"),"Karoo cannot be blocked at 7000 power");
        t=new Table("OP18-022");for(int i=0;i<3;i++)t.Do("attach",a=>a.Target==1);
        t.Do("attack",m=>m.Source==1);t.Do("readySelf");
        Check(!t.Us.Leader.Rested && t.Us.Leader.Frozen && t.Us.Leader.Reacted,"second attack trades next refresh");
        t=new Table();t.Them.Leader=new(2,"OP18-021",0){Pool=t.Them.Don};t.Them.Hand.Add("ST01-017");
        t.Do("attack",m=>m.Source==1);t.Do("pass");t.Do("counter");
        Check(t.S.Fight?.Boost==3000,"Franky stage counter");
        t=new Table("OP18-022");var chimney=t.Spawn(t.Us,"OP18-028");var gonbe=t.Spawn(t.Us,"OP18-025");
        t.Us.Leader.Rested=true;t.Do("activate",a=>a.Source==chimney.Uid);t.Do("restCost");Pick(t,t.Us.Leader);
        Check(chimney.Rested && gonbe.Rested && !t.Us.Leader.Rested,"Chimney must rest herself and Gonbe together");
        t=new Table("OP18-001");t.Play("ST01-003");
        Check(t.Moves.Any(a=>a.Kind=="attack" && a.Source==t.Us.Board.Single().Uid && a.Amount==4000),
            "Karoo grants rush even without printed rush on the other card");
        t=new Table();t.Them.Leader=new(2,"OP04-001",0){Pool=t.Them.Don};
        t.Them.Hand=["OP18-020"];var bystander=t.Spawn(t.Us,"ST01-003");
        t.Do("attack",a=>a.Source==1);t.Do("pass");t.Do("counterEvent");t.Do("takeAllLife");t.Do("select");
        Check(t.Them.Life.Count==0 && t.Them.Hand.Count==2 && t.Us.Leader.TurnPower==-5000 && bystander.TurnPower==-5000,
            "Vivi takes all life then weakens both leader and characters");
    }
}
