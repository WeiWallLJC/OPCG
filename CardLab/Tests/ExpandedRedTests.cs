using System.Text.Json;
namespace CardLab;

// Partial positions use the reviewed cards and the same action windows as a real game.
internal static class ExpandedRedTests
{
    const string Garp="OP13-016", Ace="OP16-118", Ship="OP16-021", Thatch="OP16-005",
        Luffy="OP16-015", Marco="OP16-014", Vista="OP16-011", Newgate="OP16-003",
        Emperor="OP17-005", Goodbye="OP16-020", Destroy="OP17-018",
        Curiel="OP16-004", Oars="OP16-017", Rakuyo="OP17-016";

    static void Check(bool ok,string why)
    {
        if(!ok)throw new InvalidOperationException("Red: "+why);
    }

    sealed class Table
    {
        public readonly State S;
        public readonly Referee R;
        public Side Red=>S.Sides[0];
        public Side Green=>S.Sides[1];

        public Table(Setup setup,int owner=0,string leader="OP16-001")
        {
            S=new(){Turn=11,Phase="main",Actor=owner,Owner=owner};
            R=new(setup.Cards.ToDictionary(c=>c.Id),S);
            Red.Leader=new(1,leader,0);
            Green.Leader=new(2,"OP17-020",0);
            Red.Draw.AddRange([Curiel,Rakuyo,Oars]);
            Green.Draw.AddRange(["OP17-022","OP17-028","OP17-036"]);
            Red.Bind(new DonPool(0));
            Green.Bind(new DonPool(1));
        }

        public void Give(int n,string zone="active",int seat=0)
        {
            var pool=S.Sides[seat].Don!;
            pool.Move(S,seat,"deck",zone,pool.Ids("deck").Take(n).ToArray());
        }

        public Piece Unit(Side side,string id,bool rested=false)
        {
            var u=new Piece(S.Next++,id,1){Rested=rested,Pool=side.Don};
            side.Board.Add(u);
            return u;
        }

        public JsonElement View(int seat=0)=>JsonSerializer.SerializeToElement(
            R.Project(seat,0,false,R.Legal()),Wire.Json);

        public int Power(Piece unit)
        {
            var view=View();
            foreach(string side in new[]{"me","other"}){
                var p=view.GetProperty(side);
                foreach(var u in p.GetProperty("board").EnumerateArray().Prepend(p.GetProperty("leader")))
                    if(u.GetProperty("uid").GetInt32()==unit.Uid)return u.GetProperty("power").GetInt32();
            }
            throw new Exception("Missing unit "+unit.Id);
        }

        public Choice[] Options(string kind)=>R.Legal().Where(m=>m.Kind==kind).ToArray();
        public Choice Move(string kind,Func<Choice,bool>? match=null,int[]? don=null)
        {
            var legal=R.Legal();
            Check(legal.DistinctBy(x=>x.Key).Count()==legal.Length,"duplicate key in "+S.Phase);
            var options=legal.Where(x=>x.Kind==kind && (match==null || match(x))).ToArray();
            Check(options.Length==1,$"expected one {kind} during {S.Phase}, got {options.Length}: "+
                string.Join(", ",legal.Select(x=>x.Key)));
            S.Events.Clear();
            R.Apply(Referee.Specify(options[0],don));
            for(int i=0;i<2;i++)S.Sides[i].Don!.Audit(i,S.Sides[i]);
            return options[0];
        }

        public Choice Play(string card)
        {
            var p=S.Sides[S.Actor];
            p.Hand.Add(card);
            return Move("play",m=>m.Hand==p.Hand.Count-1);
        }

        public void Hit(Piece attacker,Piece defender)=>
            Move("attack",a=>a.Source==attacker.Uid && a.Target==defender.Uid);

        public void Select(params Piece[] targets)=>
            Move("select",a=>a.Targets!=null && a.Targets.Order().SequenceEqual(targets.Select(u=>u.Uid).Order()));

        public void Main(int who=0)=>Check(S.Phase=="main" && S.Owner==who && S.Actor==who &&
            S.Queue.Count==0 && S.Flow==null,"expected main, got "+S.Phase);
    }

    public static void Run(Setup setup)
    {
        Searches(setup);
        AceCounters(setup);
        Costs(setup);
        VistaEffects(setup);
        NewgateEffects(setup);
        LuffyDefense(setup);
        HandPrivacy(setup);
        EventModes(setup);
        Protection(setup);
        Console.WriteLine("PASS red deck: searches, hand effects, costs, timing, events, stage, replacement");
    }

    static void Searches(Setup setup)
    {
        // Distinct top cards expose off-by-one errors and accidental disclosure in events or labels.
        void Test(string source,string[] top,int[] allowed,int take,bool ko=false)
        {
            var t=new Table(setup,ko?1:0);
            t.Red.Draw=[Curiel,..top.Reverse()];
            if(ko){
                var ace=t.Unit(t.Red,Ace,true);
                t.Hit(t.Unit(t.Green,"OP17-022"),ace);
                t.Move("pass");t.Move("resolve");
                Check(t.Red.Trash.SequenceEqual([Ace]),"Ace KO opens the second search timing");
            }else{
                t.Give(5);
                t.Play(source);
            }
            t.Move("effect");
            Check(t.S.Actor==0 && t.Options("search").Select(a=>a.Amount).Order().SequenceEqual(allowed),
                source+" search choices");
            void Privacy(int revealed,bool requireReveal=false)
            {
                foreach(int seat in new[]{-1,1}){
                    string view=t.View(seat).GetRawText();
                    for(int i=0;i<top.Length;i++){
                        if(i+1==revealed && !requireReveal)continue;
                        Check(view.Contains(top[i],StringComparison.Ordinal)==(i+1==revealed),source+" visibility of "+top[i]);
                    }
                }
            }
            Privacy(0);
            Check(t.View().GetProperty("me").GetProperty("search").Deserialize<string[]>()!.SequenceEqual(top),
                source+" owner sees every top card in draw order, including ineligible cards");
            t.Move("search",a=>a.Amount==take);
            int revealed=source==Ship?0:take;
            Privacy(revealed,true);
            var rest=top.ToList();
            if(take>0)rest.RemoveAt(take-1);
            var ordered=new List<string>();
            while(rest.Count>1){
                int n=rest.Count==2?1:2;
                Check(t.Options("bottom").Length==rest.Count,source+" bottom permutations");
                t.Move("bottom",a=>a.Amount==n);
                ordered.Add(rest[n-1]);rest.RemoveAt(n-1);
                Privacy(revealed);
            }
            ordered.AddRange(rest);
            t.Main(ko?1:0);
            Check(t.Red.Draw.SequenceEqual(ordered.AsEnumerable().Reverse().Append(Curiel)),
                source+" bottom order must match subsequent draw order");
            Check(take==0?t.Red.Hand.Count==0:t.Red.Hand.Single()==top[take-1],source+" card taken");
            var me=t.View().GetProperty("me");
            Check(!me.TryGetProperty("search",out _) &&
                me.GetProperty("knownBottom").Deserialize<string[]>()!.SequenceEqual(ordered),
                source+" search closes with the chosen bottom order visible to owner");
            Check(!t.View(1).GetProperty("other").TryGetProperty("knownBottom",out _) &&
                !t.View(-1).GetProperty("me").TryGetProperty("knownBottom",out _),source+" private bottom order");
            if(source!=Ship)return;
            var stage=t.Red.Stage!;
            var target=t.Unit(t.Red,Rakuyo);
            t.Give(1,"rested");
            t.Move("activate",a=>a.Source==stage.Uid);
            t.Move("trashSelf");
            var options=t.Options("attachRested");
            Check(options.Any(a=>a.Target==t.Red.Leader.Uid) && options.Any(a=>a.Target<0),
                "stage may attach to leader or none");
            t.Move("attachRested",a=>a.Target==target.Uid,[6]);
            t.Main();
            Check(t.Red.Stage==null && t.Red.Trash.Single()==Ship && t.Red.Don!.Ids("attached",target.Uid)
                .SequenceEqual([6]) && t.Red.Rested==1,"trash stage and attach the chosen rested DON");
        }
        Test(Garp,[Ship,Rakuyo,Goodbye,Luffy],[0,2,4],2);
        Test(Ace,[Garp,Ship,Luffy,Oars,Destroy],[0,2,3,4,5],3);
        Test(Ace,[Garp,Ship,Luffy,Oars,Destroy],[0,2,3,4,5],0,true);
        Test(Ship,[Garp,Goodbye,Luffy],[0,1,2,3],1);
        foreach(string id in new[]{Ship,Garp}){
            var wrong=new Table(setup,leader:"OP17-020");
            wrong.Give(1);wrong.Play(id);wrong.Main();
            Check(wrong.Red.Draw.Count==3 && wrong.Red.Hand.Count==0,id+" wrong leader");
        }
        var last=new Table(setup);
        last.Red.Draw=[Rakuyo];last.Give(1);last.Play(Garp);last.Move("effect");
        Check(last.S.Winner<0 && last.Options("search").Length==2,"looking at last card keeps it in deck");
        last.Move("search",a=>a.Amount==1);
        Check(last.S.Winner==1 && last.S.Reason=="deckOut","taking last card loses immediately");
    }

    static void AceCounters(Setup setup)
    {
        var t=new Table(setup,1);
        t.Unit(t.Red,Ace);t.Unit(t.Red,Ace);
        t.Red.Hand.AddRange([Oars,Vista,Newgate,Garp]);
        var mine=t.View().GetProperty("me");
        Check(mine.GetProperty("handCounters").Deserialize<int[]>()!.SequenceEqual([2000,2000,0,1000]) &&
            !t.View(1).GetProperty("other").TryGetProperty("handCounters",out _),"private effective hand counters");
        t.Hit(t.Green.Leader,t.Red.Leader);t.Move("pass");
        var counters=t.Options("counter").OrderBy(a=>a.Hand).Select(a=>(a.Hand,a.Amount));
        Check(counters.SequenceEqual([(0,2000),(1,2000),(3,1000)]),
            "Ace overrides only exact 8000 counters, including blank counters, without stacking");
        t.Move("counter",a=>a.Hand==1);
        Check(t.S.Fight?.Boost==2000 && t.Red.Trash.Single()==Vista,"use effective counter at resolution");
    }

    static void Costs(Setup setup)
    {
        var t=new Table(setup);
        t.Give(10);t.Red.Hand.Add(Thatch);
        t.Unit(t.Green,Curiel);
        t.Unit(t.Red,"OP17-022");
        var ally=t.Unit(t.Red,Oars);
        Check(t.Options("play").Single().Cost==8,"Thatch ignores enemy, unrelated trait and weakened ally");
        for(int i=0;i<4;i++)t.Move("attach",a=>a.Target==ally.Uid);
        Check(t.View().GetProperty("me").GetProperty("handCosts")[0].GetInt32()==5 &&
            !t.View(1).GetProperty("other").TryGetProperty("handCosts",out _),"private discounted cost");
        Check(t.Move("play").Cost==5 && t.Red.Active==1,"Thatch checks effective 8000 on a subordinate");
        t.Move("end");t.Hit(t.Green.Leader,t.Red.Leader);
        Check(t.Options("block").Any(a=>a.Source==t.Red.Board.Last().Uid),"Thatch blocker");

        t=new Table(setup);
        t.Give(10);t.Red.Hand.Add(Emperor);
        var enemy=t.Unit(t.Green,"OP17-022");
        enemy.TurnPower=-3000;
        Check(t.Options("play").Single().Cost==10,"opposing character below 10000");
        enemy.TurnPower=-2000;
        Check(t.Move("play").Cost==6 && t.Red.Active==4,"opposing character at 10000");
        t.Move("effect");
        Check(t.Power(t.Red.Leader)==8000,"Newgate leader base this turn");
        t.Move("end");
        Check(t.Power(t.Red.Leader)==8000,"Newgate leader base persists on opponent turn");
        t.Move("end");
        Check(t.Power(t.Red.Leader)==5000,"Newgate leader base expires at opponent end");
    }

    static void VistaEffects(Setup setup)
    {
        var t=new Table(setup);
        t.Give(6);t.Red.Hand.AddRange([Emperor,Curiel]);
        t.Play(Vista);
        Check(t.Options("reveal").Single().Targets!.SequenceEqual([1]),"Vista only reveals exact 8000");
        t.Move("reveal");
        Check(t.Red.Hand.SequenceEqual([Emperor,Curiel]) && t.View(1).GetRawText().Contains(Curiel) &&
            !t.View(1).GetRawText().Contains(Emperor),"reveal is public and retains the card");
        t.Move("effect");t.Main();
        Check(t.Red.Hand.SequenceEqual([Emperor,Curiel,Oars]),"Vista draws one");

        foreach(bool attached in new[]{false,true}){
            t=new Table(setup);
            var vista=t.Unit(t.Red,Vista);
            var a=t.Unit(t.Green,Garp);a.TurnPower=4000;
            var b=t.Unit(t.Green,Rakuyo,true);
            var high=t.Unit(t.Green,"OP17-028");high.TurnPower=-2000;
            if(attached){t.Give(1);t.Move("attach",x=>x.Target==vista.Uid);}
            t.Hit(vista,t.Green.Leader);
            if(attached){
                Check(t.Options("select").Length==4,"Vista uses base power and at most two targets");
                t.Select(a,b);
            }
            Check(t.S.Phase=="block" && t.Green.Board.Count==(attached?1:3) && t.Green.Board.Contains(high),
                "Vista attack effect requires DON and resolves before blocking");
        }
    }

    static void NewgateEffects(Setup setup)
    {
        var t=new Table(setup);
        t.Give(8);t.Red.Hand.AddRange([Curiel,Emperor,Vista,Oars]);
        var enemy=t.Unit(t.Green,"OP17-022");
        t.Green.Life.AddRange(["OP17-028","OP17-036"]);
        t.Play(Newgate);
        var pairs=t.Options("reveal").Select(a=>string.Join(",",a.Targets!.Order())).Order();
        Check(pairs.SequenceEqual(["0,2","0,3","2,3"]),"two distinct 8000 characters, unordered");
        t.Move("reveal",a=>a.Targets!.SequenceEqual([0,2]));
        Check(t.Red.Hand.Count==4 && t.View(1).GetRawText().Contains(Vista) &&
            t.View(1).GetRawText().Contains(Curiel),"both revealed cards stay in hand");
        t.Select(enemy);
        Check(t.Power(enemy)==6000 && t.Power(t.Red.Leader)==7000,"temporary reduction and leader aura");
        t.Hit(t.Red.Leader,t.Green.Leader);t.Move("pass");t.Move("resolve");
        t.Move("take");t.Move("take");t.Main();
        Check(t.Green.Life.Count==0,"leader gains double attack");
        t.Move("end");
        Check(t.Power(enemy)==12000 && t.Power(t.Red.Leader)==5000,"Newgate expires on opposing turn");
    }

    static void LuffyDefense(Setup setup)
    {
        var wrong=new Table(setup,leader:"OP17-020");
        wrong.Give(6);
        Check(wrong.Play(Luffy).Cost==4,"discount requires Ace leader");
        var t=new Table(setup);
        t.Give(2);t.Give(3,"rested");t.Red.Hand.Add(Luffy);
        Check(t.Options("play").Length==0,"no discount at 5 total DON");
        t.Give(1,"rested");
        Check(t.Move("play").Cost==2,"all 6 DON on field count");
        var luffy=t.Red.Board.Single();
        t.Red.Hand.AddRange([Newgate,Curiel]);
        t.Move("end");t.Hit(t.Green.Leader,t.Red.Leader);
        Check(t.Options("discardCost").Single().Hand==1 && t.Options("decline").Length==1,
            "opponent attack optional exact 8000 discard before block");
        t.Move("discardCost");t.Move("effect");
        Check(t.Power(luffy)==7000 && t.Power(t.Red.Leader)==7000 && t.Red.Trash.Single()==Curiel,
            "both base powers change");
        t.Move("pass");t.Move("resolve");t.Main(1);
        Check(t.Power(luffy)==7000 && t.Power(t.Red.Leader)==7000,"base change survives combat");
        t.Move("end");
        Check(t.Power(luffy)==6000 && t.Power(t.Red.Leader)==5000,"base change expires at end of turn");
    }

    static void HandPrivacy(Setup setup)
    {
        // Swapping private hand slots cannot change either public projection.
        Table Position(bool swap,bool discard){
            var t=new Table(setup,discard?1:0);
            t.Red.Hand=[Curiel,Emperor];
            if(swap)t.Red.Hand.Reverse();
            if(discard){
                t.Unit(t.Red,Luffy);
                t.Hit(t.Green.Leader,t.Red.Leader);
                t.Move("discardCost");
            }else{
                t.Give(6);t.Play(Vista);t.Move("reveal");
            }
            return t;
        }
        foreach(bool discard in new[]{false,true}){
            var a=Position(false,discard);
            var b=Position(true,discard);
            foreach(int seat in new[]{-1,1}){
                string view=a.View(seat).GetRawText();
                Check(view==b.View(seat).GetRawText() && view.Contains(Curiel) && !view.Contains(Emperor),
                    (discard?"discard":"reveal")+" leaked the position of a card in hand");
            }
        }
    }

    static void EventModes(Setup setup)
    {
        var t=new Table(setup);
        t.Give(1);t.Red.Hand.AddRange([Curiel,Garp]);
        Check(t.Play(Goodbye).Cost==0,"zero printed cost");
        Check(t.Move("reveal").Cost==1 && t.Red.Rested==1,"reveal and one DON are a single cost");
        t.Move("effect");t.Main();
        Check(t.Red.Hand.SequenceEqual([Curiel,Garp,Oars]) && t.Red.Trash.Single()==Goodbye,"event draws one");

        t=new Table(setup);
        t.Give(3);
        var stage=t.Green.Stage=new(t.S.Next++,Ship,1){Pool=t.Green.Don};
        Check(t.Play(Destroy).Cost==1 && t.Move("pay").Cost==2,"additional DON on top of event cost");
        t.Move("stageKO",m=>m.Target==stage.Uid);t.Main();
        Check(t.Red.Rested==3 && t.Green.Stage==null && t.Green.Trash.Single()==Ship,"target opposing stage");

        t=new Table(setup,1);
        t.Give(1);t.Red.Hand.Add(Destroy);
        t.Unit(t.Red,Curiel);
        t.Unit(t.Red,Ace).TurnPower=4000;
        t.Hit(t.Green.Leader,t.Red.Leader);t.Move("pass");
        Check(t.Options("counterEvent").Length==0,"two 8000 base characters required despite temporary bonus");

        foreach(string id in new[]{Goodbye,Destroy}){
            t=new Table(setup,1);
            if(id==Destroy){
                t.Give(1);
                t.Unit(t.Red,Curiel);
                t.Unit(t.Red,Oars); // Current power 4000, base power 8000.
            }
            t.Red.Hand.AddRange([id,Garp]);
            t.Hit(t.Green.Leader,t.Red.Leader);t.Move("pass");
            Check(t.Move("counterEvent").Cost==(id==Goodbye?0:1),"printed counter fee");
            if(id==Goodbye){
                Check(t.Move("discardCost").Hand==0 && t.Red.Trash.SequenceEqual([Goodbye,Garp]),
                    "discard a different hand card after using event");
            }
            t.Select(t.Red.Leader);
            Check(t.S.Phase=="counter" && t.S.Fight?.Boost==(id==Goodbye?3000:4000),"event combat value");
            t.Move("resolve");t.Main(1);
            Check(t.Power(t.Red.Leader)==5000,"counter expires after combat");
        }
    }

    static void Protection(Setup setup)
    {
        // OP16-014 FAQ Q1341: Marco can replace simultaneous removal including himself.
        foreach(bool protect in new[]{false,true}){
            var t=new Table(setup,1);
            var ally=t.Unit(t.Red,Oars,true);
            var marco=t.Unit(t.Red,Marco,true);
            t.Red.Hand.AddRange([Newgate,Vista]);
            t.Give(7,seat:1);
            t.Play("OP17-036");t.Move("pay");t.Select();t.Select(ally,marco);
            Check(t.S.Actor==0,"defending seat chooses removal replacement");
            t.Move(protect?"protect":"decline");
            Check(t.Red.Board.Contains(ally)==protect && !t.Red.Board.Contains(marco),
                "replacement saves ally but still KOs Marco");
            if(protect){
                Check(t.Move("discardCost").Hand==1,"Marco revival requires exact 8000");
                t.Move("effect");
                var revived=t.Red.Board.Single(u=>u.Id==Marco);
                Check(revived.Uid!=marco.Uid && !revived.Rested && revived.Born==t.S.Turn &&
                    t.Red.Trash.Single()==Vista,"Marco reenters from trash as new unit");
            }else{
                t.Move("decline");
                Check(t.Red.Trash.Count==2 && t.Red.Hand.Count==2,"decline revival");
            }
            t.Main(1);
        }
    }
}
