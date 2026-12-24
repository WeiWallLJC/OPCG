using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class SeventhDarkTests
{
    static void Check(bool ok,string why){
        if(!ok)throw new InvalidOperationException("OP07: "+why);
    }
    static string View(Table table,int seat)=>
        System.Text.Json.JsonSerializer.Serialize(new Referee(CardLibrary.Current.Value.Ready,table.S).Project(seat,1,false,table.Moves));

    public static void Run(){
        var t=new Table("OP07-097");
        t.Us.Hand=["OP07-114","OP07-098","OP07-117","OP07-092"];
        t.Us.Trash=["OP07-111"];
        Check(t.Moves.All(m=>m.Kind!="attack"),"Vegapunk cannot attack");
        t.Do("activate");t.Do("mode",m=>m.Amount==2);
        Check(t.Moves.All(m=>m.Kind=="addFaceLife" && m.Amount==0 && m.Hand<3),"only eligible Egghead cards in hand");
        Check(!View(t,1).Contains("OP07-114") && View(t,0).Contains("OP07-114"),"private hand before adding life");
        Check(!View(t,-1).Contains("OP07-114"),"spectator sees no hidden choices");
        t.Do("addFaceLife",m=>m.Hand==0);
        Check(t.Us.Life[^1]=="OP07-114" && t.Us.FaceUp!.Contains(2) && t.Us.Active==9 &&
            t.Moves.All(m=>m.Kind!="activate"),"face-up event paid once");
        Check(View(t,1).Contains("OP07-114") && !View(t,1).Contains("OP07-098"),"public life and private remaining hand");
        Check(View(t,-1).Contains("OP07-114") && !View(t,-1).Contains("OP07-098"),"spectator sees the face-up life only");

        t=new Table("OP07-097");
        t.Us.Hand=["OP07-117","OP07-114"];
        t.Do("activate");t.Do("mode",m=>m.Amount==1);
        Check(t.Moves.All(m=>m.Kind=="deploy" && m.Hand<1),"no event as permanent or refund after paying");
        t.Do("deploy",m=>m.Hand==0);
        Check(t.Us.Stage?.Id=="OP07-117" && t.Us.Active==9,"Egghead stage deployed");
        var atlas=t.Spawn(t.Us,"OP07-098",true);
        t.Do("end");t.Do("select",m=>m.Target==atlas.Uid);
        Check(!atlas.Rested,"end step readies an Egghead character");

        t=new Table();t.S.Phase="trigger";t.S.Owner=1;t.S.RevealedToOwner="OP07-098";
        Check(t.Moves.All(m=>m.Kind!="trigger"),"leader name required before deployment");
        t=new Table("OP07-097");t.S.Phase="trigger";t.S.Owner=1;t.S.RevealedToOwner="OP07-098";
        t.Do("trigger");Check(t.Us.Board.Single().Id=="OP07-098","Atlas from life");

        t=new Table();
        t.Them.Hand=["OP07-092","OP07-090","OP07-098"];
        t.Them.Draw.Add("OP07-114");
        t.Play("OP07-090");t.Do("effect");t.Do("discard",m=>m.Hand==0);t.Do("effect");
        Check(t.Them.Hand.SequenceEqual(["OP07-090","OP07-098","OP07-114"]) &&
            t.Them.ShownHand!.SequenceEqual(["OP07-090","OP07-098"]) && !View(t,0).Contains("OP07-114"),"Morgans reveals before drawing");

        t=new Table();t.Us.Trash=["ST01-003","ST01-004","ST01-005"];
        t.Them.Hand=["OP07-098"];t.Play("OP07-093");
        foreach(int n in new[]{3,1,2})t.Do("orderTrash",m=>m.Amount==n);
        t.Do("effect");t.Do("discard");
        Check(t.S.Actor==0,"Lucci controller chooses after the opponent discards");
        t.Do("recycleRival",m=>m.Target==0);
        Check(t.Them.Draw[0]=="OP07-098" && t.Them.Trash.Count==0,"the discarded card can be put on the bottom");

        t=new Table();
        var luffy=t.Spawn(t.Us,"OP07-091");
        var victim=t.Spawn(t.Them,"OP07-090");
        t.Us.Trash=["OP07-080","OP07-083","OP07-091","OP07-098","OP07-117"];
        t.Do("attack",m=>m.Source==luffy.Uid && m.Target==2);t.Do("select",m=>m.Target==victim.Uid);
        Check(t.Them.Trash.Single()=="OP07-090" && t.Moves.Count(m=>m.Kind=="orderTrash")==4,"Luffy trashes and filters");
        foreach(int n in new[]{3,2,4,1})t.Do("orderTrash",m=>m.Amount==n);
        t.Do("returnTrash");
        Check(t.Us.Draw.Take(4).SequenceEqual(["OP07-080","OP07-098","OP07-083","OP07-091"]) &&
            t.Us.Trash.Single()=="OP07-117" && luffy.TurnPower==1000,"arbitrary return order and whole groups of three");

        t=new Table();var moria=t.Spawn(t.Us,"OP07-083");
        t.Us.Trash=["OP07-098","OP06-081","OP06-081","OP06-081"];
        Check(t.Moves.All(m=>m.Kind!="activate" || m.Source!=moria.Uid),"insufficient Thriller Bark cards");
        t.Us.Trash.Add("OP06-081");
        t.Do("activate",m=>m.Source==moria.Uid);
        foreach(int n in new[]{2,3,4,5})t.Do("orderTrash",m=>m.Amount==n);
        t.Do("effect");t.Do("effect");
        Check(t.Us.Board.Single() is {Banish:true,TurnPower:1000},"Moria gains Banish and power");

        foreach(int n in new[]{8,9}){
            t=new Table();t.Them.Hand=["OP07-095"];t.Them.Trash=Enumerable.Repeat("ST01-003",n).ToList();
            t.Do("attack");t.Do("pass");t.Do("counterEvent");t.Do("select",m=>m.Target==2);
            Check(t.S.Fight!.Boost==(n==9?6000:4000),"Iron Body counts itself and buffs the same target");
        }

        t=new Table();t.Us.Hand=["OP07-080"];
        t.Spawn(t.Them,"OP07-098");t.Spawn(t.Them,"OP07-083");t.Spawn(t.Them,"OP07-090");
        t.Play("OP07-118");t.Do("discardCost");
        Check(t.Moves.Count(m=>m.Targets?.Length==2)==2,"Sabo cannot select two characters over cost three");
        t.Do("select",m=>m.Targets?.Length==2 && m.Targets.Contains(t.Them.Board[0].Uid));
        Check(t.Them.Board.Single().Id=="OP07-083","two cost limits apply to distinct targets");
    }
}
