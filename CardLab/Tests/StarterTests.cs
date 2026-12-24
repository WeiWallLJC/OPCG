using System.Text.Json;
namespace CardLab;

internal static class StarterTests
{
    const string Usopp="ST01-002",Karoo="ST01-003",Sanji="ST01-004",Jinbe="ST01-005",
        Chopper="ST01-006",Brook="ST01-011",Luffy="ST01-012",Zoro="ST01-013",
        Guard="ST01-014",Pistol="ST01-015",Jambe="ST01-016",Sunny="ST01-017",
        Urouge="ST02-003",Bege="ST02-004",Killer="ST02-005",Koby="ST02-006",
        Bonney="ST02-007",Apoo="ST02-008",Hawkins="ST02-010",Heat="ST02-011",
        Kid="ST02-013",Drake="ST02-014",Scalpel="ST02-015",Sword="ST02-017";

    static void Check(bool ok,string reason)
    {
        if(!ok)throw new InvalidOperationException("Starter: "+reason);
    }

    sealed class Table
    {
        public readonly State S;
        public readonly Referee R;
        public Side Red=>S.Sides[0];
        public Side Green=>S.Sides[1];

        public Table(Setup setup,int owner=0,int red=0,int green=0)
        {
            S=new(){Phase="main",Turn=11,Owner=owner,Actor=owner};
            R=new(setup.Cards.ToDictionary(x=>x.Id),S);
            Red.Leader=new(1,"ST01-001",0);Green.Leader=new(2,"ST02-001",0);
            Red.Draw=[Karoo,Chopper];Green.Draw=[Bege,Heat];
            for(int i=0;i<2;i++){
                var pool=new DonPool(i);
                S.Sides[i].Bind(pool);
                pool.Move(S,i,"deck","active",pool.Ids("deck").Take(i==0?red:green).ToArray());
            }
        }
        public Piece Unit(Side side,string id,bool rested=false)
        {
            var u=new Piece(S.Next++,id,1){Pool=side.Don,Rested=rested};
            side.Board.Add(u);
            return u;
        }
        public Choice[] Options(string kind)=>R.Legal().Where(x=>x.Kind==kind).ToArray();
        public void Move(string kind,Func<Choice,bool>? match=null,params int[] don)
        {
            var all=R.Legal();
            Check(all.DistinctBy(x=>x.Key).Count()==all.Length,"duplicate action key");
            var picks=all.Where(x=>x.Kind==kind && (match==null || match(x))).ToArray();
            Check(picks.Length==1,$"expected one {kind} in {S.Phase}: "+string.Join(", ",all.Select(x=>x.Key)));
            S.Events.Clear();
            R.Apply(Referee.Specify(picks[0],don.Length==0?null:don));
            Red.Don!.Audit(0,Red);Green.Don!.Audit(1,Green);
        }
        public void Play(string id){
            var p=S.Sides[S.Actor];
            p.Hand.Add(id);
            Move("play",m=>m.Hand==p.Hand.Count-1);
        }
        public void Attach(Piece u)=>Move("attach",m=>m.Target==u.Uid);
        public void Activate(Piece u)=>Move("activate",m=>m.Source==u.Uid);
        public void Hit(Piece u,Piece target)=>Move("attack",m=>m.Source==u.Uid && m.Target==target.Uid);
        public void Select(Piece u)=>Move("select",m=>m.Targets?.SequenceEqual([u.Uid])==true);
        public void Targets(params Piece[] units)=>Check(Options("select").Select(m=>m.Target).Order()
            .SequenceEqual(units.Select(u=>u.Uid).Append(-1).Order()),"wrong selectable targets");
        public void Damage(string life){
            int attacker=S.Owner;
            var other=S.Sides[1-attacker];
            other.Life.Add(life);
            Hit(S.Sides[attacker].Leader,other.Leader);Move("pass");Move("resolve");
            Check(S.Phase=="trigger" && S.Actor==1-attacker && S.RevealedToOwner==life,"life decision");
        }
        public int Power(Piece u){
            var view=JsonSerializer.SerializeToElement(R.Project(0,0,false,R.Legal()),Wire.Json);
            return new[]{"me","other"}.Select(key=>view.GetProperty(key)).SelectMany(side=>
                side.GetProperty("board").EnumerateArray().Prepend(side.GetProperty("leader")))
                .Single(x=>x.GetProperty("uid").GetInt32()==u.Uid).GetProperty("power").GetInt32();
        }
        public void Main(int seat)=>Check(S.Actor==seat && S.Owner==seat && S.Phase=="main" &&
            S.Queue.Count==0 && S.Flow==null && S.Fight==null && S.Look==null,"expected main for "+seat);
    }

    public static void Run(Setup setup)
    {
        RestedDon(setup);
        Blocking(setup);
        RedBuffs(setup);
        Removal(setup);
        Life(setup);
        Costs(setup);
        GreenPowers(setup);
        Battle(setup);
        Console.WriteLine("PASS starter: DON, timing, combat, paid effects, triggers, power and blockers");
    }

    static void RestedDon(Setup setup)
    {
        var t=new Table(setup,red:4);
        var zoro=t.Unit(t.Red,Zoro);
        t.Play(Sanji);
        var sanji=t.Red.Board.Single(u=>u.Id==Sanji);
        Check(!t.Options("attack").Any(a=>a.Source==sanji.Uid),"Sanji needs two attached DON");
        t.Activate(t.Red.Leader);
        t.Move("attachRested",a=>a.Target==zoro.Uid,2);
        Check(t.Power(zoro)==7000 && !t.Options("activate").Any(a=>a.Source==t.Red.Leader.Uid),
            "Zoro printed bonus and leader once per turn");
        t.Play(Brook);
        var picks=t.Options("attachRested").Where(a=>a.Target==sanji.Uid);
        Check(picks.Select(a=>a.Amount).Order().SequenceEqual([1,2]),"one or two DON to one target");
        t.Move("attachRested",a=>a.Target==sanji.Uid && a.Amount==2,4,1);
        Check(t.Red.Don!.Ids("attached",sanji.Uid).SequenceEqual([4,1]) &&
            t.Options("attack").Any(a=>a.Source==sanji.Uid),"Brook grants immediate Sanji rush");
        t.Move("end");t.Main(1);
        Check(t.Power(zoro)==6000,"Zoro keeps only his printed bonus during the opponent turn");
    }

    static void Blocking(Setup setup)
    {
        var t=new Table(setup,red:2);
        var usopp=t.Unit(t.Red,Usopp);
        var small=t.Unit(t.Green,Bege);var large=t.Unit(t.Green,Kid);
        large.TurnPower=-2000;
        t.Attach(usopp);t.Attach(usopp);t.Hit(usopp,t.Green.Leader);t.Move("effect");
        Check(t.Options("block").Single().Source==small.Uid,"Usopp prohibits blockers at exactly 5000");
        t.Move("block");t.Move("resolve");
        t.Hit(t.Red.Leader,t.Green.Leader);
        Check(t.Options("block").Single().Source==large.Uid,"Usopp restriction expires with battle");

        foreach(int don in new[]{1,2}){
            t=new Table(setup,red:5+don);t.Unit(t.Green,Bege);
            t.Play(Luffy);var luffy=t.Red.Board.Single();
            for(int i=0;i<don;i++)t.Attach(luffy);
            t.Hit(luffy,t.Green.Leader);
            Check(t.Options("block").Length==2-don,"Luffy rush and two-DON block threshold");
        }

        t=new Table(setup,red:1);t.Unit(t.Green,Bege);
        t.Play(Jambe);t.Select(t.Red.Leader);
        t.Hit(t.Red.Leader,t.Green.Leader);
        Check(t.Options("block").Length==0,"Diable Jambe can protect a leader attack");
    }

    static void RedBuffs(Setup setup)
    {
        var t=new Table(setup,red:3);
        var jinbe=t.Unit(t.Red,Jinbe);
        var other=t.Unit(t.Red,Karoo);
        t.Play(Sunny);var stage=t.Red.Stage!;
        t.Activate(stage);t.Move("restSelf");t.Targets(t.Red.Leader,jinbe);t.Select(jinbe);
        t.Attach(jinbe);t.Hit(jinbe,t.Green.Leader);
        t.Targets(t.Red.Leader,other);t.Select(t.Red.Leader);
        Check(stage.Rested && t.Power(t.Red.Leader)==6000 && t.Power(jinbe)==7000,
            "Sunny boosts Straw Hats and Jinbe must choose someone else");

        t=new Table(setup,owner:1,red:1);
        t.Red.Hand=[Guard];t.Hit(t.Green.Leader,t.Red.Leader);t.Move("pass");t.Move("counterEvent");
        t.Select(t.Red.Leader);Check(t.Power(t.Red.Leader)==8000,"Guard Point battle boost");
        t.Move("resolve");t.Main(1);Check(t.Power(t.Red.Leader)==5000,"battle boost expires");
        t=new Table(setup,owner:1);t.Damage(Guard);t.Move("trigger");t.Select(t.Red.Leader);t.Main(1);
        Check(t.Power(t.Red.Leader)==6000,"Guard Point trigger boost");
        t.Move("end");Check(t.Power(t.Red.Leader)==5000,"trigger boost expires at turn end");
    }

    static void Removal(Setup setup)
    {
        foreach(bool fromLife in new[]{false,true}){
            var t=new Table(setup,owner:fromLife?1:0,red:4);
            var low=t.Unit(t.Green,Kid);low.TurnPower=-1000;
            var high=t.Unit(t.Green,Hawkins);high.TurnPower=1000;
            if(fromLife){t.Damage(Pistol);t.Move("trigger");}else t.Play(Pistol);
            t.Targets(low);t.Select(low);
            Check(t.Green.Board.Single()==high && t.Red.Rested==(fromLife?0:4),
                "Pistol checks current power, free only from life");
        }
        var d=new Table(setup,owner:1);
        var small=d.Unit(d.Green,Bege);d.Unit(d.Green,Kid);d.Unit(d.Green,Killer);
        d.Damage(Jambe);d.Move("trigger");d.Targets(small);d.Select(small);
        Check(d.Green.Trash.Single()==Bege,"trigger only knocks out an eligible blocker");

        var sword=new Table(setup,owner:1,green:2);
        var active=sword.Unit(sword.Red,Karoo);sword.Unit(sword.Red,Jinbe,true);
        sword.Play(Sword);sword.Targets(active);sword.Select(active);sword.Main(1);
        Check(active.Rested && sword.Green.Rested==2,"Straw Sword paid main action");
    }

    static void Life(Setup setup)
    {
        var t=new Table(setup,owner:1);
        t.Damage(Usopp);t.Move("trigger");t.Main(1);
        Check(t.Red.Board.Single().Id==Usopp && t.Red.Trash.Count==0,"trigger enters directly");

        t=new Table(setup);
        var victim=t.Unit(t.Red,Jinbe,true);t.Unit(t.Red,Karoo);t.Unit(t.Red,Luffy,true);
        var replace=t.Unit(t.Green,Bege);
        for(int i=0;i<4;i++)t.Unit(t.Green,Heat);
        t.Damage(Killer);
        Check(t.Options("trigger").Select(a=>a.Target).Order().SequenceEqual(t.Green.Board.Select(u=>u.Uid).Order()),
            "full board gives each replacement for the trigger");
        t.Move("trigger",a=>a.Target==replace.Uid);t.Targets(victim);t.Select(victim);t.Main(0);
        Check(t.Green.Board.Count==5 && t.Green.Trash.Single()==Bege && t.Green.Board.Any(u=>u.Id==Killer) &&
            t.Red.Trash.Single()==Jinbe,"Killer on-play after replacement");

        t=new Table(setup);
        t.Green.Hand=[Urouge,Heat,Killer,Scalpel];
        t.Damage(Sword);t.Move("trigger");
        Check(t.Options("deploy").Select(a=>a.Hand).Order().SequenceEqual([-1,0]),
            "Straw Sword needs a cheap Supernovas permanent");
        t.Move("deploy",a=>a.Hand==0);t.Main(0);
        Check(t.Green.Board.Single().Id==Urouge && t.Green.Trash.Single()==Sword,"free deployment");

        // No Supernovas stage in the supplied lists. Exercise the generic
        // permanent path with a test-only stage, without changing any print.
        var stage=new Card("TEST-STAGE",CardKind.Stage,["Green"],Cost:2,Traits:["Supernovas"]);
        t=new Table(setup with {Cards=[..setup.Cards,stage]});
        t.Green.Hand=[stage.Id];t.Green.Stage=new(t.S.Next++,stage.Id,1){Pool=t.Green.Don};
        int previous=t.Green.Stage!.Uid;
        t.Damage(Sword);t.Move("trigger");t.Move("deploy",a=>a.Hand==0);t.Main(0);
        Check(t.Green.Stage is {} current && current.Id==stage.Id && current.Uid!=previous &&
            t.Green.Board.Count==0 && t.Green.Trash.Contains(stage.Id),"stage replacement uses the stage slot");
    }

    static void Costs(Setup setup)
    {
        var t=new Table(setup,owner:1,green:6);
        var leader=t.Green.Leader;leader.Rested=true;t.Green.Hand=[Scalpel,Heat];
        t.Activate(leader);t.Move("decline");t.Main(1);
        Check(t.Green.Active==6 && t.Green.Hand.Count==2 && leader.Rested,"canceled payment keeps both resources");
        t.Activate(leader);t.Move("discardCost",a=>a.Hand==0);t.Move("readySelf");t.Main(1);
        Check(!leader.Rested && t.Green.Rested==3 && t.Green.Trash.Single()==Scalpel,"Kid pays a card plus three DON");
        leader.Rested=true;
        Check(!t.Options("activate").Any(a=>a.Source==leader.Uid),"Kid is once per turn even with enough resources");

        t=new Table(setup,owner:1,green:2);
        var bonney=t.Unit(t.Green,Bonney);
        t.Green.Draw=[Koby,Heat,Bege,Urouge,Scalpel,Koby];
        t.Activate(bonney);t.Move("restSelf");t.Move("effect");
        Check(bonney.Rested && t.Green.Rested==1 && t.Options("search").Select(a=>a.Amount).Order()
            .SequenceEqual([0,2,3,4]),"Bonney pays both costs and may find an event");
        t.Move("search",a=>a.Amount==2);
        for(int i=0;i<3;i++)t.Move("bottom",a=>a.Amount==1);
        t.Main(1);
        Check(t.Green.Hand.Single()==Scalpel && t.Green.KnownBottom==4,"search and order leftovers");
        bonney.Rested=false;
        Check(t.Options("activate").Any(a=>a.Source==bonney.Uid),"Bonney may activate again if readied");
    }

    static void GreenPowers(Setup setup)
    {
        var t=new Table(setup,owner:1,green:2);
        var urouge=t.Unit(t.Green,Urouge);var drake=t.Unit(t.Green,Drake);
        t.Attach(urouge);t.Attach(drake);
        Check(t.Power(urouge)==4000,"two characters do not satisfy Urouge");
        var navy=t.Unit(t.Green,Koby);var other=t.Unit(t.Green,Heat);
        Check(t.Power(urouge)==6000 && t.Power(t.Green.Leader)==5000,"Drake needs to be rested");
        drake.Rested=true;
        Check(t.Power(drake)==7000 && t.Power(urouge)==7000 && t.Power(navy)==7000 &&
            t.Power(t.Green.Leader)==6000 && t.Power(other)==4000,"Drake buffs matching units only once");
        t.Move("end");t.Main(0);
        Check(t.Power(drake)==5000 && t.Power(urouge)==5000 && t.Power(t.Green.Leader)==5000,
            "Urouge still gains power in the opponent turn, Drake does not");
    }

    static void Battle(Setup setup)
    {
        var t=new Table(setup,owner:1,green:1,red:3);
        var apoo=t.Unit(t.Green,Apoo);
        t.Attach(apoo);t.Hit(apoo,t.Red.Leader);
        Check(t.Options("restDon").Select(a=>a.Amount).Order().SequenceEqual([0,1,2,3]),"Apoo chooses enemy DON");
        t.Move("restDon",a=>a.Amount==2);
        Check(t.Red.Don!.Ids("rested").SequenceEqual([2]) && t.S.Phase=="block","rest chosen DON before blocking");

        // Q67–68: compare against the final target. A blocker counts even if
        // the attack began against a leader and the attacker loses the battle.
        t=new Table(setup,owner:1,green:1);
        var hawkins=t.Unit(t.Green,Hawkins);
        var blocker=t.Unit(t.Red,Chopper);blocker.TurnPower=7000;
        t.Attach(hawkins);t.Hit(hawkins,t.Red.Leader);t.Move("block");t.Move("resolve");
        t.Move("readySelf");t.Main(1);
        Check(!hawkins.Rested && t.Red.Board.Contains(blocker),"Hawkins readies even without a KO");
        t.Hit(hawkins,blocker);t.Move("pass");t.Move("resolve");t.Main(1);
        Check(hawkins.Rested,"Hawkins can only ready once");

        t=new Table(setup,owner:1,green:1);
        var kid=t.Unit(t.Green,Kid,true);var noDon=t.Unit(t.Green,Kid,true);
        t.Attach(kid);t.Move("end");t.Move("readySelf");t.Main(0);
        Check(!kid.Rested && noDon.Rested,"Kid end-of-turn readiness needs attached DON");
        t.Hit(t.Red.Leader,t.Green.Leader);Check(t.Options("block").Single().Source==kid.Uid,"readied Kid blocks");
    }
}
