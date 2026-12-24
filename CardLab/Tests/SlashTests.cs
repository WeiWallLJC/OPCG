using System.Text.Json;
namespace CardLab;

internal static class SlashTests
{
    const string Mihawk="OP14-020",Luffy="OP13-001",SmallLuffy="OP14-013",Cavendish="EB01-012",
        Hiyori="EB01-013",RedBonney="EB05-001",Bonney="OP07-026",Law="OP13-031",Nami="OP14-031",
        Otama="OP07-022",Perona="OP12-034",Kawamatsu="OP12-023",Decken="OP06-033",Ivankov="ST30-004",
        Samurai="OP01-055",World="OP06-038",Luna="OP08-036",AllOut="OP13-040",Faces="OP14-038",
        Boat="OP14-039",Shanks="OP17-022",Oden="ST32-002",Noah="OP06-041";

    static void Check(bool ok,string why)
    {
        if(!ok)throw new InvalidOperationException("Mihawk/Luffy: "+why);
    }

    sealed class Table
    {
        readonly Dictionary<string,Card> cards;
        public readonly State S;
        public readonly Referee R;
        public Side Us=>S.Sides[0];
        public Side Them=>S.Sides[1];
        public Choice[] Moves=>R.Legal();
        public Table(Setup setup,bool red=false,int owner=0)
        {
            cards=setup.Cards.ToDictionary(c=>c.Id);
            S=new(){Turn=11,Owner=owner,Actor=owner,Phase="main"};
            R=new(cards,S);
            Us.Leader=new(1,red?Luffy:Mihawk,0);
            Them.Leader=new(2,red?Mihawk:Luffy,0);
            Us.Draw=[Boat,Shanks,Law,Cavendish,Nami,Otama];
            Them.Draw=[Law,Oden,Samurai];
            Us.Bind(new(0));
            Them.Bind(new(1));
        }
        public void Include(string id)=>cards[id]=CardLibrary.Current.Value.Ready[id];
        public void AddNoah()
        {
            // Only its printed name and kind are queried for Decken's cost.
            // No effect of this off-deck stage is executed in the fixture.
            var file=Path.Combine(Path.GetDirectoryName(Program.Table)!,"review.tsv");
            var r=File.ReadLines(file).Single(l=>l.StartsWith(Noah+"\t",StringComparison.Ordinal)).Split('\t');
            cards[Noah]=new(Noah,Enum.Parse<CardKind>(r[2]),r[7].Split(','),int.Parse(r[3]),Name:r[1]);
            Us.Stage=new(S.Next++,Noah,1){Pool=Us.Don};
        }
        public Piece Add(Side side,string id,bool down=false)
        {
            var u=new Piece(S.Next++,id,1){Pool=side.Don,Rested=down};
            side.Board.Add(u);
            return u;
        }
        public void Fund(int n,int seat=0,string zone="active")
        {
            var don=S.Sides[seat].Don!;
            Check(don.Count("deck")>=n,"fixture exceeds ten DON");
            don.Move(S,seat,"deck",zone,don.Ids("deck").Take(n).ToArray());
        }
        public void Attach(int count,int seat=0)
        {
            var side=S.Sides[seat];
            Fund(count,seat);
            side.Don!.Move(S,seat,"active","attached",side.Don.Ids("active").Take(count).ToArray(),target:side.Leader.Uid);
        }
        public void Do(string kind,Func<Choice,bool>? filter=null)
        {
            var moves=Moves;
            var options=moves.Where(a=>a.Kind==kind && (filter==null || filter(a))).ToArray();
            Check(moves.DistinctBy(a=>a.Key).Count()==moves.Length,"duplicate keys");
            Check(options.Length==1,$"expected one {kind} in {S.Phase}, got {string.Join(", ",moves.Select(a=>a.Key))}");
            var ids=options[0].Don is {} d?d.Eligible.TakeLast(d.Count).ToArray():null;
            S.Events.Clear();
            R.Apply(Referee.Specify(options[0],ids));
            Us.Don!.Audit(0,Us);
            Them.Don!.Audit(1,Them);
        }
        public void Play(string id,int spare=0)
        {
            Fund(cards[id].Cost+spare);
            Us.Hand.Add(id);
            Do("play",a=>a.Hand==Us.Hand.Count-1);
        }
        public void Main(int seat=0)=>Check(S.Owner==seat && S.Actor==seat && S.Phase=="main" &&
            S.Flow==null && S.Fight==null && S.Queue.Count==0 && S.Look==null && S.Loss==null,"main phase not restored");
        public int Power(int seat=0)=>JsonSerializer.SerializeToElement(R.Project(0,0,false,Moves),Wire.Json)
            .GetProperty(seat==0?"me":"other").GetProperty("leader").GetProperty("power").GetInt32();
        public void Attack(Piece from,Piece to)=>Do("attack",a=>a.Source==from.Uid && a.Target==to.Uid);
        public void Select(params Piece[] units)=>Do("select",a=>a.Targets!=null &&
            a.Targets.Order().SequenceEqual(units.Select(u=>u.Uid).Order()));
        public void Ready(int max,int n)
        {
            Check(Moves.All(a=>a.Kind=="select" && a.Targets==null) && Moves.Select(a=>a.Amount).Order()
                .SequenceEqual(Enumerable.Range(0,max+1)),"ready DON range");
            Do("select",a=>a.Amount==n);
        }
    }

    public static void Run(Setup setup)
    {
        Check(setup.Cards.Single(c=>c.Id==Mihawk) is {Life:5,Attribute:"Slash"} &&
            setup.Cards.Single(c=>c.Id==Luffy) is {Life:4,Attribute:"Strike"},"leader metadata");
        MihawkAbility(setup);
        LuffyAbility(setup);
        Searches(setup);
        CavendishAndHiyori(setup);
        Bonneys(setup);
        LawAndNami(setup);
        Discards(setup);
        RestCosts(setup);
        Events(setup);
    }

    static void MihawkAbility(Setup setup)
    {
        var empty=new Table(setup);
        Check(empty.Power()==5000,"opposing Strike leader");
        empty.Them.Leader=new(2,Mihawk,0){Pool=empty.Them.Don};
        Check(empty.Power()==6000 && empty.Power(1)==6000,"opposing Slash leader, both turns");
        empty.Do("activate");
        empty.Do("restCost");
        empty.Main();
        Check(empty.Us.Leader.Rested && !empty.Us.HandDeployLocked && !empty.Moves.Any(a=>a.Kind=="activate"),
            "OP14 Q1301 may pay without a 5-cost character, no lock or ready");

        var t=new Table(setup);
        t.Add(t.Them,Kawamatsu);
        var hiyori=t.Add(t.Us,Hiyori);
        t.Us.Hand=[Otama,Boat,Samurai];
        t.Fund(3,zone:"rested");
        t.Do("activate",a=>a.Source==1);
        t.Do("decline");
        t.Do("activate",a=>a.Source==1);
        t.Do("restCost",a=>a.Target==1);
        t.Ready(3,3);
        t.Do("effect");
        t.Main();
        Check(t.Us.Active==3 && t.Moves.Where(a=>a.Kind=="play").Select(a=>a.Hand).Order().SequenceEqual([1,2]),
            "lock only character plays, stage and event stay available");
        t.Do("activate",a=>a.Source==hiyori.Uid);
        t.Do("trashSelf");
        Check(t.Moves.Single() is {Kind:"deploy",Hand:-1},"cannot bypass lock with Hiyori");
        t.Do("deploy");
        t.Do("effect");
        t.Do("end");
        Check(!t.Us.HandDeployLocked,"lock expires");
        var boat=new Table(setup);
        boat.Play(Boat);
        boat.Do("effect");
        Check(boat.Us.Hand.Single()==Otama,"Mihawk stage draw");
        boat.Do("end");
        boat.Ready(1,1);
        Check(boat.Us.Active==1,"stage readies DON");
        var wrong=new Table(setup,true);
        wrong.Play(Boat);
        wrong.Main();
        wrong.Do("end");
        wrong.Main(1);
        Check(wrong.Us.Hand.Count==0 && wrong.Us.Rested==1,"both stage effects require Mihawk");
    }

    static void LuffyAbility(Setup setup)
    {
        foreach(string mode in new[]{"leader","crew","zero","tooMany","noDon"}){
            var t=new Table(setup,true,1);
            var crew=t.Add(t.Us,Nami);
            var other=t.Add(t.Us,Law);
            if(mode!="noDon")t.Attach(1);
            t.Fund(mode=="tooMany"?6:5);
            t.Attack(t.Them.Leader,t.Us.Leader);
            if(mode is "tooMany" or "noDon"){
                Check(t.S.Phase=="block","requires attached DON and at most five active on declaration");
                continue;
            }
            Check(t.Moves.Select(a=>a.Cost).Order().SequenceEqual([0,1,2,3,4,5]),"any number of active DON");
            int n=mode=="zero"?0:3;
            t.Do("pay",a=>a.Cost==n);
            if(n>0){
                Check(t.Moves.Length==3 && !t.Moves.Any(a=>a.Target==other.Uid),"leader or Straw Hat character only");
                t.Select(mode=="crew"?crew:t.Us.Leader);
            }
            Check(t.S.Phase=="block" && t.Us.Active==5-n && t.Power()==(mode=="leader"?11000:5000) &&
                crew.CombatPower==(mode=="crew"?6000:0),"one target receives 2000 per DON before block");
            t.Do("block",a=>a.Source==crew.Uid);
            t.Do("resolve");
            t.Main(1);
            Check(t.Power()==5000 && t.Us.Board.Contains(crew)==(mode=="crew"),"boost follows chosen unit through block");
        }
    }

    static void Searches(Setup setup)
    {
        foreach(var (source,top,valid) in new (string,string[],int[])[]{
            (Perona,[Kawamatsu,Samurai,Boat,Oden,Otama],[0,1,2,4]),
            (Otama,[Otama,"OP17-003",Kawamatsu,Samurai,Law],[0,3,4]),
            (SmallLuffy,[SmallLuffy,Law,Bonney,Cavendish,Nami],[0,2,3,4])}){
            var t=new Table(setup,source==SmallLuffy);
            t.Include("OP17-003");
            t.Us.Draw=[Boat,..top.Reverse()];
            t.Play(source);
            t.Do("effect");
            Check(t.Moves.Select(a=>a.Amount).Order().SequenceEqual(valid),source+" search filter");
            t.Do("search",a=>a.Amount==valid[1]);
            for(int i=4;i>1;i--)t.Do("bottom",a=>a.Amount==1);
            t.Main();
            Check(t.Us.ShownHand?.Single()==top[valid[1]-1],"hit publicly revealed");
        }
        var wrong=new Table(setup,true);
        wrong.Play(Perona);
        wrong.Main();
        var l=new Table(setup,true);
        var unit=l.Add(l.Us,SmallLuffy);
        var enemy=l.Add(l.Them,Law);
        l.Attack(unit,l.Them.Leader);
        l.Select(enemy);
        Check(enemy.TurnPower==-1000 && l.S.Phase=="block","attack reduction applied before block");
        l.Do("pass");l.Do("resolve");l.Do("end");
        Check(enemy.TurnPower==0,"attack reduction expires");
    }

    static void CavendishAndHiyori(Setup setup)
    {
        var t=new Table(setup,true);
        t.Play(Cavendish);
        t.Ready(2,1);
        t.Do("end");t.Do("end");
        t.Do("attach",a=>a.Target==1);
        t.Play(Otama);
        t.Do("effect");t.Do("search",a=>a.Amount==0);
        while(t.Moves.Any(a=>a.Kind=="bottom"))t.Do("bottom",a=>a.Amount==1);
        t.Attack(t.Us.Board.First(),t.Them.Leader);
        t.Ready(1,1);
        Check(t.S.Phase=="block" && t.Us.Rested==0,"Cavendish attack ready");
        var duplicate=new Table(setup,true);
        duplicate.Include("OP10-105");
        duplicate.Add(duplicate.Us,"OP10-105");
        duplicate.Play(Cavendish);
        duplicate.Main();
        Check(duplicate.Us.Rested==5,"different printing with identical name disables Cavendish");

        var h=new Table(setup,true);
        h.Add(h.Us,Hiyori);
        h.Us.Hand=[Hiyori,Kawamatsu,Law,Samurai];
        h.Do("activate");h.Do("trashSelf");
        Check(h.Moves.Select(a=>a.Hand).Order().SequenceEqual([-1,1]),"5-cost Wano except Hiyori");
        h.Do("deploy",a=>a.Hand==1);h.Do("effect");h.Main();
        Check(h.Us.Board.Single().Id==Kawamatsu && h.Us.Trash.Single()==Hiyori && h.Us.Hand.Last()==Otama,
            "sacrifice then deploy then draw");
    }

    static void Bonneys(Setup setup)
    {
        var b=new Table(setup);
        var rested=b.Add(b.Them,Law,true);
        var active=b.Add(b.Them,Kawamatsu);
        b.Attach(1,1);b.Fund(2,1,"rested");b.Fund(1,1);
        b.Play(Bonney);
        Check(b.Moves.Where(a=>a.Kind=="freezeDon").Select(a=>a.Amount).Order().SequenceEqual([12,13]) &&
            b.Moves.Any(a=>a.Target==rested.Uid) && !b.Moves.Any(a=>a.Target==active.Uid),"only rested DON or characters");
        b.Do("freezeDon",a=>a.Amount==13);
        b.Do("end");
        Check(b.Them.Don!.Ids("rested").SequenceEqual([13]) && !rested.Rested,"only chosen DON skips refresh");
        b.Do("end");b.Do("end");
        Check(b.Them.Rested==0,"DON freeze used once");

        var t=new Table(setup,true);
        t.Us.Hand=[Ivankov,Kawamatsu];
        t.Us.Draw=[Boat,Law,Cavendish,Decken];
        t.Play(RedBonney);
        t.Do("effect");
        Check(t.Moves.Select(a=>a.Hand).Order().SequenceEqual([-1,0,2]),"Bonney includes freshly drawn 2000-power character");
        t.Do("deploy",a=>a.Hand==2);
        t.Do("deploy",a=>a.Hand==0);
        Check(t.Us.Board.Count==3 && t.Us.Rested==5,"two deployments before triggers");
        t.Do("decline",a=>a.Source==t.Us.Board[1].Uid);t.Do("decline");
        var enemy=t.Add(t.Them,Kawamatsu);
        t.Add(t.Them,Nami);
        t.Do("activate");
        Check(t.Moves.Length==2,"debuff requires current 6000 power");
        t.Select(enemy);
        t.Do("end");
        Check(enemy.UntilOwnEnd==-1000,"debuff persists into enemy turn");
        t.Do("end");
        Check(enemy.UntilOwnEnd==0,"debuff expires");
    }

    static void LawAndNami(Setup setup)
    {
        var t=new Table(setup,true);
        var small=t.Add(t.Them,Kawamatsu);
        var big=t.Add(t.Them,Shanks);
        t.Play(Nami);
        Check(t.Moves.Length==2 && !t.Moves.Any(a=>a.Target==big.Uid),"Nami cost cap");
        t.Select(small);t.Do("effect");
        var nami=t.Us.Board.Single();
        t.Us.Hand.Add(Kawamatsu);
        t.Play(Law);
        Check(t.Moves.Any(a=>a.Target==t.Us.Board.Last().Uid),"Law can return itself");
        t.Do("returnCost",a=>a.Target==nami.Uid);
        t.Do("deploy",a=>a.Hand==0);
        Check(t.Us.Board.Last().Rested && t.Us.Hand.Single()==Nami,"Law deploys rested");
        t.Do("end");t.Ready(5,4);
        Check(t.Us.Active==4 && t.Us.Rested==6,"Nami delayed effect survives leaving play");
        foreach(int lives in new[]{0,1,2}){
            var b=new Table(setup,owner:1);
            var law=b.Add(b.Us,Law);
            b.Us.Life.AddRange(Enumerable.Repeat(Kawamatsu,lives));
            b.Attack(b.Them.Leader,b.Us.Leader);
            Check(b.Moves.Any(a=>a.Kind=="block" && a.Source==law.Uid)==(lives<=1),"Law conditional Blocker");
        }
    }

    static void Discards(Setup setup)
    {
        var t=new Table(setup,true);
        t.Us.Hand=[Law,Kawamatsu,RedBonney];
        t.Play(Ivankov);
        t.Do("reveal");
        Check(t.Us.ShownHand?.Count==2,"reveal exactly two 6000-power characters");
        t.Do("effect");
        Check(t.Us.Hand.Count==6 && t.Moves.All(a=>a.Kind=="discard"),"Ivankov draw three");
        t.Do("discard",a=>a.Hand==0);t.Do("discard",a=>a.Hand==0);t.Main();
        Check(t.Us.Hand.Count==4 && t.Us.ShownHand==null && t.Us.Trash.SequenceEqual([Law,Kawamatsu]),"discard two mandatory");

        foreach(bool stage in new[]{false,true}){
            var d=new Table(setup);
            d.AddNoah();
            d.Us.Hand=[Noah,Kawamatsu,Otama];
            var enemy=d.Add(d.Them,Shanks,true);
            d.Add(d.Them,Law);
            d.Play(Decken);
            Check(d.Moves.Where(a=>a.Kind=="discardCost").Select(a=>a.Hand).Order().SequenceEqual([-1,0,1]),
                "Noah in hand or on field, Fish-Man in hand");
            d.Do("discardCost",a=>a.Hand==(stage?-1:1));
            Check(d.Moves.Length==2 && (d.Us.Stage==null)==stage,"pay then choose rested character");
            d.Select(enemy);
            Check(d.Them.Trash.Single()==Shanks,"no KO cost limit");
        }
    }

    static void RestCosts(Setup setup)
    {
        foreach(int don in new[]{0,1,2}){
            var t=new Table(setup);
            var ally=t.Add(t.Us,Kawamatsu);
            var target=t.Add(t.Them,RedBonney);
            target.TurnPower=3000;
            t.Add(t.Them,Shanks);
            t.Play(Faces,2);
            t.Do("restCost",a=>a.Cost==don && (don!=1 || a.Target==ally.Uid));
            Check(t.Us.Active==2-don && ally.Rested==(don<2) && t.Us.Leader.Rested==(don==0),"mixed two-card payment");
            t.Do("effect");
            Check(t.Us.Hand.Single()==Otama && t.Moves.Length==2,"draw then rest by base power");
            t.Select(target);
            Check(target.Rested,"printed 7000 subject to rest");
        }
        var s=new Table(setup);
        var one=s.Add(s.Us,Law);
        var two=s.Add(s.Us,Kawamatsu);
        s.Play(Samurai,2);
        s.Do("restCost");
        s.Do("effect");
        Check(s.Us.Hand.Count==2 && one.Rested && two.Rested && !s.Us.Leader.Rested && s.Us.Active==2,
            "only two characters pay Samurai");
    }

    static void Events(Setup setup)
    {
        foreach(string id in new[]{AllOut,Luna}){
            var t=new Table(setup);
            var one=t.Add(t.Them,RedBonney,true);
            var two=t.Add(t.Them,Law,true);
            var three=t.Add(t.Them,Kawamatsu,true);
            var active=t.Add(t.Them,Nami);
            var big=t.Add(t.Them,Shanks,true);
            t.Play(id,id==AllOut?2:0);
            if(id==AllOut){t.Do("pay");t.Select(one,two);}else t.Do("select");
            Check(one.Frozen && two.Frozen && three.Frozen==(id==Luna) && !active.Frozen && !big.Frozen,
                "two selected versus all rested characters up to seven");
        }
        foreach(string id in new[]{Faces,AllOut,World})foreach(int already in new[]{6,7}){
            var t=new Table(setup,owner:1);
            t.Add(t.Us,Law);
            t.Attach(2);t.Fund(already,zone:"rested");t.Fund(1);
            t.Us.Hand.Add(id);
            t.Attack(t.Them.Leader,t.Us.Leader);t.Do("pass");t.Do("counterEvent");
            if(id==AllOut)t.Do("effect");
            else{
                Check(t.Moves.Length==(id==Faces?2:3),"counter recipient restrictions");
                t.Select(t.Us.Leader);
            }
            int amount=id!=World?3000:already==7?4000:2000;
            Check(t.Power()==5000+amount && t.Us.Rested==already+1,"paid DON counts, attached DON does not");
            t.Do("resolve");t.Main(1);
            Check(t.Power()==5000,"combat-only counter");
        }
        foreach(string id in new[]{World,Luna}){
            var t=new Table(setup,owner:1);
            var unit=t.Add(t.Them,Otama,id==World);
            t.Add(t.Them,Law,true);
            t.Us.Life.Add(id);
            t.Attack(t.Them.Leader,t.Us.Leader);t.Do("pass");t.Do("resolve");t.Do("trigger");
            Check(t.Moves.Length==2,"trigger eligibility");
            t.Select(unit);t.Main(1);
            Check(id==World?t.Them.Trash.Contains(Otama):unit.Rested,"KO or rest from life");
        }
    }
}
