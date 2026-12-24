using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class ThirteenthGreenTests
{
    static void Check(bool ok,string why){if(!ok)throw new InvalidOperationException("OP13- "+why);}
    static void Pick(Table t,Piece u)=>t.Do("select",m=>m.Target==u.Uid);
    public static void Run(){
        foreach(var id in ThirteenthGreen.Ids){
            var card=CardLibrary.Current.Value.Ready[id];Effects.CheckCard(card);
            foreach(var a in card.Abilities??[])Effects.Validate(card,a);
        }
        var t=new Table();t.Them.Leader=new(2,"OP13-003",0){Pool=t.Them.Don};
        var don=t.Them.Don!;don.Move(t.S,1,"active","deck",don.Ids("active").Take(4).ToArray());
        t.Do("end");Check(t.Them.Total==8 && t.Them.Leader.Attached==1 && t.Them.Active==7,"Roger attaches one newly supplied DON");
        Check(t.Moves.Single(m=>m.Kind=="attack").Amount==6000,"Roger penalty below ten DON");
        t=new Table();t.Us.Hand.Add("OP12-016");t.Play("OP13-028");t.Do("select");t.Do("effect");
        Check(t.Us.Active==10 && !t.Moves.Any(m=>m.Kind=="play") && !t.Us.HandDeployLocked,
            "Shanks prevents paid use but not deployment by effect");
        t=new Table();var unit=t.Spawn(t.Us,"OP13-007");var foe=t.Spawn(t.Them,"OP13-024");
        t.Do("activate",m=>m.Source==unit.Uid);
        Check(!t.Moves.Any(m=>m.Kind=="attach" && m.Target==unit.Uid),"cannot pay using this character");
        t.Do("attach",m=>m.Target==1);Pick(t,foe);
        Check(t.Us.Leader.Attached==1 && t.Us.Trash.Contains(unit.Id) && foe.TurnPower==-3000,"compound attach-and-trash cost");
    }
}
