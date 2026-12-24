using System.Text.Json;
namespace CardLab;

// Red/blue Ace against Shanks. The double-attack test borrows two other
// reviewed printings to exercise damage and life triggers in the same battle.
internal static class TwinTests
{
    const string Ace="OP13-002",Marco="PRB02-008",Whitebeard="OP13-042",Tax="OP08-043",
        Jozu="OP08-047",Otama="OP13-043",Yamato="OP13-054",Zoro="EB04-007",Uta="ST23-001",
        Event="ST22-015",Counter="OP17-017",Double="OP16-003",Trigger="OP16-019";

    static void Check(bool ok,string why)
    {
        if(!ok)throw new InvalidOperationException("Red/blue Ace: "+why);
    }

    sealed class Table
    {
        public readonly State S;
        public readonly Referee R;
        public Side Us=>S.Sides[0];
        public Side Them=>S.Sides[1];
        public Choice[] Moves=>R.Legal();
        readonly Dictionary<string,Card> cards;
        public Table(Setup setup,int owner=0,bool damageTest=false)
        {
            cards=setup.Cards.ToDictionary(c=>c.Id);
            if(damageTest)
                foreach(string id in new[]{Double,Trigger})cards[id]=CardLibrary.Current.Value.Ready[id];
            S=new(){Turn=11,Owner=owner,Actor=owner,Phase="main"};
            R=new(cards,S);
            Us.Leader=new(1,Ace,0);
            Them.Leader=new(2,"OP17-020",0);
            Us.Draw=[Event,Otama,Uta,Marco,Yamato];
            Them.Draw=["OP17-022","OP17-029","ST32-002"];
            Us.Bind(new(0));
            Them.Bind(new(1));
        }
        public Piece Add(Side side,string id,bool rested=false,bool fresh=false)
        {
            var u=new Piece(S.Next++,id,fresh?S.Turn:1){Rested=rested,Pool=side.Don};
            side.Board.Add(u);
            return u;
        }
        public void Fund(int n)=>Us.Don!.Move(S,0,"deck","active",Us.Don.Ids("deck").Take(n).ToArray());
        public void AttachLeader()
        {
            Fund(1);
            Us.Don!.Move(S,0,"active","attached",[1],target:Us.Leader.Uid);
        }
        public void Do(string kind,Func<Choice,bool>? match=null)
        {
            var all=Moves;
            var choices=all.Where(a=>a.Kind==kind && (match==null || match(a))).ToArray();
            Check(all.DistinctBy(a=>a.Key).Count()==all.Length,"duplicate action key");
            Check(choices.Length==1,$"expected {kind} during {S.Phase}, got {string.Join(", ",all.Select(a=>a.Key))}");
            var ids=choices[0].Don is {} d?d.Eligible.TakeLast(d.Count).ToArray():null;
            S.Events.Clear();
            R.Apply(Referee.Specify(choices[0],ids));
            Us.Don!.Audit(0,Us);
            Them.Don!.Audit(1,Them);
        }
        public void Play(string id)
        {
            Fund(cards[id].Cost);
            Us.Hand.Add(id);
            Do("play",a=>a.Hand==Us.Hand.Count-1);
        }
        public void Main(int owner=0)=>Check(S.Phase=="main" && S.Owner==owner && S.Actor==owner &&
            S.Fight==null && S.Flow==null && S.Queue.Count==0 && S.RevealedToOwner==null,"main phase not restored");
        public void Select(Piece? target=null)=>Do("select",a=>a.Targets!=null &&
            (target==null?a.Targets.Length==0:a.Targets.SequenceEqual([target.Uid])));
        public void Attack(Piece attacker,Piece target)=>Do("attack",a=>a.Source==attacker.Uid && a.Target==target.Uid);
        public void PassToCounter()
        {
            if(S.Phase=="effect")Do("decline",a=>a.Source==Us.Leader.Uid);
            Do("pass");
        }
        public JsonElement View()=>JsonSerializer.SerializeToElement(R.Project(0,0,false,Moves),Wire.Json);
        public int LeaderPower()=>View().GetProperty("me").GetProperty("leader").GetProperty("power").GetInt32();
    }

    public static void Run(Setup setup)
    {
        Check(setup.Cards.Single(c=>c.Id==Ace) is {Power:6000,Life:3},"leader stats");
        Damage(setup);
        Knockout(setup);
        Attachments(setup);
        WhitebeardEvent(setup);
        Bounce(setup);
        CounterEvent(setup);
        ZoroAndUta(setup);
    }

    static void Damage(Setup setup)
    {
        // Double Attack deals one or two available Life cards. A player only
        // loses to this hit if they already had no Life when damage began.
        foreach(int lives in new[]{0,1,2}){
            var t=new Table(setup,1,true);
            t.Add(t.Them,Double);
            t.AttachLeader();
            if(lives==2)t.Us.Life.Add(Jozu);
            if(lives>0)t.Us.Life.Add(Trigger);
            t.Attack(t.Them.Leader,t.Us.Leader);
            t.PassToCounter();
            t.Do("resolve");
            if(lives==0){
                Check(t.S.Winner==1 && t.S.Reason=="damage" && t.Moves.Length==0 && t.Us.Draw.Count==5,
                    "zero life ends battle before a damage draw");
                continue;
            }
            Check(t.S.Phase=="trigger" && t.Us.Draw.Count==5,"first trigger precedes Ace");
            t.Do("trigger");
            t.Do("effect");
            Check(t.LeaderPower()==7000 && t.Us.Trash.SequenceEqual([Trigger]) && t.Us.Draw.Count==5,
                "first trigger resolves before damage draw");
            if(lives==2){
                Check(t.S.Phase=="trigger" && t.S.RevealedToOwner==Jozu,"second life before Ace");
                t.Do("take");
            }
            Check(t.Moves.Single().Source==t.Us.Leader.Uid,"one delayed Ace activation");
            t.Do("effect");
            t.Main(1);
            Check(t.Us.Life.Count==0 && t.Us.Draw.Count==4 && t.Us.Hand.Count==lives &&
                t.Us.Hand.Last()==Yamato,"one draw for the whole damage sequence");
        }
    }

    static void Knockout(Setup setup)
    {
        var t=new Table(setup,1);
        t.AttachLeader();
        var marco=t.Add(t.Us,Marco,true);
        var first=t.Add(t.Them,"OP17-022");
        var second=t.Add(t.Them,"OP17-027");
        t.Us.Hand.Add(Jozu);
        t.Attack(first,marco);
        t.Do("discardCost");
        t.Select(first);
        Check(first.CombatPower==-2000 && t.Us.Hand.Count==0,"Ace penalty is combat-only");
        t.PassToCounter();
        t.Do("resolve");
        Check(t.Us.Trash.SequenceEqual([Jozu,Marco]) && first.CombatPower==0,"discard and battle KO");
        Check(t.Moves.Select(a=>a.Source).Order().SequenceEqual([t.Us.Leader.Uid,marco.Uid]),
            "Marco KO and attached Ace have separate triggers");
        t.Do("effect",a=>a.Source==marco.Uid);
        t.Do("effect",a=>a.Source==t.Us.Leader.Uid);
        t.Main(1);
        Check(t.Us.Hand.SequenceEqual([Yamato,Marco,Uta]),"Marco draws two, Ace draws one");
        t.Us.Life.Add(Otama);
        t.Attack(second,t.Us.Leader);
        Check(t.S.Phase=="block","once-per-turn attack reaction already spent");
        t.PassToCounter();
        t.Do("resolve");
        t.Do("take");
        t.Main(1);
        Check(t.Us.Draw.Count==2,"KO and damage share Ace's draw allowance");
    }

    static void Attachments(Setup setup)
    {
        var t=new Table(setup);
        var ally=t.Add(t.Us,Jozu);
        t.Play(Whitebeard);
        t.Do("effect");
        Check(t.Us.Hand.SequenceEqual([Yamato,Marco]) && t.Moves.All(a=>a.Kind=="discard"),"draw before discard");
        t.Do("discard",a=>a.Hand==0);
        Check(t.Moves.Length==3 && t.Moves.All(a=>a.Amount==0 || a.Target==t.Us.Leader.Uid),
            "first group of zero to two DON belongs to the leader");
        t.Do("attachRested",a=>a.Amount==2);
        Check(t.Moves.Length==5 && t.Moves.All(a=>a.Target!=t.Us.Leader.Uid),"one character for the other group");
        t.Do("attachRested",a=>a.Target==ally.Uid && a.Amount==2);
        t.Main();
        Check(t.Us.Leader.Attached==2 && ally.Attached==2 && t.Us.Rested==6 && t.Us.Total==10,
            "two DON per target, no extra payment");
        foreach(string id in new[]{Otama,Yamato}){
            var low=new Table(setup);
            low.Us.Life=[Otama,Marco,Uta];
            low.Play(id);
            low.Do("effect");
            if(id==Otama)low.Do("discard",a=>a.Hand==0);
            else{
                Check(low.Moves.Length==2,"Yamato only attaches to leader");
                low.Do("attachRested",a=>a.Target==low.Us.Leader.Uid);
            }
            low.Main();
            Check(low.Us.Draw.Count==3 && low.Us.Leader.Attached==(id==Yamato?1:0),"three life inclusive");
        }
    }

    static void WhitebeardEvent(Setup setup)
    {
        var empty=new Table(setup);
        empty.Play(Event);
        empty.Do("deploy");
        empty.Do("decline");
        empty.Main();
        Check(empty.LeaderPower()==6000 && empty.Us.Hand.Count==0,"no bonus without taking life");

        foreach(int side in new[]{0,1}){
            var t=new Table(setup);
            var old=t.Add(t.Them,"OP17-027");
            t.Us.Hand=[Tax,Whitebeard,Jozu];
            t.Us.Life=[Otama,Yamato,Marco];
            t.Play(Event);
            Check(t.Moves.Select(a=>a.Hand).Order().SequenceEqual([-1,0,1]),"only named Newgates deploy");
            t.Do("deploy",a=>a.Hand==0);
            Check(t.Moves.Length==3 && old.AttackTax==0,"choose top or bottom or decline before on-play");
            t.Do("takeLife",a=>a.Target==side);
            Check(t.Us.Life.Count==2 && t.Us.Hand.Last()==(side==1?Marco:Otama) &&
                t.S.Events.All(e=>e.Audience>=0 || e.Card==null),"selected life goes to hand privately");
            t.Do("effect");
            Check(t.LeaderPower()==8000 && old.AttackTax==0,"complete event before character effect");
            t.Do("effect");
            t.Main();
            Check(old.AttackTax==2,"life condition evaluated at resolution");
            t.Do("end");
            Check(t.Them.Hand.Count==1 && !t.Moves.Any(a=>a.Kind=="attack" && a.Source==old.Uid),
                "one card cannot pay an attack cost of two");
            var fresh=t.Add(t.Them,"OP17-022",fresh:true);
            Check(t.Moves.Any(a=>a.Kind=="attack" && a.Source==fresh.Uid) &&
                t.Moves.Any(a=>a.Kind=="attack" && a.Source==t.Them.Leader.Uid),"later Rush and leader untaxed");
            t.Them.Hand.Add("OP17-032");
            t.Attack(old,t.Us.Leader);
            Check(t.S.Actor==1 && t.S.Phase=="attackCost" && t.Moves.All(a=>a.Kind=="discard"),
                "finish the cost before opponent reactions");
            t.Do("discard",a=>a.Hand==1);
            Check(t.S.Phase=="attackCost" && t.S.Actor==1 && t.S.Fight==null,"one discard does not declare an attack");
            t.Do("discard");
            Check(t.Them.Hand.Count==0 && t.Them.Trash.Count==2 && t.S.Actor==0,"paid two cards");
            t.PassToCounter();
            t.Do("resolve");
            t.Do("take");
            t.Main(1);
            t.Do("end");
            Check(old.AttackTax==0 && t.LeaderPower()==6000,"event and restriction expired");
        }
    }

    static void Bounce(Setup setup)
    {
        foreach(bool friendly in new[]{true,false}){
            var t=new Table(setup);
            var ally=t.Add(t.Us,Marco);
            var protector=t.Add(t.Them,"OP17-021");
            var enemy=t.Add(t.Them,"OP17-032");
            var costly=t.Add(t.Them,"OP17-027");
            t.Play(Jozu);
            var self=t.Us.Board.Last();
            Check(!t.Moves.Any(a=>a.Target==self.Uid),"Jozu cannot return itself as cost");
            t.Do("returnCost",a=>a.Target==ally.Uid);
            Check(t.Us.Hand.SequenceEqual([Marco]) && !t.Moves.Any(a=>a.Target==costly.Uid),"return is not KO, limit six");
            t.Select(friendly?self:enemy);
            if(!friendly)t.Do("protect",a=>a.Target==protector.Uid);
            t.Main();
            Check(t.Us.Hand.Contains(Jozu)==friendly && t.Them.Board.Contains(enemy) && protector.Rested!=friendly,
                "self allowed for effect, enemy bounce allows replacement");
        }
    }

    static void CounterEvent(Setup setup)
    {
        var t=new Table(setup,1);
        var attacker=t.Add(t.Them,"OP17-027");
        var ally=t.Add(t.Us,Marco);
        var other=t.Add(t.Us,Zoro);
        t.Fund(1);
        t.Us.Hand.Add(Counter);
        t.Attack(attacker,t.Us.Leader);
        t.PassToCounter();
        t.Do("counterEvent");
        Check(t.Moves.Any(a=>a.Target==ally.Uid) && !t.Moves.Any(a=>a.Target==other.Uid),"Whitebeard trait union");
        t.Select(t.Us.Leader);
        t.Select(attacker);
        Check(t.Us.Hand.Count==0 && t.LeaderPower()==8000 && attacker.TurnPower==-2000,"both halves work on last card");
        t.Do("resolve");
        t.Main(1);
        Check(t.LeaderPower()==6000 && attacker.TurnPower==-2000,"defense expires before attack penalty");
        t.Do("end");
        Check(attacker.TurnPower==0,"attack penalty ends with turn");
    }

    static void ZoroAndUta(Setup setup)
    {
        var t=new Table(setup);
        var enemy=t.Add(t.Them,"OP17-027",true);
        t.Play(Zoro);
        t.Do("effect");
        var zoro=t.Us.Board.Single();
        t.Do("activate");
        t.Do("effect");
        Check(t.LeaderPower()==8000 && t.Moves.Single(a=>a.Kind=="attack" && a.Source==zoro.Uid).Target==enemy.Uid
            && !t.Moves.Any(a=>a.Kind=="activate"),"Zoro gains temporary character-only Rush once");
        t.Fund(2);
        t.Us.Hand.Add(Uta);
        Check(!t.Moves.Any(a=>a.Kind=="play"),"9000 does not qualify for Uta discount");
        t.Add(t.Us,Whitebeard);
        t.Do("play");
        Check(t.Us.Active==0 && t.Us.Board.Last().Id==Uta,"discount applies at 10000 or higher");
    }
}
