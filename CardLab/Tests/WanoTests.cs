using System.Text.Json;
namespace CardLab;

internal static class WanoTests
{
    const string Otama="OP16-081", Kin="OP16-082", Oden="OP16-083", Child="OP16-084",
        Adult="OP16-085", Shinobu="OP16-087", Guard="OP16-088", Nami="OP16-091",
        Robin="OP16-092", Luffy="OP16-095", Wolf="OP16-096", Recover="OP16-097",
        Starter="OP16-098", Chains="OP16-099", Ground="OP14-096",
        Blocker="OP17-028", Shanks="OP17-022";

    static void Check(bool ok,string why)
    {
        if(!ok)throw new InvalidOperationException("Wano: "+why);
    }

    sealed class Table
    {
        public readonly State S;
        public readonly Referee R;
        public Side Us=>S.Sides[0];
        public Side Them=>S.Sides[1];

        public Table(Setup setup,int don=0,int owner=0)
        {
            S=new(){Owner=owner,Actor=owner,Turn=11,Phase="main"};
            R=new(setup.Cards.ToDictionary(c=>c.Id),S);
            Us.Leader=new(1,"OP16-079",0);
            Them.Leader=new(2,"OP17-020",0);
            Us.Draw=[Ground,Luffy,Kin,Guard];
            Them.Draw=[Shanks,Blocker,"OP17-029"];
            Us.Bind(new DonPool(0));Them.Bind(new DonPool(1));
            Us.Don!.Move(S,0,"deck","active",Enumerable.Range(1,don).ToArray());
        }
        public Piece Unit(Side side,string id,bool rested=false)
        {
            var u=new Piece(S.Next++,id,1){Pool=side.Don,Rested=rested};
            side.Board.Add(u);
            return u;
        }
        public Choice[] Options(string kind)=>R.Legal().Where(a=>a.Kind==kind).ToArray();
        public JsonElement View(int seat=0)=>JsonSerializer.SerializeToElement(
            R.Project(seat,0,false,R.Legal()),Wire.Json);
        public Choice Move(string kind,Func<Choice,bool>? filter=null)
        {
            var moves=R.Legal();
            Check(moves.DistinctBy(a=>a.Key).Count()==moves.Length,"duplicate choices for "+kind);
            var pick=moves.Where(a=>a.Kind==kind && (filter==null || filter(a))).ToArray();
            Check(pick.Length==1,$"expected one {kind} in {S.Phase}: "+string.Join(", ",moves.Select(a=>a.Key)));
            S.Events.Clear();
            R.Apply(Referee.Specify(pick[0],null));
            for(int seat=0;seat<2;seat++)S.Sides[seat].Don!.Audit(seat,S.Sides[seat]);
            return pick[0];
        }
        public void Play(string id)
        {
            Us.Hand.Add(id);
            Move("play",a=>a.Hand==Us.Hand.Count-1);
        }
        public void Activate(Piece u)=>Move("activate",a=>a.Source==u.Uid);
        public void Select(Piece u)=>Move("select",a=>a.Targets?.SequenceEqual([u.Uid])==true);
        public void Hit(Piece from,Piece to)=>Move("attack",a=>a.Source==from.Uid && a.Target==to.Uid);
        public void Main(int owner=0)=>Check(S.Phase=="main" && S.Owner==owner && S.Actor==owner &&
            S.Queue.Count==0 && S.Flow==null && S.Look==null && S.Fight==null,"expected main for "+owner);
        public void TrashOptions(string kind,params int[] choices)=>Check(
            Options(kind).Select(a=>a.Amount).Order().SequenceEqual(choices),kind+" eligibility");
    }

    public static void Run(Setup setup)
    {
        Search(setup);
        Exchange(setup);
        Momonosuke(setup);
        Yamato(setup);
        KnockedOut(setup);
        Events(setup);
        Counters(setup);
        Console.WriteLine("PASS Wano: search to trash, cost changes, revival, rush, unblockable, silence, counters");
    }

    static void Search(Setup setup)
    {
        foreach(string id in new[]{Kin,Nami}){
            var t=new Table(setup,4);
            string[] top=[Nami,Ground,Chains,Shinobu,Oden];
            int n=id==Nami?4:5;
            t.Us.Draw=[Guard,..top.Reverse()];
            t.Play(id);t.Move("effect");
            Check(t.View().GetProperty("me").GetProperty("search").Deserialize<string[]>()!.SequenceEqual(top[..n]),
                id+" search depth");
            foreach(int seat in new[]{1,-1})
                Check(!t.View(seat).GetRawText().Contains(Ground),id+" hidden top before choosing");
            if(id==Nami)t.TrashOptions("search",0,3,4);
            else t.TrashOptions("search",0,1,3,4,5);
            int pick=id==Nami?3:0;
            t.Move("search",a=>a.Amount==pick);
            t.Main();
            Check(t.Us.Draw.Count==6-n && t.Us.KnownBottom==0 && t.Us.Trash.Order().SequenceEqual(
                top[..n].Where((_,i)=>i+1!=pick).Order()),id+" all leftovers go to trash");
            Check(pick==0?t.Us.Hand.Count==0:t.Us.Hand.Single()==Chains,id+" take an event or skip");
            Check(top[..n].All(card=>t.View(1).GetRawText().Contains(card)),id+" public reveal and trash");
        }
    }

    static void Exchange(Setup setup)
    {
        foreach(string id in new[]{Oden,Robin}){
            var t=new Table(setup,5);
            t.Us.Hand=[Starter,Wolf,Adult,Chains];
            t.Play(id);
            Check(t.Options("discardCost").Select(x=>x.Hand).Order().SequenceEqual([1,2]) &&
                t.Options("decline").Length==1,id+" optional cost 8+ character only");
            t.Move("discardCost",a=>a.Hand==1);t.Move("effect");t.Main();
            Check(t.Us.Hand.SequenceEqual([Starter,Adult,Chains,Guard,Kin]) && t.Us.Trash.Single()==Wolf,
                id+" discard before drawing two");
            t.Move("end");t.Hit(t.Them.Leader,t.Us.Leader);
            Check(t.Options("block").Length==(id==Oden?1:0),id+" blocker keyword");
        }
    }

    static void Momonosuke(Setup setup)
    {
        // Q1376: no Momonosuke is needed for Shinobu's draw.
        var alone=new Table(setup,2);
        alone.Play(Shinobu);alone.Move("trashSelf");alone.Move("effect");alone.Move("select");alone.Main();
        Check(alone.Us.Hand.Single()==Guard && alone.Us.Trash.Single()==Shinobu,"optional boost");

        var t=new Table(setup,9);
        var child=t.Unit(t.Us,Child);
        var tama=t.Unit(t.Us,Otama);
        var enemy=t.Unit(t.Them,Blocker);
        t.Us.Trash=[Child,Adult,Guard,Ground,Shanks];
        Check(!t.Options("activate").Any(a=>a.Source==child.Uid),"Q1375 source cost below 20");
        t.Play(Shinobu);t.Move("trashSelf");t.Move("effect");
        Check(t.Options("select").Length==2,"only Momonosuke can receive +20 cost");
        t.Select(child);t.Main();
        t.Activate(tama);t.Move("restSelf");t.Select(enemy);t.Main();
        Check(tama.Rested && enemy.TurnPower==-2000,"Otama sees increased field cost");
        t.Activate(child);t.Move("trashSelf");
        t.TrashOptions("fromTrash",0,2);
        t.Move("fromTrash",a=>a.Amount==2);
        // The discarded Shinobu is now eligible. Neither copy of the child is.
        t.TrashOptions("fromTrash",0,2,5);
        t.Move("fromTrash",a=>a.Amount==2);t.Main();
        var revived=t.Us.Board.Where(u=>u.Id is Adult or Guard).ToArray();
        Check(revived.Length==2 && revived.All(u=>u.Rush && u.Born==t.S.Turn &&
            t.Options("attack").Any(a=>a.Source==u.Uid)),"both characters played from trash gain rush");
        Check(t.Us.Active==7 && t.Us.Rested==2,"effect plays do not pay printed costs");
        t.Move("end");
        Check(revived.All(u=>!u.Rush) && enemy.TurnPower==0,"turn effects expire");
        t.Hit(t.Them.Leader,t.Us.Leader);
        Check(t.Options("block").Length==2,"both revived characters can block");

        // SIM and English OP16-081 require an 8+ on our side. Japanese Q1374
        // also accepts an opponent's character alone. Pin the chosen reading.
        var low=new Table(setup,8);
        var own=low.Unit(low.Us,Otama);
        var opposing=low.Unit(low.Them,Shanks);
        low.Activate(own);low.Move("restSelf");low.Main();
        Check(own.Rested && opposing.TurnPower==0,"Otama paid but no friendly 8+ character");

        // Q1375: cost 20 is needed to pay. Nine DON are checked afterwards.
        var exact=low.Unit(low.Us,Child);
        exact.TurnCost=15;
        low.Us.Trash=[Adult];
        low.Activate(exact);low.Move("trashSelf");low.Main();
        Check(low.Us.Trash.SequenceEqual([Adult,Child]) && low.Us.Board.Single()==own,
            "eight DON allow paying but not playing the adult");
    }

    static void Yamato(Setup setup)
    {
        // Q1378: recovering nothing still allows playing a character from hand.
        foreach(bool recover in new[]{false,true}){
            var t=new Table(setup,6);
            t.Unit(t.Them,Blocker);
            t.Us.Trash=[Adult,Wolf,Recover,Luffy,Chains];
            if(!recover)t.Us.Hand.Add(Luffy);
            t.Play(Starter);t.Move("effect");t.Move("discard",a=>t.Us.Hand[a.Hand]==Guard);
            t.Activate(t.Us.Board.Single());t.Move("trashSelf");
            t.TrashOptions("fromTrash",0,2,3);
            t.Move("fromTrash",a=>a.Amount==3);
            t.TrashOptions("recover",0,3,5,6);
            t.Move("recover",a=>a.Amount==(recover?3:0));
            Check(t.Us.Hand.Single()==Luffy && t.Options("deploy").Length==2,"optional hand deployment");
            Check((t.Us.ShownHand?.Contains(Luffy)==true)==recover,"only recovered cards are public");
            t.Move("deploy",a=>a.Hand==0);
            var fromTrash=t.Us.Board.Single(u=>u.Id==Recover);
            var fromHand=t.Us.Board.Single(u=>u.Id==Luffy);
            t.Select(fromTrash);t.Main();
            Check(fromTrash.Rush && !fromHand.Rush && t.Options("attack").All(a=>a.Source!=fromHand.Uid),
                "rush depends on zone of entry");
            t.Hit(fromTrash,t.Them.Leader);
            Check(t.Options("block").Length==0,"Luffy grants unblockable");
        }
    }

    static void KnockedOut(Setup setup)
    {
        var t=new Table(setup);
        var wolf=t.Unit(t.Us,Wolf);
        t.Unit(t.Them,Blocker);
        t.Hit(wolf,t.Them.Leader);
        Check(t.Options("block").Length==0,"printed unblockable");

        t=new Table(setup,owner:1);
        t.Us.Trash=[Starter,Recover,Oden];
        t.Hit(t.Unit(t.Them,Shanks),t.Unit(t.Us,Wolf,true));
        t.Move("pass");t.Move("resolve");
        t.TrashOptions("fromTrash",0,1);
        t.Move("fromTrash",m=>m.Amount==1);t.Move("effect");t.Move("discard");t.Main(1);
        Check(t.Us.Board.Single().Id==Starter && t.Us.Trash.SequenceEqual([Recover,Oden,Wolf,Guard]),
            "KO plays only a 6 or lower Yamato and resolves its on-play effect");
    }

    static void Events(Setup setup)
    {
        var t=new Table(setup,7);
        var prior=t.Unit(t.Us,Otama);
        for(int i=0;i<4;i++)t.Unit(t.Us,Robin);
        t.Us.Draw=[Wolf,Ground,Adult,Chains,Guard,Recover];
        t.Play(Chains);t.Move("pay");t.Move("effect");
        Check(t.Us.Rested==7 && t.Us.Draw.Single()==Wolf && t.Us.Trash.Count==6,"one plus six then mill five");
        int slot=t.Us.Trash.IndexOf(Guard)+1;
        var replacements=t.Options("fromTrash").Where(a=>a.Amount!=0).ToArray();
        Check(slot>0 && replacements.All(a=>a.Amount==slot) && replacements.Select(a=>a.Target).Order()
            .SequenceEqual(t.Us.Board.Select(u=>u.Uid).Order()),"newly milled target and every replacement");
        t.Move("fromTrash",a=>a.Target==prior.Uid);t.Main();
        Check(t.Us.Board.Count==5 && t.Us.Board.Single(u=>u.Id==Guard).Rush &&
            t.Us.Trash.Contains(Otama) && !t.Us.Trash.Contains(Guard),"replacement preserves five slots");

        t=new Table(setup,7);
        t.Play(Chains);t.Move("pay");t.Move("effect");
        Check(t.Us.Draw.Count==0 && t.S.Winner==1 && t.R.Legal().Length==0,
            "empty deck ends the game before a character can be played");

        t=new Table(setup,3);
        var guard=t.Unit(t.Them,Blocker);
        t.Unit(t.Them,Kin); // 4 printed, 7 on the field.
        var five=t.Unit(t.Them,"OP17-031");
        t.Play(Ground);t.Move("pay");
        Check(t.Options("select").Select(a=>a.Target).Order().SequenceEqual([-1,guard.Uid,five.Uid]),
            "silence uses current field cost up to five");
        t.Select(guard);t.Hit(t.Us.Leader,t.Them.Leader);
        Check(t.Us.Rested==3 && t.Options("block").Length==0,"silenced blocker");
    }

    static void Counters(Setup setup)
    {
        foreach(string id in new[]{Ground,Chains}){
            var t=new Table(setup,1,1);
            t.Us.Hand.Add(id);
            if(id==Ground)t.Us.Trash=[Nami,Kin,Shinobu,Starter,Wolf,Guard,Otama,Luffy,Robin];
            t.Hit(t.Them.Leader,t.Us.Leader);t.Move("pass");t.Move("counterEvent");
            if(id==Ground){
                Check(t.Us.Trash.Count==10,"Q1154 Ground Death counts itself");
                t.Select(t.Us.Leader);
            }else t.Move("effect");
            int defense=t.View().GetProperty("battle").GetProperty("defensePower").GetInt32();
            Check(defense==(id==Ground?9000:8000) && t.Us.Rested==1,id+" battle power and fee");
            t.Move("resolve");t.Main(1);
            Check(t.Us.Leader.CombatPower==0,id+" boost expires");
        }
    }
}
