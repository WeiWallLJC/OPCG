using System.Text.Json;
using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class FieldChecksTests
{
    static void Check(bool ok,string label){
        if(!ok)throw new InvalidOperationException("Field: "+label);
    }
    static JsonElement Read(Table t,Piece u){
        var r=new Referee(CardLibrary.Current.Value.Ready,t.S);
        var me=JsonSerializer.SerializeToElement(r.Project(0,0,false,[]),Wire.Json).GetProperty("me");
        return u==t.Us.Leader?me.GetProperty("leader"):
            me.GetProperty("board").EnumerateArray().Single(v=>v.GetProperty("uid").GetInt32()==u.Uid);
    }
    static int Power(Table t,Piece u)=>Read(t,u).GetProperty("power").GetInt32();
    static bool Blocks(Table t,Piece u)=>Read(t,u).GetProperty("keywords").Deserialize<Keyword>(Wire.Json).HasFlag(Keyword.Blocker);
    public static void Run(){
        Check(Wire.Digest(new OppDecision(1,Operation.OpponentChoice))==Wire.Digest(new{seat=1,op=Operation.OpponentChoice}),
            "legacy replay should not serialize optional group data for a single decision");
        foreach(bool enabled in new[]{false,true}){
            var game=new Table();
            var ally=game.Spawn(game.Us,"ST01-005");
            var enemy=game.Spawn(game.Them,"ST01-012");
            if(enabled)game.Do("attach",m=>m.Target==ally.Uid);
            game.Play("ST21-017");
            game.Do("select",m=>m.Target==enemy.Uid);
            Check(enemy.TurnPower==-5000,"power change must survive a failed KO condition");
            if(enabled)game.Do("select",m=>m.Target==enemy.Uid);
            else game.Do("unmet");
            Check(game.Them.Board.Contains(enemy)!=enabled,"current ally power, then current target power");
        }
        var t=new Table("ST30-001");
        var luffy=t.Spawn(t.Us,"ST01-012");
        t.Do("attach",m=>m.Target==luffy.Uid);
        Check(Power(t,t.Us.Leader)==6000 && Power(t,luffy)==7000,"attached DON is not base power");
        var big=t.Spawn(t.Us,"ST02-013");
        Check(Power(t,t.Us.Leader)==4000,"7000 base threshold");
        t.S.Owner=1;
        Check(Power(t,luffy)==9000 && Power(t,big)==7000,"opponent-turn named bonus");
        t.Us.Board.Remove(big);
        Check(Power(t,t.Us.Leader)==6000,"removing the source of a threshold");

        t=new();
        var franky=t.Spawn(t.Us,"ST21-011");
        var sanji=t.Spawn(t.Us,"ST01-004");
        var brook=t.Spawn(t.Us,"ST31-003");
        t.Do("attach",m=>m.Target==franky.Uid);
        t.Do("attach",m=>m.Target==franky.Uid);
        t.S.Owner=1;
        Check(Power(t,sanji)==5000 && !Blocks(t,brook),"aura on smaller allies at 2 attached");
        t.S.Owner=0;t.Do("attach",m=>m.Target==1);
        Check(Power(t,sanji)==4000 && !Blocks(t,brook),"both buffs expire on own turn");
        t.S.Owner=1;
        Check(Power(t,brook)==7000 && Blocks(t,brook),"total attached split across leader and ally");
        franky.Silenced=true;
        Check(Power(t,brook)==6000 && Blocks(t,brook),"silencing one contributor only");

        t=new("OP17-001");
        t.Play("OP02-024");
        Check(Power(t,t.Us.Leader)==5000,"stage inactive at 2 life");
        t.Us.Life.RemoveAt(0);
        Check(Power(t,t.Us.Leader)==7000,"stage active at 1 life");
        t.S.Owner=1;
        Check(Power(t,t.Us.Leader)==5000,"stage turn restriction");
        t=new();
        t.Us.Leader=new(1,"ST01-001",0){Pool=t.Us.Don};
        var wolf=t.Spawn(t.Us,"ST27-004");
        t.Us.Trash=Enumerable.Repeat("ST01-003",8).ToList();
        Check(!Blocks(t,wolf) && Read(t,wolf).GetProperty("cost").GetInt32()==4,"leader restriction");
        var cards=new Dictionary<string,Card>(CardLibrary.Current.Value.Ready);
        cards[t.Us.Leader.Id]=cards[t.Us.Leader.Id] with {Traits=["BlackbeardPirates"]};
        var r=new Referee(cards,t.S);
        int Cost()=>JsonSerializer.SerializeToElement(r.Project(0,0,false,[]),Wire.Json)
            .GetProperty("me").GetProperty("board")[0].GetProperty("cost").GetInt32();
        Check(Cost()==6,"two groups of four in trash");t.Us.Trash.RemoveAt(0);
        Check(Cost()==5,"seven cards count as only one group");
        t=new();
        t.Us.Don!.Move(t.S,0,"active","rested",[1,2,3]);t.Us.Leader.Rested=true;
        t.Play("ST24-001");
        t.Do("effect");t.Do("discard");
        Check(t.Us.Trash.Count==1,"paid DON and rested leader count at resolution");
        t=new();
        var first=t.Spawn(t.Us,"OP09-031",true);
        var second=t.Spawn(t.Us,"OP09-031",true);
        t.Do("end");
        t.Do("readySelf",a=>a.Source==second.Uid);
        t.Do("unmet",a=>a.Source==first.Uid);
        Check(first.Rested && !second.Rested,"second end-of-turn effect must recount rested allies");

        t=new();
        var jinbe=t.Spawn(t.Us,"OP17-083");
        var dorry=t.Spawn(t.Them,"OP18-089");
        Check(Blocks(t,jinbe) && Power(t,jinbe)==5000,"opposing character exceeds 12 current cost");
        dorry.TurnCost=-5;
        Check(!Blocks(t,jinbe) && Power(t,jinbe)==2000,"cost fell to 11");
        dorry.TurnCost=-4;
        Check(Blocks(t,jinbe),"12 inclusive");
        dorry.Silenced=true;
        Check(!Blocks(t,jinbe),"cost increases disabled while silenced");

        t=new();
        t.S.Owner=1;t.S.Phase="trigger";t.S.RevealedToOwner="OP17-096";
        t.Us.Trash.Add("OP17-096");
        t.Do("trigger");
        Check(t.Moves.Count(m=>m.Kind=="recover" && m.Amount>0)==1,"exclude only the resolving copy");
        t.Do("recover",m=>m.Amount==1);
        Check(t.Us.Hand.Single()=="OP17-096" && t.Us.Trash.Single()=="OP17-096","an earlier copy can be recovered");
        t=new("ST10-003");
        t.Us.Life.AddRange(["ST01-003","ST01-004"]);
        Check(Power(t,t.Us.Leader)==4000,"own turn with four life");
        t.Us.Life.RemoveAt(0);Check(Power(t,t.Us.Leader)==5000,"three life");
        t=new("ST10-003");
        t.Us.Leader.Rested=true;
        t.Play("OP09-064");
        t.Do("returnDon",don:[4]);
        t.Do("select",m=>m.Target==1);
        Check(!t.Us.Leader.Rested,"ready a rested Kid Pirates leader after returning DON");
        foreach(bool match in new[]{false,true}){
            t=new();t.Us.Draw[^1]=match?"ST22-003":"ST01-004";
            var id=t.Us.Draw[^1];
            t.Play("ST22-006");t.Do("effect");
            var r2=new Referee(CardLibrary.Current.Value.Ready,t.S.Copy());
            var view=JsonSerializer.SerializeToElement(r2.Project(-1,0,false,[]),Wire.Json).GetProperty("me");
            Check(view.GetProperty("publicTop").GetString()==id && !view.TryGetProperty("knownTop",out _),
                "the public top is isolated from private deck knowledge");
            if(match){
                t.Do("effect");
                Check(t.Us.Hand.Count==2 && t.Us.Hand[0]==id && t.Us.ShownHand?.Single()==id && !t.Us.PublicTop,
                    "only the revealed first draw becomes public");
                t.Do("discard",a=>a.Hand==1);
            }else Check(t.S.Phase=="main" && t.Us.Draw[^1]==id && t.Us.Hand.Count==0,
                "failed reveal leaves deck intact without a discard");
        }
        t=new();
        t.Them.Hand=["ST01-002","ST01-003","ST01-004","ST01-005","ST01-006"];
        t.Play("OP06-097");
        var fork=t.S.Copy();
        var other=new Referee(CardLibrary.Current.Value.Ready,fork);
        other.Apply(other.Legal().Single(x=>x.Kind=="effect"));
        t.Do("effect");
        Check(t.Them.Trash.Count==1 && fork.Sides[1].Trash.SequenceEqual(t.Them.Trash) &&
            fork.Sides[1].Hand.SequenceEqual(t.Them.Hand) && fork.Random==t.S.Random,"random discard replays exactly");
        t=new("OP02-001");
        t.Do("end");
        Check(t.Moves is [{Kind:"takeLife",Target:1}],"Whitebeard may neither decline nor take from bottom");
        t.Do("takeLife");
        Check(t.Us.Hand.Single()=="ST01-004" && t.Us.Life.Single()=="ST01-003","life transferred without triggering");
        t=new("OP02-001");t.Us.Life.Clear();t.Do("end");t.Do("unmet");
        Check(t.S.Winner<0 && t.S.Actor==1,"no card to take is not lethal damage");
        t=new("OP02-001");t.Play("OP02-009");t.Do("select");
        Check(t.Moves is [{Kind:"takeLife"}],"take life even with no opposing target");
        t.Do("takeLife");
        t=new();var blue=t.Spawn(t.Us,"OP02-084");var sal=t.Spawn(t.Us,"OP02-074");
        Check(Blocks(t,blue) && !Blocks(t,sal),"grant blocker by name");
        sal.Silenced=true;Check(!Blocks(t,blue),"granted blocker expires");
        t=new();var seal=t.Spawn(t.Us,"OP18-005");
        Check(Power(t,seal)==1000,"count self");t.Spawn(t.Us,"OP04-005");
        Check(Power(t,seal)==2000,"same name different ID");t.S.Owner=1;
        Check(Power(t,seal)==0,"own-turn only");
        t=new();t.Play("OP01-013");var san=t.Us.Board.Single();t.Do("activate",a=>a.Source==san.Uid);
        t.Do("takeLife",a=>a.Target==0);t.Do("effect");
        Check(t.Moves.All(a=>a.Amount==0 || a.Target==san.Uid),"rested DON only go to the source");
        t.Do("attachRested",a=>a.Amount==2);Check(Power(t,san)==7000,"life payment, self buff, two attached DON");
        t=new();t.Play("OP01-008");t.Do("takeLife",a=>a.Target==1);t.Do("effect");
        Check(t.Us.Board.Single().Rush,"life payment grants rush");
        foreach(int n in new[]{0,2,3}){
            t=new("OP05-060");var supply=t.Us.Don!;
            supply.Move(t.S,0,"active","deck",supply.Ids("active").Skip(n).ToArray());
            t.Do("activate");t.Do("takeLife");
            if(n==2)t.Do("unmet");else t.Do("addDon",a=>a.Amount==1);
            Check(t.Us.Life.Count==1 && t.Us.Active==(n==2?n:n+1),"check zero or at least three DON after taking life");
        }
        Console.WriteLine("PASS continuous effects, field thresholds, printed and current stats");
    }
}
