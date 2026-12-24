using System.Text.Json;
using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class FirstGreenTests
{
    const string Oden="OP01-031",Ashura="OP01-032",Okiku="OP01-035",Kawamatsu="OP01-037",
        Kanjuro="OP01-038",Killer="OP01-039",Kinemon="OP01-040",Komurasaki="OP01-042",
        Shachi="OP01-044",Law="OP01-047",Bepo="OP01-049",Penguin="OP01-050",Kid="OP01-051",
        Waterfall="OP01-057",Gibson="OP01-058",BeBeng="OP01-059",Yamato="OP01-121",
        Vanilla="OP01-036",Heart="OP01-045",Karoo="ST01-003";

    static void Check(bool condition,string what){
        if(!condition)throw new InvalidOperationException("OP01 green: "+what);
    }
    static JsonElement View(Table t,int seat)=>
        JsonSerializer.SerializeToElement(new Referee(CardLibrary.Current.Value.Ready,t.S).Project(seat,0,false,t.Moves),Wire.Json);
    static void Pick(Table t,Piece unit)=>t.Do("select",a=>a.Target==unit.Uid);
    static void Attach(Table t,Piece unit)=>t.Do("attach",a=>a.Target==unit.Uid);
    static void Attack(Table t,Piece unit,Piece target)=>t.Do("attack",a=>a.Source==unit.Uid && a.Target==target.Uid);
    static void Damage(Table t,string id){
        t.Them.Life[^1]=id;
        Attack(t,t.Us.Leader,t.Them.Leader);
        t.Do("pass");t.Do("resolve");t.Do("trigger");
    }
    static void FundRested(Table t,int count){
        var don=t.Us.Don!;
        don.Move(t.S,0,"active","rested",don.Ids("active")[..count]);
    }
    public static void Run(){
        WanoCosts();
        RestedThreshold();
        AttackAndKO();
        KanjuroChoice();
        KillerBlock();
        Scabbards();
        PartnersAndReturn();
        BepoSelfReplacement();
        KidRestrictions();
        EventsAndTriggers();
        YamatoDamage();
    }
    static void WanoCosts(){
        var t=new Table(Oden);
        FundRested(t,3);t.Us.Hand=[Karoo];
        Check(!t.Moves.Any(a=>a.Kind=="activate"),"Oden cannot pay with unrelated hand");
        t.Us.Hand.Add(BeBeng);
        t.Do("activate");t.Do("decline");
        t.Do("activate");t.Do("discardCost");
        Check(t.Us.Trash.Single()==BeBeng && t.Moves.Select(a=>a.Amount).Order().SequenceEqual([0,1,2]),
            "Oden accepts a Wano event and readies up to two DON");
        var selected=t.Us.Don!.Ids("rested")[1..];
        t.Do("select",a=>a.Amount==2,selected);
        t.Us.Hand.Add(Vanilla);
        Check(!t.Moves.Any(a=>a.Kind=="activate") && t.Us.Rested==1 &&
            selected.All(id=>t.Us.Don.Ids("active").Contains(id)),"Oden chosen DON and turn limit");

        t=new();var small=t.Spawn(t.Us,Okiku,true);t.Spawn(t.Us,Kinemon,true);t.Spawn(t.Us,Karoo,true);
        t.Us.Hand=[Karoo,Vanilla];t.Play(BeBeng);t.Do("discardCost");
        Check(t.Moves.Single(a=>a.Target>=0).Target==small.Uid,"BE-BENG checks Wano and cost");
        Pick(t,small);
        Check(!small.Rested && t.Us.Trash.Contains(Vanilla) && t.Us.Hand.Single()==Karoo,"BE-BENG readies a character");
        Check(t.Moves.Any(a=>a.Kind=="attack" && a.Source==small.Uid),"the readied character may attack again");
    }
    static void RestedThreshold(){
        var t=new Table();var ash=t.Spawn(t.Us,Ashura);
        t.Spawn(t.Them,Karoo,true);var second=t.Spawn(t.Them,Vanilla);
        t.Them.Leader.Rested=true;
        int Power()=>View(t,0).GetProperty("me").GetProperty("board")[0].GetProperty("power").GetInt32();
        Attach(t,ash);
        Check(Power()==5000,"leader is not a rested character");
        second.Rested=true;
        Check(Power()==7000,"Ashura counts opposing rested characters");
        t.S.Actor=t.S.Owner=1;
        Check(Power()==6000,"Ashura retains the bonus but not the DON power on opponent turn");
        second.Rested=false;Check(Power()==4000,"Ashura responds to live board state");
    }
    static void AttackAndKO(){
        var t=new Table();
        var okiku=t.Spawn(t.Us,Okiku);Attach(t,okiku);
        var law=t.Spawn(t.Them,Law);t.Spawn(t.Them,Kinemon);t.Spawn(t.Them,Vanilla,true);
        Check(!t.Moves.Any(a=>a.Kind=="attack" && a.Target==law.Uid),"Okiku cannot choose a future rested target");
        Attack(t,okiku,t.Them.Leader);
        Check(t.Moves.Single(a=>a.Target>=0).Target==law.Uid,"Okiku valid target at five");
        Pick(t,law);t.Do("pass");t.Do("resolve");t.Do("take");
        Check(law.Rested,"Okiku rests the target");
        okiku.Rested=false;law.Rested=false;
        Attack(t,okiku,t.Them.Leader);Check(t.S.Phase=="block","once per turn even if readied");

        t=new();var kan=t.Spawn(t.Us,Kanjuro);Attach(t,kan);
        var target=t.Spawn(t.Them,Kawamatsu,true);t.Spawn(t.Them,Okiku,true);t.Spawn(t.Them,Karoo);
        Attack(t,kan,target);
        Check(t.Moves.Single(a=>a.Target>=0).Target==target.Uid,"Kanjuro KO eligibility");
        Pick(t,target);
        Check(t.Them.Trash.Single()==Kawamatsu && t.S.Phase=="main" && t.S.Fight==null,"KO removes attack target");
    }
    static void KanjuroChoice(){
        Table Scenario(int count){
            var t=new Table();
            var kan=t.Spawn(t.Them,Kanjuro,true);
            t.Them.Hand=(new[]{Yamato,Bepo,BeBeng})[..count].ToList();
            Attack(t,t.Us.Leader,kan);t.Do("pass");t.Do("resolve");t.Do("effect");
            return t;
        }
        var empty=Scenario(0);empty.Do("empty");Check(empty.S.Phase=="main","empty hand");
        var seen=new HashSet<string>();
        foreach(int n in new[]{1,2,3}){
            var t=Scenario(3);
            Check(t.S.Actor==0 && t.Moves.Length==3 && t.Moves.All(m=>m.Kind=="blindDiscard" && m.Hand<0),
                "opponent chooses one of three anonymous backs");
            foreach(int viewpoint in new[]{-1,0}){
                string view=View(t,viewpoint).GetRawText();
                Check(!t.Them.Hand.Any(id=>view.Contains(id,StringComparison.Ordinal)),"hidden Kanjuro hand");
            }
            var copy=t.S.Copy();var fork=new Referee(CardLibrary.Current.Value.Ready,copy);
            fork.Apply(fork.Legal().Single(m=>m.Amount==n));
            t.Do("blindDiscard",a=>a.Amount==n);
            Check(t.Them.Trash.Count==2 && t.Them.Hand.Count==2 && t.Us.Hand.Count==0 && t.S.Phase=="main" &&
                t.Them.Hand.SequenceEqual(copy.Sides[1].Hand) && t.S.Random==copy.Random,"blind discard reproducibility");
            seen.Add(t.Them.Trash.Last());
        }
        Check(seen.SetEquals([Yamato,Bepo,BeBeng]),"the three choices map to distinct cards");
    }
    static void KillerBlock(){
        foreach(var (count,attached) in new[]{(2,true),(3,false),(3,true)}){
            var t=new Table();var blocker=t.Spawn(t.Us,Killer);
            for(int i=1;i<count;i++)t.Spawn(t.Us,Karoo);
            if(attached)Attach(t,blocker);
            t.Do("end");Attack(t,t.Them.Leader,t.Us.Leader);t.Do("block");
            if(count==3 && attached)t.Do("effect");
            Check(t.S.Phase=="counter" && t.Us.Hand.Count==(count==3 && attached?1:0),"Killer counts characters including self");
        }
    }
    static void Scabbards(){
        var t=new Table(Oden);
        t.Us.Hand=[Ashura,Vanilla,Kinemon,Karoo];
        t.Play(Kinemon);
        Check(t.Moves.Single(a=>a.Hand>=0).Hand==0,"Kin'emon plays a small Scabbard only");
        t.Do("deploy",a=>a.Hand==0);Check(t.Us.Board.Last().Id==Ashura,"Scabbard deployed");
        t=new();t.Play(Kinemon);
        Check(t.S.Phase=="main","wrong leader prevents on-play");
        var kin=t.Us.Board.Single();t.S.Turn+=2;
        var okiku=t.Spawn(t.Us,Okiku,true);t.Spawn(t.Us,Vanilla,true);
        Attach(t,kin);Attack(t,kin,t.Them.Leader);Pick(t,okiku);
        Check(!okiku.Rested && t.S.Phase=="block","attack has no leader restriction");
        t=new(Oden);var wano=t.Spawn(t.Us,Vanilla,true);t.Spawn(t.Us,Heart,true);
        t.Play(Komurasaki);t.Do("pay");Pick(t,wano);
        Check(!wano.Rested && t.Us.Active==6,"Komurasaki payment and ready");
        t=new();wano=t.Spawn(t.Us,Vanilla,true);
        t.Play(Komurasaki);t.Do("pay");t.Do("unmet");
        Check(wano.Rested,"wrong leader after payment");
    }
    static void PartnersAndReturn(){
        foreach(var (first,other) in new[]{(Shachi,Penguin),(Penguin,Shachi)}){
            var t=new Table();t.Us.Hand=[other,first,Heart];
            t.Play(first);t.Do("deploy",m=>m.Hand==0);
            Check(t.S.Phase=="main" && t.Us.Board.Last().Id==other && t.Us.Board.Count==2,"partner cannot loop");
            t.Play(first);Check(t.S.Phase=="main","named partner already present");
        }
        var law=new Table();
        var recalled=law.Spawn(law.Us,Okiku,true);
        law.Us.Hand=[Heart];law.Play(Law);
        law.Do("returnCost",m=>m.Target==recalled.Uid);law.Do("deploy",m=>m.Hand>=0);
        var fresh=law.Us.Board.Last();
        Check(fresh.Id==Okiku && !fresh.Rested && fresh.Uid!=recalled.Uid && fresh.Born==law.S.Turn,
            "Law replays the same physical card as a new unit");
        var self=new Table();self.Play(Law);self.Do("returnCost");self.Do("deploy");
        Check(self.Us.Hand.Single()==Law && self.Us.Board.Count==0,"Law may return itself and stop");
    }
    static void BepoSelfReplacement(){
        var t=new Table();var bepo=t.Spawn(t.Us,Bepo);
        for(int i=0;i<4;i++)t.Spawn(t.Us,Vanilla);
        t.Us.Hand=[Heart,Bepo,Law,Karoo];Attach(t,bepo);Attack(t,bepo,t.Them.Leader);
        Check(t.Moves.Where(a=>a.Hand>=0).All(a=>a.Hand==0),"Bepo excludes itself, non-Heart and high cost");
        t.Do("deploy",a=>a.Hand==0 && a.Target==bepo.Uid);
        Check(t.S.Phase=="main" && t.S.Fight==null && t.Us.Board.Last().Id==Heart && t.Us.Trash.Single()==Bepo,
            "replacing the attacker cancels combat");
    }
    static void KidRestrictions(){
        var t=new Table("ST02-001");t.Play(Kid);var kid=t.Us.Board.Single();
        Attach(t,kid);t.Do("activate",a=>a.Source==kid.Uid);t.Do("restSelf");t.Do("deploy");
        Check(kid.Rested && kid.Used,"Kid can rest immediately even if hand empty");
        var same=t.Spawn(t.Us,"ST02-013",true);var other=t.Spawn(t.Us,Karoo,true);
        var blocker=t.Spawn(t.Us,Shachi);
        t.Do("end");var second=t.Spawn(t.Us,Kid,true);
        int[] Targets()=>t.Moves.Where(m=>m.Kind=="attack").Select(m=>m.Target).Order().ToArray();
        Check(Targets().SequenceEqual(new[]{kid.Uid,same.Uid,second.Uid}.Order()),"all matching characters, never matching leader");
        kid.Silenced=true;
        Check(Targets().Contains(t.Us.Leader.Uid) && Targets().Contains(other.Uid),"no restriction when silenced or no DON");
        kid.Silenced=false;kid.Rested=false;
        Check(Targets().Contains(other.Uid),"must remain rested");
        kid.Rested=true;t.Us.Don!.Move(t.S,0,"active","attached",[t.Us.Don.Ids("active")[0]],target:second.Uid);
        Check(Targets().Length==3,"two active restrictions allow either Kid");
        Attack(t,t.Them.Leader,kid);t.Do("block",a=>a.Source==blocker.Uid);
        Check(t.S.Fight!.To==blocker.Uid,"restriction does not prevent blocking");
    }
    static void EventsAndTriggers(){
        var t=new Table();Damage(t,Kawamatsu);
        Check(t.Them.Board.Single().Id==Kawamatsu && t.Them.Trash.Count==0,"trigger deploy");
        foreach(string id in new[]{Waterfall,Gibson}){
            t=new();t.Them.Hand=[id];var ally=t.Spawn(t.Them,Heart,true);
            var enemy=t.Spawn(t.Us,Heart);t.Spawn(t.Us,Kinemon);
            Attack(t,t.Us.Leader,t.Them.Leader);t.Do("pass");t.Do("counterEvent");Pick(t,t.Them.Leader);
            Check(t.S.Fight!.Boost==(id==Waterfall?2000:4000),"counter boost");
            if(id==Waterfall){Pick(t,ally);Check(!ally.Rested,"Waterfall readies character");}
            else{Pick(t,enemy);Check(enemy.Rested,"Gibson rests opposing character");}
            t=new();enemy=t.Spawn(t.Us,id==Waterfall?Heart:Kid,id==Waterfall);Damage(t,id);Pick(t,enemy);
            Check(id==Waterfall?t.Us.Trash.Single()==Heart:enemy.Rested,"trigger differs from counter");
        }
        t=new();t.Them.Hand=[Waterfall];var blocker=t.Spawn(t.Them,Shachi,true);
        Attack(t,t.Us.Leader,blocker);t.Do("pass");t.Do("counterEvent");
        t.Do("select",a=>a.Targets is []);Pick(t,blocker);
        Check(!blocker.Rested && t.S.Fight?.To==blocker.Uid && t.S.Phase=="counter" && !t.Moves.Any(m=>m.Kind=="block"),
            "Waterfall preserves the declared target and does not reopen the block step");
        t.Do("resolve");
        Check(t.Them.Trash.Contains(Shachi),"active defender can still be KO'd");
    }
    static void YamatoDamage(){
        var t=new Table();var y=t.Spawn(t.Us,Yamato);
        Check(CardLibrary.Current.Value.Ready[Yamato].Named("Kouzuki Oden"),"Yamato also has Oden's name");
        t.Them.Life=[Kawamatsu,Waterfall];
        Attack(t,y,t.Them.Leader);t.Do("pass");t.Do("resolve");
        Check(t.Them.Life.Count==0 && t.Them.Trash.SequenceEqual([Waterfall,Kawamatsu]) &&
            t.S.Phase=="main" && t.Them.Hand.Count==0 && t.Them.Board.Count==0,"both hits banish without trigger");
    }
}
