using System.Text.Json;
namespace CardLab;

// Small positions using the actual Shanks and Ace deck definitions. In particular
// the cards revealed by a search must not appear in the opponent's projection.
internal static class ExpandedGreenTests
{
    static void Check(bool ok,string why)
    {
        if(!ok)throw new InvalidOperationException("Shanks: "+why);
    }

    sealed class Table
    {
        public readonly State S=new(){Turn=11,Phase="main"};
        public readonly Referee R;
        public Side Green=>S.Sides[0];
        public Side Red=>S.Sides[1];
        readonly Dictionary<string,Card> cards;

        public Table(Setup setup,int owner=0)
        {
            cards=setup.Cards.ToDictionary(c=>c.Id);
            R=new(cards,S);
            S.Owner=S.Actor=owner;
            Green.Leader=new(1,"OP17-020",0);
            Red.Leader=new(2,"OP16-001",0);
            Green.Draw=["OP17-027","OP17-028","OP17-029"];
            Red.Draw=["OP16-004","OP17-006","OP16-017"];
            Green.Bind(new(0));
            Red.Bind(new(1));
        }

        public Piece Add(Side p,string id,bool down=false)
        {
            var u=new Piece(S.Next++,id,1){Rested=down,Pool=p.Don};
            p.Board.Add(u);
            return u;
        }

        public void Fund(int seat,int n)
        {
            var pool=S.Sides[seat].Don!;
            pool.Move(S,seat,"deck","active",pool.Ids("deck").Take(n).ToArray());
        }

        public void Play(string id,int spare=0)
        {
            var p=S.Sides[S.Actor];
            Fund(S.Actor,cards[id].Cost+spare);
            p.Hand.Add(id);
            Do("play",a=>a.Hand==p.Hand.Count-1);
        }

        public Choice[] Moves=>R.Legal();
        public void Do(string kind,Func<Choice,bool>? match=null)
        {
            var moves=Moves;
            Check(moves.DistinctBy(a=>a.Key).Count()==moves.Length,"duplicate action key");
            var chosen=moves.Where(a=>a.Kind==kind && (match==null || match(a))).ToArray();
            Check(chosen.Length==1,$"expected one {kind} in {S.Phase} for seat {S.Actor}, got {string.Join(", ",moves.Select(a=>a.Key))}");
            S.Events.Clear();
            var ids=chosen[0].Don is {} d?d.Eligible.TakeLast(d.Count).ToArray():null;
            R.Apply(Referee.Specify(chosen[0],ids));
            Green.Don!.Audit(0,Green);
            Red.Don!.Audit(1,Red);
        }
        public void Select(params Piece[] targets)=>Do("select",a=>a.Targets!=null &&
            a.Targets.Order().SequenceEqual(targets.Select(u=>u.Uid).Order()));
        public void Attack(Piece from,Piece to)=>Do("attack",a=>a.Source==from.Uid && a.Target==to.Uid);
        public void Main(int seat)=>Check(S.Actor==seat && S.Owner==seat && S.Phase=="main" && S.Fight==null &&
            S.Look==null && S.Loss==null && S.Flow==null && S.Queue.Count==0,"failed to resume main phase");
        public JsonElement View(int seat)=>JsonSerializer.SerializeToElement(R.Project(seat,0,false,Moves),Wire.Json);
        public int Power()=>View(0).GetProperty("me").GetProperty("leader").GetProperty("power").GetInt32();
    }

    public static void Run(Setup setup)
    {
        Search(setup);
        LuckyRoux(setup);
        Kinemon(setup);
        Oden(setup);
        LawBepo(setup);
        Counter(setup);
        Protection(setup);
    }

    static void Search(Setup setup)
    {
        // OP17-036 is an event, OP17-021 an ally, ST32-001 a miss. Positions
        // refer to individual cards from the top, even when the IDs coincide.
        foreach(var (id,depth,take) in new[]{("OP17-032",3,1),("OP17-033",3,2),("OP17-037",5,0),("OP17-037",5,4)}){
            var t=new Table(setup);
            string[] top=["OP17-036","OP17-021","ST32-001","OP17-032","OP17-036","ST32-002"];
            t.Green.Draw=top.Reverse().ToList();
            t.Play(id);
            t.Do("effect");
            var choices=t.Moves;
            Check(choices.All(a=>a.Kind=="search") && choices.Select(a=>a.Amount).Order()
                .SequenceEqual(depth==3?new[]{0,1,2}:new[]{0,1,2,4,5}),id+" search eligibility");
            Check(t.View(0).GetProperty("me").GetProperty("search").Deserialize<string[]>()!
                .SequenceEqual(top.Take(depth)),"owner sees all cards in deck order, including misses");
            void Hidden()
            {
                foreach(int seat in new[]{1,-1}){
                    var view=t.View(seat);
                    var green=view.GetProperty(seat==1?"other":"me");
                    Check(view.GetProperty("actions").GetArrayLength()==0 &&
                        new[]{"search","knownBottom","hand"}.All(field=>!green.TryGetProperty(field,out var cards) ||
                            cards.ValueKind==JsonValueKind.Null),"hidden zones or legal actions leaked");
                    Check(!view.GetRawText().Contains("ST32-001") && !view.GetRawText().Contains("ST32-002"),
                        "private search or bottom order leaked in events");
                }
            }
            Hidden();
            t.Do("search",a=>a.Amount==take);
            Hidden();
            var remaining=top.Take(depth).ToList();
            if(take>0){
                var found=remaining[take-1];
                remaining.RemoveAt(take-1);
                Check(t.Green.Hand.SequenceEqual([found]) && t.View(1).GetProperty("other")
                    .GetProperty("shownHand").Deserialize<string[]>()!.SequenceEqual([found]) &&
                    t.S.Events.Any(e=>e.Type=="found" && e.Audience<0 && e.Card==found),
                    "only selected card revealed and collected");
            }else Check(t.Green.Hand.Count==0 && t.Green.ShownHand==null,"search may take zero");
            // Choose a nontrivial order and check it from the future draw side.
            var order=new List<string>();
            while(remaining.Count>1){
                int n=remaining.Count;
                Check(t.Moves.All(a=>a.Kind=="bottom") && t.Moves.Select(a=>a.Amount).Order()
                    .SequenceEqual(Enumerable.Range(1,n)),"all remaining positions, no early exit");
                t.Do("bottom",a=>a.Amount==2);
                order.Add(remaining[1]);
                remaining.RemoveAt(1);
                Hidden();
            }
            t.Main(0);
            Check(t.View(0).GetProperty("me").GetProperty("knownBottom").Deserialize<string[]>()!
                .SequenceEqual(order.Concat(remaining)) &&
                t.Green.Draw.AsEnumerable().Reverse().SequenceEqual(top.Skip(depth).Concat(order).Concat(remaining)),
                "bottom order or untouched deck changed");
            Check(t.Green.Trash.Contains(id)==(id=="OP17-037"),"main event is spent once");
            if(take>0){
                t.Do("activate",a=>a.Hand==0);
                t.Select();
                t.Main(0);
                Check(t.Green.ShownHand==null && t.Green.Trash[^1]==top[take-1],"discard removes the public hand entry");
            }
        }
        var shortDeck=new Table(setup);
        shortDeck.Green.Draw=["ST32-001","ST32-002"];
        shortDeck.Play("OP17-032");
        shortDeck.Do("effect");
        shortDeck.Do("search");
        shortDeck.Do("bottom",a=>a.Amount==2);
        shortDeck.Main(0);
        Check(shortDeck.Green.Draw.SequenceEqual(["ST32-002","ST32-001"]),"short deck with no hit");
        var last=new Table(setup);
        last.Green.Draw=["OP17-021"];
        last.Play("OP17-037");
        last.Do("effect");
        last.Do("search",a=>a.Amount==1);
        Check(last.S.Winner==1 && last.S.Reason=="deckOut","removing last card by search loses the game");
    }

    static void LuckyRoux(Setup setup)
    {
        foreach(string mode in new[]{"decline","leader","unit","none","target"}){
            var t=new Table(setup,1);
            var roux=t.Add(t.Green,"OP17-033",mode=="target");
            var attacker=t.Add(t.Red,"OP16-004");
            var other=t.Add(t.Red,"OP17-006");
            t.Attack(attacker,mode=="target"?roux:t.Green.Leader);
            Check(t.S.Actor==0 && t.Moves.All(a=>a.Kind is "decline" or "trashSelf"),"trigger before block");
            if(mode=="decline"){
                t.Do("decline");
                Check(t.Green.Board.Contains(roux) && t.Green.Trash.Count==0,"declined sacrifice");
            }else{
                t.Do("trashSelf");
                Check(t.Green.Board.Count==0 && t.Green.Trash.SequenceEqual([roux.Id]) &&
                    !t.S.Events.Any(e=>e.Type=="ko"),"trash self is a cost, not KO");
                Check(t.Moves.Length==3 && t.Moves.All(a=>a.Kind=="select" && !a.Targets!.Contains(attacker.Uid)),
                    "only active enemy units or no target");
                if(mode=="unit")t.Select(other);
                else if(mode=="none")t.Select();
                else t.Select(t.Red.Leader);
                Check(other.Rested==(mode=="unit") && t.Red.Leader.Rested==(mode is "leader" or "target"),
                    "chosen enemy rested");
            }
            if(mode=="target")t.Main(1);
            else Check(t.S.Actor==0 && t.S.Phase=="block" && t.S.Fight?.From==attacker.Uid,"resume original attack");
        }
    }

    static void Kinemon(Setup setup)
    {
        foreach(string mode in new[]{"leader","don","decline","nonSlash"}){
            var t=new Table(setup);
            if(mode=="nonSlash")t.Green.Leader=new(1,"OP16-001",0){Pool=t.Green.Don};
            t.Play("ST32-001",1);
            Check(t.Moves.Count(a=>a.Kind=="restCost" && a.Cost==0)==(mode=="nonSlash"?0:1),
                "only a Slash leader, never the new character");
            if(mode=="decline"){
                t.Do("decline");
                t.Main(0);
                Check(t.Green.Active==1 && !t.Green.Leader.Rested && t.Green.Draw.Count==3,"declining stops draw");
                continue;
            }
            t.Do("restCost",a=>a.Cost==(mode=="leader"?0:1));
            Check(t.Green.Leader.Rested==(mode=="leader") && t.Green.Active==(mode=="leader"?1:0),"alternative cost");
            t.Do("effect");
            Check(t.Green.Hand.SequenceEqual(["OP17-029","OP17-028"]) && t.Moves.Length==2 &&
                t.Moves.All(a=>a.Kind=="discard"),"mandatory discard after drawing both");
            t.Do("discard",a=>a.Hand==1);
            t.Main(0);
            Check(t.Green.Hand.SequenceEqual(["OP17-029"]) && t.Green.Trash.SequenceEqual(["OP17-028"]) &&
                t.S.Events.Any(e=>e.Card=="OP17-028" && e.Audience<0),"discard visible");
        }
    }

    static void Oden(Setup setup)
    {
        var t=new Table(setup);
        var blocker=t.Add(t.Red,"OP16-017");
        var atLimit=t.Add(t.Red,"OP16-011",true);
        var expensive=t.Add(t.Red,"OP16-004");
        t.Red.Life.Add("OP17-006");
        t.Play("ST32-002");
        t.Do("effect");
        Check(t.Green.Hand.SequenceEqual(["OP17-029"]) && t.Moves.Length==3 &&
            t.Moves.Any(a=>a.Target==atLimit.Uid) && t.Moves.Any(a=>a.Targets is {Length:0}) &&
            t.Moves.All(a=>a.Kind=="select" && !a.Targets!.Contains(expensive.Uid)),"draw before printed cost limit");
        t.Select(blocker);
        t.Main(0);
        t.Attack(t.Green.Leader,t.Red.Leader);
        Check(!blocker.Rested && !t.Moves.Any(a=>a.Kind=="block"),"cannot rest to block");
        t.Do("pass");
        t.Do("resolve");
        t.Do("take");
        t.Do("end");
        t.Main(1);
        Check(!blocker.Rested && !t.Moves.Any(a=>a.Kind=="attack" && a.Source==blocker.Uid) &&
            t.Moves.Any(a=>a.Kind=="attack" && a.Source==expensive.Uid),"cannot rest to attack next turn");
        t.Do("end");
        t.Attack(t.Green.Leader,t.Red.Leader);
        Check(t.Moves.Any(a=>a.Kind=="block" && a.Source==blocker.Uid),"restriction expires after opponent end");
    }

    static void LawBepo(Setup setup)
    {
        // ST24 Q1007 also covers a board with no active enemy Characters.
        foreach(string mode in new[]{"second","already","skip","one"}){
            var t=new Table(setup);
            t.Red.Leader.Rested=true;
            var target=t.Add(t.Red,"OP16-017",mode is "already" or "skip");
            if(mode!="one")t.Add(t.Red,"OP16-004",true);
            t.Play("ST24-004");
            if(mode=="skip")t.Select();else t.Select(target);
            t.Do("effect");
            t.Main(0);
            int expected=mode=="one"?5000:7000;
            Check(target.Rested && target.Frozen==(mode!="skip") && t.Power()==expected,
                "post-rest count excludes leader and can freeze an already rested character");
            t.Do("end");
            Check(target.Rested==(mode!="skip") && !target.Frozen && t.Power()==expected,"freeze and duration");
            t.Do("end");
            Check(t.Power()==5000,"temporary leader bonus expired");
            t.Do("end");
            Check(!target.Rested,"only one missed refresh");
        }
    }

    static void Counter(Setup setup)
    {
        // After the printed fee has been paid, neither that DON nor a rested
        // leader can also be used to pay the optional additional cost.
        var exhausted=new Table(setup,1);
        exhausted.Fund(0,1);
        exhausted.Green.Leader.Rested=true;
        exhausted.Green.Hand.Add("OP17-037");
        exhausted.Attack(exhausted.Red.Leader,exhausted.Green.Leader);
        exhausted.Do("pass");
        exhausted.Do("counterEvent");
        Check(exhausted.Moves.Single().Kind=="decline","cannot spend the same DON twice");
        exhausted.Do("decline");
        Check(exhausted.S.Phase=="counter" && exhausted.Power()==5000,"no free counter power");

        foreach(string mode in new[]{"leader","other","none","decline"}){
            var t=new Table(setup,1);
            var ally=t.Add(t.Green,"ST32-001");
            t.Fund(0,2);
            t.Green.Hand.Add("OP17-037");
            t.Green.Life.Add("OP17-027");
            t.Attack(t.Red.Leader,t.Green.Leader);
            t.Do("pass");
            t.Do("counterEvent");
            Check(t.Green.Active==1 && t.Green.Trash.SequenceEqual(["OP17-037"]),"printed counter cost");
            if(mode=="decline")t.Do("decline");
            else{
                t.Do("restCost",a=>mode=="leader"?a.Cost==1:a.Target==ally.Uid);
                Check(t.Moves.Length==3 && t.Moves.All(a=>a.Kind=="select"),"counter targets leader, ally, or none");
                if(mode=="leader")t.Select(t.Green.Leader);
                else if(mode=="other")t.Select(ally);
                else t.Select();
            }
            Check(t.S.Phase=="counter" && t.S.Actor==0 && t.Power()==(mode=="leader"?8000:5000)
                && ally.CombatPower==(mode=="other"?3000:0),"combat boost stays on the selected card");
            Check(t.Green.Active==(mode=="leader"?0:1) && ally.Rested==(mode is "other" or "none"),"rest payment");
            t.Do("resolve");
            if(mode!="leader")t.Do("take");
            t.Main(1);
            Check(t.Green.Life.Count==(mode=="leader"?1:0) && t.Power()==5000 && ally.CombatPower==0,
                "counter only lasts this battle");
        }
    }

    static void Protection(Setup setup)
    {
        // OP17 Q1373–1375: Crone Oli can rest itself to save both cards
        // from a single opposing effect. A non-Red-Haired target still leaves.
        foreach(string mode in new[]{"both","decline","mixed","don","unrelated"}){
            var t=new Table(setup,1);
            var oli=t.Add(t.Green,"OP17-021");
            var second=t.Add(t.Green,mode is "mixed" or "unrelated"?"ST32-001":"OP17-032");
            t.Fund(0,1);
            t.Play("OP17-016");
            if(mode=="unrelated")t.Select(second);
            else{
                t.Select(oli,second);
                Check(t.S.Actor==0 && t.Moves.All(a=>a.Kind is "protect" or "decline"),"defender controls replacement");
                if(mode=="decline")t.Do("decline");
                else t.Do("protect",a=>mode=="don"?a.Cost==1:a.Target==oli.Uid);
            }
            t.Main(1);
            Check(t.Green.Board.Contains(oli)==(mode!="decline") && t.Green.Board.Contains(second)==(mode is "both" or "don"),
                "protection scope: "+mode);
            Check(oli.Rested==(mode is "both" or "mixed") && t.Green.Active==(mode=="don"?0:1),"pay once for simultaneous KO");
        }
        var battle=new Table(setup,1);
        battle.Add(battle.Green,"OP17-021");
        var victim=battle.Add(battle.Green,"OP17-032",true);
        battle.Attack(battle.Red.Leader,victim);
        battle.Do("pass");
        battle.Do("resolve");
        battle.Main(1);
        Check(battle.Green.Trash.SequenceEqual([victim.Id]),"battle KO bypasses protection");
    }
}
