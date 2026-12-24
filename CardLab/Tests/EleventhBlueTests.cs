using Table=CardLab.StarterTwentyTests.Table;
using static CardLab.BlueTables;
namespace CardLab;

internal static class EleventhBlueTests
{
    public static void Run(){
        const string Pudding="OP11-070",Katakuri="OP11-062";
        static string View(Table t,int viewer)=>Wire.Digest(new Referee(CardLibrary.Current.Value.Ready,t.S).Project(viewer,0,false,t.Moves));
        static Table Peek(string top){
            var t=new Table();t.Them.Draw.Add(top);var pudding=t.Spawn(t.Us,Pudding);
            Activate(t,pudding);Return(t);t.Do("effect");return t;
        }
        var t=Peek(Duck);var b=Peek(Nami);
        Check(t.Them.RivalTop && !t.Them.PublicTop && View(t,0)!=View(b,0) && View(t,1)==View(b,1) &&
            View(t,-1)==View(b,-1),"Pudding sees the opponent's top privately");
        t.Do("end");b.Do("end");
        Check(!t.Them.RivalTop && t.Them.SeenByRival?.Single()==Duck && View(t,-1)==View(b,-1),"peeked draw stays private from spectators");
        t=new(Katakuri);Attack(t);Return(t);t.Do("effect");t.Do("effect");
        Check(t.Them.RivalTop && t.Us.Leader.CombatPower==1000,"Katakuri attacks and peeks");
        t=new();Enemy(t,Katakuri);Attack(t);Return(t);t.Do("effect");t.Do("effect");
        Check(t.Us.RivalTop && t.Them.Leader.CombatPower==1000,"Katakuri defends and peeks");
        foreach(bool hit in new[]{true,false}){
            t=new();var oven=t.Spawn(t.Us,"OP11-066");var victim=t.Spawn(t.Them,Duck);
            SetDon(t,0,8);Activate(t,oven);t.Do("restSelf");t.Do("declareCost",a=>a.Target==(hit?5:3));
            if(hit){Pick(t,victim);Add(t);}
            Check(t.Them.PublicTop && t.Them.Board.Contains(victim)!=hit && t.Us.Total==(hit?9:8),"declaration gates all later steps");
        }
        t=new();var carrot=t.Spawn(t.Them,"OP11-049");Attack(t);t.Do("trashSelf");Pick(t,t.Them.Leader);
        Check(t.Them.Leader.CombatPower==1000 && !t.Them.Board.Contains(carrot),"Carrot pays itself to protect leader");
        t=new();t.Them.Hand=[Duck,Duck,Duck,Duck];Counter(t,"OP11-059");Pick(t,t.Them.Leader);
        Check(t.S.Fight!.Boost==4000,"King Cobra counts hand after spending the event");
        t=new();Counter(t,"OP11-079");t.Do("declareCost",a=>a.Target==5);Pick(t,t.Them.Leader);
        Check(t.S.Fight!.Boost==5000,"correct counter declaration");
        t=new("OP06-042");t.Us.Draw.Add("OP11-043");t.Play("OP11-047");Search(t);
        Check(t.Us.Hand.Single()=="OP11-043" && t.Us.Trash.Count==4,"Reiju searches Germa and trashes the rest");
        t=new("OP09-062");t.Play("OP11-075");t.Do("effect");
        Check(t.Us.Hand.Count==2,"Saul requires Robin and seven DON");
        t=new("OP11-041");var user=t.Spawn(t.Us,"ST09-012");Attack(t,user);t.Do("takeLife",a=>a.Target==1);t.Do("effect");t.Do("effect");
        Check(t.Us.Hand.Count==2 && t.Us.Leader.Reacted,"Nami sees own turn life leave");
        t=new();var gotti=t.Spawn(t.Us,"OP11-050");t.Us.Hand=["OP11-050"];t.Spawn(t.Them,Duck);
        Attack(t,gotti);t.Do("discardCost");t.Do("bottomCharacter");
        Check(t.Them.Draw[0]==Duck && t.Them.Board.Count==0,"Gotti sends a one-cost unit to bottom");
    }
}
