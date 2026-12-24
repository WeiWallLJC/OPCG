using Table=CardLab.StarterTwentyTests.Table;
namespace CardLab;

internal static class EighthBlueTests
{
    const string Duck="ST01-003",Luffy="ST01-012",White="OP08-044",Thatch="OP08-045",King="OP08-057";
    static void Check(bool pass,string reason){
        if(!pass)throw new InvalidOperationException("OP08: "+reason);
    }
    static void Pick(Table t,Piece target)=>t.Do("select",a=>a.Target==target.Uid);
    static void Activate(Table t,Piece target)=>t.Do("activate",a=>a.Source==target.Uid);
    static void SetDon(Table t,int seat,int n){
        var pool=t.S.Sides[seat].Don!;
        pool.Move(t.S,seat,"active","deck",pool.Ids("active").Skip(n).ToArray());
    }
    static void BattleKO(Table t,Piece target){
        t.Do("attack",a=>a.Source==1 && a.Target==target.Uid);
        t.Do("pass");t.Do("resolve");
    }
    public static void Run(){
        Whitebeard();Removal();KingModes();BigMom();Eggs();Maria();Events();Visibility();
    }
    static void Whitebeard(){
        var t=new Table();var kingdew=t.Spawn(t.Us,White);t.Us.Hand=[Thatch,"OP08-050",Duck];
        Activate(t,kingdew);t.Do("reveal");t.Do("effect");
        Check(kingdew.TurnPower==2000 && t.Us.Hand.Count==3,"reveal exactly two Whitebeard cards");
        foreach(bool hit in new[]{false,true}){
            t=new();t.Us.Draw.Add(hit?White:Duck);t.Play("OP08-049");t.Do("effect");
            Check(t.Us.PublicTop,"Jil reveals before order");
            t.Do(hit?"orderBottom":"orderTop");
            Check(t.Us.Board.Single().Rush==hit && t.Us.PublicTop!=hit,"Jil retains reveal result after bottom");
        }
        t=new();t.Play("OP08-050");t.Do("effect");t.Do("handBottom",a=>a.Hand==0);t.Do("handBottom");
        Check(t.Us.Hand.Count==0 && t.Us.KnownBottom==2,"Namule puts both cards on same end");
        t=new();t.Us.Draw.Add(White);t.Play("OP08-052");t.Do("effect");t.Do("playTop");
        Check(t.Us.Board.Last().Id==White && !t.Us.Board.Last().Rested,"Ace deploys a four-cost Whitebeard");
        t=new("OP02-001");t.Play("OP08-053");t.Do("effect");t.Do("search",a=>a.Amount==1);
        t.Do("orderTop",a=>a.Targets is [2,1]);Check(t.Us.Hand.Single()==Luffy,"search includes Luffy by name");
        t=new();t.Them.Draw.Add(White);t.Them.Hand=["OP08-054"];
        t.Do("attack",a=>a.Source==1);t.Do("pass");t.Do("counterEvent");Pick(t,t.Them.Leader);t.Do("effect");
        Check(t.Moves.All(a=>a.Kind!="playTop") && t.S.Fight!.Boost==3000,"counter event rejects four-cost Whitebeard");
        t.Do("keepTop");
    }
    static void Removal(){
        var t=new Table();var saved=t.Spawn(t.Them,Thatch,true);BattleKO(t,saved);t.Do("protect");
        Check(t.Them.Hand.Count==1 && t.Them.Trash.Single()==Thatch && t.S.Events.All(e=>e.Type!="ko"),"Thatch replaces KO with trash and draw");
        t=new();var shaky=t.Spawn(t.Us,"OP08-046",true);var victim=t.Spawn(t.Them,Duck);
        t.Us.Hand=[White,White];t.Them.Hand=[Duck,Duck,Duck,Duck,White];
        t.Play("OP08-055");t.Do("reveal");Pick(t,victim);t.Do("effect");t.Do("handBottom",a=>a.Hand==4);t.Do("effect");
        Check(shaky.Reacted && t.Them.Draw[0]==White && t.Them.Draw[1]==Duck,"rested Shakuyaku remains eligible");
        t=new();t.Play("OP08-056");var friend=t.Spawn(t.Us,White);t.Us.Hand=[White,White];
        t.Play("OP08-055");t.Do("reveal");Pick(t,friend);t.Do("effect");t.Do("handTop",a=>a.Hand==2);
        Check(t.Us.Hand.Count==2 && t.Us.Stage!.Reacted,"Moby Dick reacts to friendly effect removal");
    }
    static void KingModes(){
        foreach(int mode in new[]{1,2}){
            var t=new Table(King);var foe=t.Spawn(t.Them,Duck);
            Activate(t,t.Us.Leader);t.Do("returnDon");t.Do("mode",a=>a.Amount==mode);
            if(mode==1)t.Do("effect");else Pick(t,foe);
            Check(t.Us.Total==8 && t.Us.Leader.Used && t.Us.Hand.Count==2-mode && foe.TurnCost==(mode==2?-2:0),"King pays once before mode");
        }
        var table=new Table(King);var alber=table.Spawn(table.Us,"OP08-059");table.Us.Hand=["OP08-060"];
        Activate(table,alber);table.Do("trashSelf");table.Do("deploy",a=>a.Hand==0);table.Do("returnDon");table.Do("effect");
        Check(table.Us.Board.Single().Rush && table.Us.Total==9,"Alber deploys King then gains rush");
    }
    static void BigMom(){
        var t=new Table("OP03-099");SetDon(t,1,4);var child=t.Spawn(t.Us,"OP08-062");
        t.Us.Hand=["OP08-062","OP08-063","ST07-003"];
        Activate(t,child);t.Do("trashSelf");t.Do("deploy",a=>a.Hand>=0);
        Check(t.Us.Board.Single().Id=="ST07-003","Katakuri minimum three and maximum rival DON");
        t=new();var cracker=t.Spawn(t.Us,"OP08-064");t.Us.Hand=["OP08-072"];
        Activate(t,cracker);t.Do("returnDon");t.Do("deploy",a=>a.Hand==0);
        Check(t.Us.Board.Last().Id=="OP08-072" && cracker.Used,"Cracker deploys Biscuit Warrior");
        t=new();SetDon(t,1,9);var peros=t.Spawn(t.Them,"OP08-068",true);
        BattleKO(t,peros);t.Do("addDon",a=>a.Amount==1);Check(t.Them.Total==10,"Perospero KO adds DON");
        t=new();t.Us.Hand=[Duck];var foe=t.Spawn(t.Them,Luffy);
        t.Play("OP08-069");t.Do("returnDon");t.Do("discard");t.Do("heal",a=>a.Target==1);t.Do("addBottom");
        Check(t.Us.Life.Count==3 && t.Them.Life[0]==foe.Id && t.Them.FaceUp is [0],"Linlin pays discard then places opposing character face up");
        t=new();t.Play("OP08-069");Check(t.Moves.All(a=>a.Kind!="returnDon"),"Linlin cannot pay half the cost");
    }
    static void Eggs(){
        var t=new Table();var tamago=t.Spawn(t.Them,"OP08-070",true);t.Them.Hand=["OP08-073"];
        BattleKO(t,tamago);t.Do("returnDon");t.Do("deploy",a=>a.Hand==0);
        Check(t.Them.Board.Single().Id=="OP08-073","Tamago hatches from hand");
        foreach(var (id,next) in new[]{("OP08-073","OP08-071"),("OP08-071","OP08-070")}){
            t=new();var egg=t.Spawn(t.Them,id,true);t.Them.Draw.Add(next);
            t.Do("attach",a=>a.Target==1);t.Do("attach",a=>a.Target==1);
            BattleKO(t,egg);t.Do("returnDon");t.Do("effect");t.Do("deckPlay",a=>a.Amount==1);
            Check(t.Them.Board.Single().Id==next && t.S.Events.Any(e=>e.Type=="shuffle"),"egg chain deploy and shuffle");
        }
    }
    static void Maria(){
        var t=new Table("OP06-042");SetDon(t,0,3);SetDon(t,1,6);
        var maria=t.Spawn(t.Us,"OP08-074");Activate(t,maria);t.Do("addDon",a=>a.Amount==5);
        Check(t.Us.Total==8 && t.S.AtEnd?.Count==1,"Black Maria schedules repayment");
        t.Do("attach",a=>a.Target==1,don:[1]);
        t.Do("end");var move=t.Moves.Single();
        Check(move.Kind=="returnDon" && move.Don?.Count==2,"must return only the excess DON");
        t.Do("returnDon",don:[1,7]);t.Do("effect");
        Check(t.Us.Total==6 && t.Us.Hand.Count==1 && t.S.Owner==1 && t.Us.Leader.Attached==0 &&
            t.Us.Don!.Ids("deck").Contains(7),"chosen attached and rested DON trigger the return reaction before next turn");
        t=new();SetDon(t,0,4);SetDon(t,1,4);maria=t.Spawn(t.Us,"OP08-074");
        Activate(t,maria);t.Do("addDon",a=>a.Amount==2);
        t.Play("OP02-067");Pick(t,maria);
        t.Do("end");t.Do("returnDon");
        Check(t.Us.Total==4 && t.S.Owner==1,"repayment survives source removal");
    }
    static void Visibility(){
        static string Project(Table t,int perspective)=>Wire.Digest(
            new Referee(CardLibrary.Current.Value.Ready,t.S).Project(perspective,0,false,t.Moves));
        static Table ReturnHand(int slot){
            var t=new Table();t.Play("OP08-050");t.Do("effect");
            t.Do("handBottom",a=>a.Hand==slot);t.Do("handBottom");return t;
        }
        static Table ForceBottom(int slot){
            var t=new Table();var law=t.Spawn(t.Us,"OP07-047");t.Them.Hand=[Duck,Luffy,Duck,Duck,Thatch,White];
            Activate(t,law);t.Do("effect");t.Do("effect");t.Do("handBottom",a=>a.Hand==slot);return t;
        }
        var a=ReturnHand(0);var b=ReturnHand(1);
        Check(Project(a,0)!=Project(b,0) && Project(a,1)==Project(b,1) && Project(a,-1)==Project(b,-1),
            "only Namule's owner learns the bottom order");
        a=ForceBottom(0);b=ForceBottom(1);
        Check(Project(a,1)!=Project(b,1) && Project(a,0)==Project(b,0) && Project(a,-1)==Project(b,-1),
            "Law cannot learn the hand card selected by the rival");
    }
    static void Events(){
        var t=new Table();t.Us.FaceUp=[0,1];var foe=t.Spawn(t.Them,Duck);
        t.Play("OP08-075");t.Do("returnDon");Pick(t,foe);t.Do("effect");
        Check(foe.Rested && t.Us.FaceUp==null && t.Us.KnownLife?.Length==2,"Candy Maiden conceals but does not erase public knowledge");
        t=new();SetDon(t,0,6);t.Spawn(t.Them,Luffy);t.Play("OP08-076");t.Do("addDon",a=>a.Amount==1);t.Do("addDon",a=>a.Amount==1);
        Check(t.Us.Total==8,"second DON checks current power");
        t=new(King);t.Spawn(t.Them,Luffy);t.Spawn(t.Them,Duck);t.Play("OP08-077");t.Do("returnDon");t.Do("select",a=>a.Amount==2);
        Check(t.Them.Board.Count==0,"Conquest removes two characters");
        foreach(bool fresh in new[]{true,false}){
            t=new();t.Us.Hand=[Duck];t.Them.Hand=[Luffy];foe=t.Spawn(t.Them,Duck);
            if(fresh)t.Play("OP08-079");else t.Spawn(t.Us,"OP08-079");
            Activate(t,t.Us.Board.Single());t.Do("discardCost");
            if(fresh){Pick(t,foe);t.Do("effect");t.Do("discard");}else t.Do("unmet");
            Check(t.Us.Hand.Count==0 && t.Them.Trash.Count==(fresh?2:0),"Kaido may pay later, follow-up is entry turn only");
        }
    }
}
