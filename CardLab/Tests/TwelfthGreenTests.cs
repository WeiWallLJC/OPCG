using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class TwelfthGreenTests
{
    static void Check(bool ok,string why){if(!ok)throw new InvalidOperationException("OP12- "+why);}
    static void Pick(Table t,Piece u)=>t.Do("select",m=>m.Target==u.Uid);
    public static void Run(){
        foreach(var id in TwelfthGreen.Ids){
            var card=CardLibrary.Current.Value.Ready[id];Effects.CheckCard(card);
            foreach(var a in card.Abilities??[])Effects.Validate(card,a);
        }
        var t=new Table("OP12-001");
        t.Us.Hand=["OP12-017","OP12-019"];t.Play("OP12-016");
        t.Do("attach",a=>a.Target==1);Check(t.Us.Leader.Attached==2 && t.Us.Leader.Unblockable,"Rayleigh attaches two active DON");
        var ally=t.Spawn(t.Us,"OP12-004");t.Do("activate",a=>a.Source==1);t.Do("reveal");Pick(t,ally);
        Check(t.Us.Hand.Count==2 && ally.TurnPower==2000,"reveal two events, no discard");
        t=new Table("OP12-020");var small=t.Spawn(t.Them,"OP12-004",true);
        var big=t.Spawn(t.Them,"OP12-030",true);var other=t.Spawn(t.Them,"OP12-004",true);
        for(int i=0;i<3;i++)t.Do("attach",a=>a.Target==1);
        Check(!t.Moves.Any(a=>a.Kind=="activate"),"Zoro must battle a character first");
        t.Do("attack",a=>a.Target==small.Uid);t.Do("pass");t.Do("resolve");
        t.Do("activate");t.Do("effect");
        Check(t.Moves.Any(a=>a.Kind=="attack" && a.Target==big.Uid) && !t.Moves.Any(a=>a.Kind=="attack" && a.Target==other.Uid),
            "Zoro may still attack a high original-cost character");
        t=new Table();t.Play("OP12-030");t.Do("select",a=>a.Amount==4);t.Do("effect");
        t.Us.Hand.Add("OP12-030");Check(t.Us.BlockPlayFromCost==7,"Mihawk sets play limit");
        t=new Table("OP12-001");var ray=t.Spawn(t.Us,"OP09-005");var otherHost=t.Spawn(t.Us,"OP12-004");
        t.Play("OP12-019");Check(t.Moves.Count(m=>m.Kind=="attach")==2 &&
            t.Moves.All(m=>m.Target!=otherHost.Uid),"attachment cost accepts only a matching leader or character");
        t.Do("attach",m=>m.Target==ray.Uid);
        Check(ray.Attached==1 && t.Us.Leader.Attached==0,"chosen character receives exactly one active DON");
    }
}
