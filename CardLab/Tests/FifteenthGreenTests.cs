using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class FifteenthGreenTests
{
    static void Check(bool ok,string why){if(!ok)throw new InvalidOperationException("OP15- "+why);}
    static void Pick(Table t,Piece u)=>t.Do("select",m=>m.Target==u.Uid);
    public static void Run(){
        foreach(var id in FifteenthGreen.Ids){
            var card=CardLibrary.Current.Value.Ready[id];Effects.CheckCard(card);
            foreach(var a in card.Abilities??[])Effects.Validate(card,a);
        }
        var t=new Table();var target=t.Spawn(t.Them,"OP15-017");
        var rival=t.Them.Don!;int[] ids=rival.Ids("active").Take(4).ToArray();
        rival.Move(t.S,1,"active","rested",ids);t.Play("OP15-008");t.Do("giveDon",a=>a.Amount==3,don:[ids[3],ids[0],ids[2]]);
        t.Do("effect");t.Do("activate",a=>a.Source==t.Us.Board.Single().Uid);t.Do("effect");
        Check(target.Attached==3 && target.TurnPower==-3000 && rival.Ids("rested").SequenceEqual([ids[1]]),"identity and owner preserved");
        t=new Table("OP15-022");t.Us.Draw.RemoveAt(0);var ally=t.Spawn(t.Us,"OP15-024",true);
        t.Do("activate",a=>a.Source==1);t.Do("effect");Pick(t,ally);
        Check(!ally.Rested && t.S.Winner<0 && t.Us.DeckOutPending,"Brook can act with an empty deck");
        t.Do("end");Check(t.S.Winner==1 && t.S.Reason=="deckOut","Brook loses at end of turn");
        t=new Table("OP15-002");Check(!t.Moves.Any(a=>a.Kind=="activate"),"Lucy needs a cost 3+ event");
        t.Play("OP15-019");t.Do("effect");t.Do("effect");t.Do("activate");t.Do("effect");
        Check(t.Us.Hand.Count==2,"Lucy records original event cost");
        t=new Table();var arlong=t.Spawn(t.Us,"OP15-023");target=t.Spawn(t.Them,"ST01-003");
        rival=t.Them.Don!;int cost=rival.Ids("active").First();rival.Move(t.S,1,"active","rested",[cost]);
        t.Do("activate",m=>m.Source==arlong.Uid);t.Do("giveDon",a=>a.Target==target.Uid);
        int own=t.Us.Don!.Ids("active").Last();t.Do("giveDon",m=>m.Target==1,don:[own]);
        Check(rival.Ids("attached",target.Uid).Single()==cost && t.Us.Don.Ids("attached",1).Single()==own,
            "Arlong may attach from either side but never transfers the owner");
    }
}
