namespace CardLab;

// Small controlled board states using real catalog definitions. No card is
// rewritten to make a condition pass. All transitions go through legal moves.
internal static class DuelTests
{
    static void Check(bool ok, string why)
    {
        if (!ok) throw new InvalidOperationException("Duel: " + why);
    }

    sealed class Table
    {
        public readonly State S = new() { Turn=11, Phase="main" };
        public readonly Referee R;
        public Side Us => S.Sides[0];
        public Side Them => S.Sides[1];
        readonly Dictionary<string,Card> cards;

        public Table(Setup setup, bool red=false)
        {
            cards=setup.Cards.ToDictionary(c=>c.Id);
            R=new(cards,S);
            Us.Leader=new(1,red?"OP16-001":"OP17-020",0);
            Them.Leader=new(2,red?"OP17-020":"OP16-001",0);
            Us.Draw.AddRange(["OP16-004","OP01-036","OP17-006"]);
            Them.Draw.AddRange(["OP01-036","OP01-043"]);
        }

        public Piece Add(Side side,string id,bool rested=false,bool fresh=false)
        {
            var u=new Piece(S.Next++,id,fresh?S.Turn:1) { Rested=rested };
            side.Board.Add(u);
            return u;
        }

        public void Play(string kind)
        {
            var moves=R.Legal().Where(m=>m.Kind==kind).ToArray();
            Check(moves.Length==1,$"expected unique {kind} during {S.Phase}");
            R.Apply(moves[0]);
        }

        public Piece Deploy(string id)
        {
            Us.Active=cards[id].Cost;
            Us.Hand.Add(id);
            Play("play");
            Check(Us.Active==0 && Us.Rested==cards[id].Cost,id+" cost");
            return Us.Board.Single(u=>u.Id==id);
        }

        public void Main(int seat=0) =>
            Check(S.Phase=="main" && S.Actor==seat && S.Owner==seat &&
                S.Flow==null && S.Queue.Count==0,"incomplete effect or wrong priority");

        Choice[] Window(string kind)
        {
            var moves=R.Legal();
            Check(S.Actor==0 && S.Phase is "effect" or "pending" && moves.Length>0 &&
                moves.All(m=>m.Kind==kind) && moves.DistinctBy(m=>m.Key).Count()==moves.Length,
                $"expected only {kind} in effect window, got {S.Phase} / {string.Join(',',moves.Select(m=>m.Kind))}");
            return moves;
        }

        public void Draw()
        {
            var top=Us.Draw[^1];
            var n=Us.Draw.Count;
            R.Apply(Window("effect").Single());
            Check(Us.Hand.Single()==top && Us.Draw.Count==n-1,"draw exactly one before targets");
        }

        public void Don(int max,int n)
        {
            var moves=Window("select");
            Check(moves.Select(m=>m.Amount).Order().SequenceEqual(Enumerable.Range(0,max+1)),"DON choices");
            int total=Us.Total;
            R.Apply(moves.Single(m=>m.Amount==n));
            Check(Us.Active==n && Us.Total==total,"restand preserves DON");
        }

        // Compare the complete powerset up to the cap, normalized by UID.
        // A pair must not appear twice in opposite orders, even for identical IDs.
        public void Select(int max,Piece[] eligible,params Piece[] chosen)
        {
            static string Key(IEnumerable<int> group) => string.Join(",",group.Order());
            var wanted=Enumerable.Range(0,1<<eligible.Length)
                .Select(bits=>eligible.Where((_,i)=>(bits&(1<<i))!=0).Select(p=>p.Uid).ToArray())
                .Where(ids=>ids.Length<=max).Select(Key).Order().ToArray();
            var moves=Window("select");
            Check(moves.All(m=>m.Targets!=null),"missing explicit target set");
            var actual=moves.Select(m=>Key(m.Targets!)).Order().ToArray();
            Check(actual.SequenceEqual(wanted),"legal target combinations: expected ["+
                string.Join(";",wanted)+"], got ["+string.Join(";",actual)+"]");
            R.Apply(moves.Single(m=>Key(m.Targets!)==Key(chosen.Select(p=>p.Uid))));
        }
    }

    public static void Run()
    {
        var setup=DuelCatalog.Build(Program.Table,false);
        var printed=setup.Cards.Single(c=>c.Id=="OP17-022");
        var enter=printed.Abilities!.Single(a=>a.When==Timing.Played);
        foreach(var invalid in new[]{enter with {DonCost=1},enter with {Optional=true},
                                      enter with {MinAttached=1},enter with {MaxHand=0}})
        {
            try{Effects.Validate(printed,invalid);}
            catch(RuleException e) when(e.Code=="effect_plan"){continue;}
            throw new InvalidOperationException("Duel: ignored requirement on a queued effect");
        }
        Shanks(setup);
        Beckman(setup);
        BonkPunch(setup);
        Hongo(setup);
        Yasopp(setup);
        Rakuyo(setup);
        Ace(setup);
        Freeze(setup);
        PassivePower(setup);
        MainEvent(setup);
        CounterEvent(setup);
    }

    static void Freeze(Setup setup)
    {
        foreach(bool discard in new[]{false,true})
        {
            var t=new Table(setup);
            var target=t.Add(t.Them,"OP16-004",true);
            t.Add(t.Them,"OP17-006");
            t.Add(t.Us,"OP01-045",true);
            Choice[] Costs()=>t.R.Legal().Where(m=>m.Kind=="activate" && m.Source==t.Us.Leader.Uid).ToArray();
            Check(Costs().Length==0,"no payment available");
            t.Us.Hand.AddRange(["OP01-036","OP01-043"]);
            Check(Costs().Select(c=>c.Hand).Order().SequenceEqual([0,1]),"one discard option per hand slot");
            t.Us.Active=1;
            var legal=Costs();
            Check(legal.Length==3 && legal.Count(c=>c.Cost==1 && c.Hand<0)==1,"either DON or discard");
            t.R.Apply(legal.Single(c=>c.Hand==(discard?1:-1)));
            if(discard)
            {
                Check(t.Us.Active==1 && t.Us.Rested==0 && t.Us.Hand.Single()=="OP01-036" &&
                    t.Us.Trash.Single()=="OP01-043","discard instead of paying DON");
                Check(t.S.Events.Any(e=>e.Type=="discard" && e.Audience==-1 && e.Card=="OP01-043"),
                    "discard must be public");
            }
            else Check(t.Us.Active==0 && t.Us.Rested==1 && t.Us.Hand.Count==2 && t.Us.Trash.Count==0,
                "payment preserves hand");
            t.Select(1,[target],target);
            t.Main();
            Check(target.Frozen && Costs().Length==0,"freeze is once per turn");
            t.Them.Draw.Add("OP16-004"); // permit both opposing refreshes
            t.Play("end");
            t.Main(1);
            Check(target.Rested && !target.Frozen,"freeze suppresses only the next refresh");
            t.Play("end");
            t.Main();
            Check(Costs().Length>0,"leader can activate on next turn");
            t.Play("end");
            t.Main(1);
            Check(!target.Rested && !target.Frozen,"ordinary second refresh");
        }
    }

    static void PassivePower(Setup setup)
    {
        var t=new Table(setup,true);
        var unit=t.Add(t.Us,"OP16-017");
        int Power()=>t.R.Legal().Single(m=>m.Kind=="attack" && m.Source==unit.Uid &&
            m.Target==t.Them.Leader.Uid).Amount;
        t.Add(t.Them,"P-123");
        t.Add(t.Us,"OP16-004");
        t.Add(t.Us,"OP17-022");
        Check(Power()==4000,"wrong side, insufficient cost and unrelated trait cannot restore power");
        var ally=t.Deploy("P-123");
        Check(Power()==8000,"power restored immediately while ally is present");
        t.Play("end");
        t.Play("end");
        t.Main();
        t.Add(t.Us,"OP17-016");
        t.Us.Hand.Add("OP16-004");
        t.R.Apply(t.R.Legal().Single(m=>m.Kind=="replace" && m.Target==ally.Uid &&
            m.Hand==t.Us.Hand.Count-1));
        Check(Power()==4000,"passive reevaluated after ally leaves");
    }

    static void MainEvent(Setup setup)
    {
        foreach(int available in new[]{6,7,8})
        {
            var t=new Table(setup);
            t.Us.Hand.Add("OP17-036");
            t.Us.Active=available;
            var fresh=t.Add(t.Them,"OP17-016");
            var down=t.Add(t.Them,"OP16-017",true);
            var high=t.Add(t.Them,"OP16-004",true);
            t.Play("play");
            Check(t.Us.Rested==1 && t.Us.Trash.Single()=="OP17-036" && t.Us.Hand.Count==0,
                "event printed cost precedes optional payment");
            var pending=t.R.Legal();
            Check(pending.Count(m=>m.Kind=="decline")==1 &&
                pending.Count(m=>m.Kind=="pay" && m.Cost==6)==(available>=7?1:0) &&
                pending.Length==(available>=7?2:1),"additional cost and no interleaved main action");
            if(available==6 || available==8)
            {
                t.Play("decline");
                t.Main();
                Check(t.Us.Active==available-1 && !fresh.Rested && t.Them.Board.Count==3,
                    "declining stops both later instructions");
                continue;
            }
            t.Play("pay");
            Check(t.Us.Active==0 && t.Us.Rested==7,"total cost of one plus six");
            t.Select(1,[fresh],fresh);
            Check(fresh.Rested,"rest resolved before selecting KO targets");
            t.Select(2,[fresh,down],fresh,down);
            t.Main();
            Check(t.Them.Board.Single()==high && t.Them.Trash.Count==2,
                "KO can include the newly rested unit but not the expensive one");
        }
    }

    static void CounterEvent(Setup setup)
    {
        foreach(string choice in new[]{"none","different","leader","character","nonShanks"})
        {
            var t=new Table(setup,true);
            var shanks=t.Add(t.Them,"OP17-022",true);
            var other=t.Add(t.Them,"OP01-036",true);
            var defender=choice switch{"character"=>shanks,"nonShanks"=>other,_=>t.Them.Leader};
            t.Them.Hand.Add("OP17-036");
            t.Them.Life.Add("OP01-045");
            t.R.Apply(t.R.Legal().Single(m=>m.Kind=="attack" && m.Target==defender.Uid));
            t.Play("pass");
            Check(t.R.Legal().All(m=>m.Kind!="counterEvent"),"no DON for event");
            t.Them.Active=1;
            var options=t.R.Legal().Where(m=>m.Kind=="counterEvent").ToArray();
            Check(options.Select(m=>m.Target).Order().SequenceEqual([-1,t.Them.Leader.Uid,shanks.Uid]) &&
                options.All(m=>m.Cost==1 && m.Amount==(m.Target<0?0:4000)),
                "only Shanks on own field or zero targets");
            int pick=choice switch{
                "none"=>-1, "different" or "character"=>shanks.Uid, _=>t.Them.Leader.Uid
            };
            t.R.Apply(options.Single(m=>m.Target==pick));
            Check(t.Them.Hand.Count==0 && t.Them.Active==0 && t.Them.Rested==1 &&
                t.Them.Trash.Single()=="OP17-036","counter paid even with no target");
            Check(t.S.Fight?.Boost==(pick==defender.Uid?4000:0) && defender.CombatPower==0,
                "unrelated target does not increase defending power");
            if(choice=="different")Check(shanks.CombatPower==4000,"secondary target receives battle bonus");
            t.Play("resolve");
            if(choice is "none" or "different")t.Play("take");
            t.Main();
            Check(t.Them.Life.Count==(choice is "none" or "different"?0:1) &&
                t.Them.Board.Contains(other)==(choice!="nonShanks") &&
                t.Them.Units().All(u=>u.CombatPower==0),"counter outcome and expiration");
        }
    }

    static void Shanks(Setup setup)
    {
        foreach (int n in new[]{0,1,2})
        {
            var t=new Table(setup);
            var ours=t.Add(t.Us,"OP01-043");
            t.Add(t.Them,"OP16-004");
            t.Add(t.Them,"OP17-006",true);
            t.Add(t.Them,"OP17-016");
            var shanks=t.Deploy("OP17-022");
            t.Don(2,n);
            if (t.S.Phase!="main") t.R.Apply(t.R.Legal().Single());
            t.Main();
            Check(t.Them.Board.All(x=>x.Rested) && !t.Them.Leader.Rested && !ours.Rested,"all enemy characters only");
            Check(t.R.Legal().Any(m=>m.Kind=="attack" && m.Source==shanks.Uid &&
                m.Target==t.Them.Leader.Uid),"full rush can attack leader");
        }
    }

    static void Beckman(Setup setup)
    {
        for(int n=0;n<=2;n++)
        {
            var t=new Table(setup);
            Piece[] options=[t.Add(t.Them,"OP16-004"),t.Add(t.Them,"OP16-004"),t.Add(t.Them,"OP17-006")];
            var prior=t.Add(t.Them,"OP17-016",true);
            var source=t.Deploy("OP17-027");
            t.Draw();
            Check(options.All(u=>!u.Rested),"no rest before choice");
            t.Select(2,options,options[..n]);
            t.Main();
            var attacks=t.R.Legal().Where(m=>m.Kind=="attack" && m.Source==source.Uid).Select(m=>m.Target);
            Check(attacks.Order().SequenceEqual(options[..n].Append(prior).Select(u=>u.Uid).Order()),
                "character-only rush cannot target leader or active characters");
        }
        var wrong=new Table(setup,true);
        var target=wrong.Add(wrong.Them,"OP01-045");
        wrong.Deploy("OP17-027");
        wrong.Main();
        Check(wrong.Us.Hand.Count==0 && !target.Rested,"leader condition gates both steps");
    }

    static void BonkPunch(Setup setup)
    {
        var t=new Table(setup);
        var low=t.Add(t.Them,"OP17-016",true);
        var expensive=t.Add(t.Them,"OP16-004",true);
        var active=t.Add(t.Them,"OP17-016");
        t.Deploy("OP17-028");
        t.Select(1,[low],low);
        t.Main();
        Check(t.Them.Board.SequenceEqual([expensive,active]) && t.Them.Trash.Single()==low.Id,
            "KO requires both rested and sufficiently low cost");
        var empty=new Table(setup);
        empty.Deploy("OP17-028");
        empty.Select(1,[]);
        empty.Main();
    }

    static void Hongo(Setup setup)
    {
        foreach(int n in new[]{0,1})
        {
            var t=new Table(setup);
            var a=t.Add(t.Them,"OP01-036");
            var b=t.Add(t.Them,"OP01-053");
            var high=t.Add(t.Them,"OP17-016");
            t.Add(t.Them,"OP01-036",true);
            t.Deploy("OP17-029");
            t.Don(1,n);
            t.Select(2,[a,b],a,b);
            t.Main();
            Check(a.Rested && b.Rested && !high.Rested,"rest two independently of DON choice");
        }
    }

    static void Yasopp(Setup setup)
    {
        var t=new Table(setup);
        var enemy=t.Add(t.Them,"OP16-004");
        t.Add(t.Them,"ST16-004");
        var ally=t.Add(t.Us,"OP17-028",true);
        var other=t.Add(t.Us,"OP01-045",true);
        var yasopp=t.Deploy("OP17-031");
        t.Draw();
        t.Select(1,[enemy],enemy);
        t.Main();
        Check(enemy.Rested,"draw then rest");
        t.Play("end");
        t.Select(1,[ally],ally);
        t.Main(1);
        Check(!ally.Rested && other.Rested && !yasopp.Rested,"ready only own matching character");
    }

    static void Rakuyo(Setup setup)
    {
        var t=new Table(setup,true);
        var low=t.Add(t.Them,"OP17-016");
        low.TurnPower=3000;
        var second=t.Add(t.Them,"OP17-016",true);
        var high=t.Add(t.Them,"OP01-036");
        high.TurnPower=-2000;
        t.Deploy("OP17-016");
        t.Select(2,[low,second],low,second);
        t.Main();
        Check(t.Them.Board.Single()==high && t.Them.Trash.Count==2,"threshold uses printed power");
    }

    static void Ace(Setup setup)
    {
        var t=new Table(setup,true);
        var eligible=t.Add(t.Us,"OP17-016",fresh:true);
        eligible.Attached=6;
        var printed=t.Add(t.Us,"OP16-004",fresh:true);
        var weakened=t.Add(t.Us,"OP17-006",fresh:true);
        weakened.TurnPower=-1000;
        t.Add(t.Us,"OP17-027",fresh:true);
        bool Attacks(Piece u)=>t.R.Legal().Any(m=>m.Kind=="attack" && m.Source==u.Uid);
        Check(!Attacks(eligible),"cannot attack before temporary rush");
        t.Play("activate");
        t.Select(1,[eligible,printed],eligible);
        t.Main();
        Check(eligible.Rush && Attacks(eligible) && !Attacks(printed) && !Attacks(weakened),
            "current power, trait and selected unit");
        Check(t.R.Legal().All(m=>m.Kind!="activate"),"once per turn");
        t.Play("end");
        t.Main(1);
        Check(!eligible.Rush,"temporary rush expires");
    }
}
