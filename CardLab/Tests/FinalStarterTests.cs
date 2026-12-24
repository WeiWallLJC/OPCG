using System.Text.Json;
using Table = CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class FinalStarterTests
{
    const string Leader="ST10-002", Luffy="ST10-006", Law="ST10-010", Gatling="ST10-016",
        Uta="ST11-001", Backlight="ST11-003", Film="ST05-003", Other="ST01-006",
        Blocker="ST02-004", Ace="ST13-011", Kid="ST10-013", Hidden="ST10-014";

    static void Check(bool ok,string why)
    {
        if(!ok)throw new InvalidOperationException("ST10–11: "+why);
    }

    static JsonElement View(Table t,int seat)
    {
        var game=new Referee(CardLibrary.Current.Value.Ready,t.S);
        return JsonSerializer.SerializeToElement(game.Project(seat,0,false,t.Moves),Wire.Json);
    }

    static void Attack(Table t,Piece attacker)=>t.Do("attack",a=>a.Source==attacker.Uid && a.Target==t.Them.Leader.Uid);
    static void Pick(Table t,Piece? chosen)=>t.Do("select",a=>chosen==null?a.Targets is []:a.Target==chosen.Uid);

    public static void Run()
    {
        DonThreshold();
        BlockReactions();
        RandomDiscard();
        GatlingPower();
        PublicSearch();
        Modes();
    }

    static void DonThreshold()
    {
        foreach(int count in new[]{0,1,7,8,9,10}){
            var t=new Table(Leader);
            var pool=t.Us.Don!;
            if(count<10)pool.Move(t.S,0,"active","deck",pool.Ids("active").Skip(count).ToArray());
            if(count>=7){
                t.Do("attach",a=>a.Target==t.Us.Leader.Uid);
                pool.Move(t.S,0,"active","rested",pool.Ids("active").Take(2).ToArray());
            }
            int active=t.Us.Active;
            bool enabled=count==0 || count>=8;
            Check(t.Moves.Any(a=>a.Kind=="activate")==enabled,"Luffy counts active, rested and attached DON");
            if(!enabled)continue;
            t.Do("activate");
            Check(t.Moves.All(a=>a.Kind=="addDon") &&
                t.Moves.Select(a=>a.Amount).Order().SequenceEqual(count==10?[0]:new[]{0,1}),"up to one available DON");
            int take=count==10?0:1;
            t.Do("addDon",a=>a.Amount==take);
            Check(t.Us.Active==active+take && t.Us.Total==count+take && !t.Moves.Any(a=>a.Kind=="activate"),
                "only once even at eight or nine DON");
        }
    }

    static void BlockReactions()
    {
        var t=new Table();
        var guard=t.Spawn(t.Them,Blocker);
        var another=t.Spawn(t.Them,Blocker);
        var victim=t.Spawn(t.Them,Kid);
        var excluded=t.Spawn(t.Them,Kid);
        excluded.TurnPower=1000;
        t.Play(Luffy);
        var luffy=t.Us.Board.Single();
        Check(t.Moves.Any(a=>a.Kind=="attack" && a.Source==luffy.Uid),"Luffy has rush");
        Attack(t,t.Us.Leader);
        t.Do("block",a=>a.Source==guard.Uid);
        Check(t.S.Actor==0 && t.Moves.Any(a=>a.Target==victim.Uid) && !t.Moves.Any(a=>a.Target==excluded.Uid),
            "opponent blocking a different attacker can trigger Luffy, current power ≤8000");
        Pick(t,victim);
        Check(t.Them.Trash is [Kid] && t.S.Phase=="counter" && t.S.Fight?.To==guard.Uid,"KO another character");
        t.Do("resolve");Attack(t,luffy);t.Do("block",a=>a.Source==another.Uid);
        Check(t.S.Phase=="counter","no second KO on the same turn");

        t=new();
        guard=t.Spawn(t.Them,Blocker);
        t.Play(Luffy);Attack(t,t.Us.Board.Single());t.Do("block");
        Pick(t,guard);
        Check(t.S.Phase=="main" && t.S.Fight==null && t.Them.Trash is [Blocker],"removing blocker ends combat");

        t=new();
        t.Play(Luffy);Attack(t,t.Us.Board.Single());t.Do("pass");
        t.Them.Hand=["ST04-016"];
        t.Do("counterEvent");t.Do("returnDon");Pick(t,t.Them.Leader);
        Check(t.S.Phase=="counter" && !t.Us.Board.Single().Reacted,"counter event alone is not a block");
    }

    static void RandomDiscard()
    {
        string[] hand=["ST01-002","ST01-007","ST01-008","ST01-009","ST01-010","ST01-013","ST01-014"];
        static Table Begin(string[] cards,ulong seed)
        {
            var t=new Table();
            t.Them.Hand=[..cards];t.S.Random=seed;
            t.Play(Law);return t;
        }
        var below=Begin(hand[..6],11);
        below.Do("returnDon");below.Do("unmet");
        Check(below.Us.Total==9 && below.Them.Hand.Count==6 && below.Them.Trash.Count==0 && below.S.Random==11,
            "pay before checking opposing hand, do not roll below seven");
        var declined=Begin(hand,11);
        declined.Do("decline");
        Check(declined.Us.Total==10 && declined.Them.Hand.Count==7 && declined.S.Random==11,"no cost or roll if declined");

        string Pair(ulong seed)
        {
            var t=Begin(hand,seed);
            t.Do("returnDon");
            Check(t.Moves is [{Kind:"effect"}],"no player chooses hidden hand positions");
            t.S.Events.Clear();t.Do("effect");
            Check(t.Them.Hand.Count==5 && t.Them.Trash.Count==2 && t.S.Random!=seed &&
                t.Them.Hand.Concat(t.Them.Trash).Order().SequenceEqual(hand.Order()),"random removal without replacement");
            string publicView=View(t,0).GetRawText();
            Check(t.Them.Trash.All(id=>publicView.Contains(id,StringComparison.Ordinal)) &&
                t.Them.Hand.All(id=>!publicView.Contains(id,StringComparison.Ordinal)),"only discarded cards become public");
            return string.Join(",",t.Them.Trash);
        }
        Check(Pair(42)==Pair(42) && Enumerable.Range(1,8).Select(i=>Pair((ulong)i)).Distinct().Count()>1,
            "replaying a seed is deterministic, different seeds can remove different cards");
    }

    static void GatlingPower()
    {
        var t=new Table();
        var valid=t.Spawn(t.Them,Ace);
        t.Spawn(t.Them,Ace).TurnPower=1000;
        t.Play(Gatling);
        Check(t.Moves.Length==2 && t.Moves.Any(m=>m.Target==valid.Uid),"main KO uses current power ≤7000");
        Pick(t,valid);Check(t.Them.Trash is [Ace],"main KO resolves");
        foreach(bool choose in new[]{false,true}){
            t=new();t.Spawn(t.Us,Ace);
            t.S.Owner=1;t.S.Actor=0;t.S.Phase="trigger";t.S.RevealedToOwner=Gatling;
            t.Do("trigger");
            Check(t.Moves.Length==2 && t.Moves.All(a=>a.Target<0 || a.Target==t.Us.Leader.Uid),"trigger only targets leader");
            Pick(t,choose?t.Us.Leader:null);
            int Power()=>View(t,0).GetProperty("me").GetProperty("leader").GetProperty("power").GetInt32();
            int expected=choose?6000:5000;
            Check(Power()==expected,"trigger applies immediately");
            t.Do("end");
            Check(t.S.Owner==0 && Power()==expected,"persists on next own turn");
            t.Do("end");
            Check(t.S.Owner==1 && Power()==5000,"expires at end of own turn");
        }
    }

    static void PublicSearch()
    {
        var noDon=new Table(Uta);
        Attack(noDon,noDon.Us.Leader);
        Check(noDon.S.Phase=="block","Uta needs one attached DON");
        foreach(var (top,take) in new[]{(Film,true),(Film,false),(Other,false)}){
            var t=new Table(Uta);
            t.Us.Draw=["ST01-003",Hidden,top];
            t.Do("attach",a=>a.Target==t.Us.Leader.Uid);
            Attack(t,t.Us.Leader);
            t.S.Events.Clear();t.Do("effect");
            Check(t.Moves.All(a=>a.Kind=="search") && t.Moves.Any(a=>a.Amount==1)==(top==Film),
                "only FILM may be added and the attack waits");
            foreach(int viewer in new[]{0,1,-1}){
                string view=View(t,viewer).GetRawText();
                Check(view.Contains(top,StringComparison.Ordinal) && !view.Contains(Hidden,StringComparison.Ordinal),
                    "one revealed top card, never the next card");
            }
            t.Do("search",a=>a.Amount==(take?1:0));
            Check(t.S.Phase=="block" && t.Us.Draw[^1]==Hidden &&
                (take?t.Us.Hand is [Film] && t.Us.ShownHand is [Film]:t.Us.Hand.Count==0 && t.Us.Draw[0]==top),
                "take the revealed card or put it on bottom");
            t.Do("pass");t.Do("resolve");
            if(t.S.Phase=="trigger")t.Do("take");
            t.Play("ST11-005");Pick(t,t.Us.Leader);
            Attack(t,t.Us.Leader);
            Check(t.S.Phase=="block" && t.Us.Draw[^1]==Hidden,"readying Uta does not reset once per turn");
        }
    }

    static void Modes()
    {
        var wrong=new Table();wrong.Us.Hand=[Backlight];
        Check(!wrong.Moves.Any(a=>a.Kind=="play"),"Backlight checks Uta");
        foreach(int mode in new[]{1,2}){
            var t=new Table(Uta);
            var active=t.Spawn(t.Them,Ace);
            var rested=t.Spawn(t.Them,Ace,true);
            t.Spawn(t.Them,Ace).TurnCost=1;
            t.Spawn(t.Them,Ace,true).TurnCost=1;
            t.Play(Backlight);
            Check(t.Moves.All(m=>m.Kind=="mode") && t.Moves.Select(m=>m.Amount).Order().SequenceEqual([1,2]),
                "choose one mode before selecting targets");
            t.Do("mode",m=>m.Amount==mode);
            var target=mode==1?active:rested;
            Check(t.Moves.Length==2 && t.Moves.Single(m=>m.Target>=0).Target==target.Uid,
                "current cost ≤5 and posture specific to chosen mode");
            Pick(t,target);
            Check(t.S.Phase=="main" && t.Us.Active==8 && active.Rested==(mode==1) &&
                t.Them.Board.Contains(rested)==(mode==1) && t.Them.Trash.Count==mode-1,
                "only the chosen branch resolves, two DON paid once");
        }
    }
}
