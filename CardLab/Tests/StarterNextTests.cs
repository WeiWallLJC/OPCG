using System.Text.Json;

namespace CardLab;

internal static class StarterNextTests
{
    const string Croc="ST03-001", Blocker="ST03-003", Moria="ST03-004", Mihawk="ST03-005",
        Boa="ST03-013", Mellow="ST03-017", Kaido="ST04-001", Ulti="ST04-002", Rush="ST04-003",
        Who="ST04-010", Page="ST04-012", Disaster="ST04-014", Blast="ST04-016", Island="ST04-017",
        Shanks="ST05-001", Uta="ST05-004", Shiki="ST05-008", Scarlet="ST05-009", Bullet="ST05-011",
        Festa="ST05-014", Sentomaru="ST03-007", Kuma="ST03-010", Pacifista="ST03-012",
        Carina="ST05-005", Zephyr="ST05-010", Armada="ST05-017";

    static void Check(bool ok,string reason)
    {
        if(!ok)throw new InvalidOperationException("ST03–05: "+reason);
    }

    sealed class Table
    {
        public readonly State State=new(){Turn=11,Phase="main"};
        readonly Referee game;
        public Side Me=>State.Sides[0];
        public Side Opp=>State.Sides[1];
        public Choice[] Moves=>game.Legal();
        public JsonElement View(int seat)=>JsonSerializer.SerializeToElement(game.Project(seat,0,false,Moves),Wire.Json);
        public Table(string leader=Kaido,int owner=0)
        {
            game=new(CardLibrary.Current.Value.Ready,State);
            State.Actor=State.Owner=owner;
            Me.Leader=new(1,leader,0);
            Opp.Leader=new(2,Croc,0);
            for(int seat=0;seat<2;seat++){
                var side=State.Sides[seat];
                side.Bind(new(seat));
                side.Draw=[Page,Scarlet,Who,Boa,Mihawk,Festa];
                side.Life=[Moria,Page];
            }
        }
        public Piece Add(string id,int seat=0)
        {
            var side=State.Sides[seat];
            var u=new Piece(State.Next++,id,1){Pool=side.Don};
            side.Board.Add(u);
            return u;
        }
        public void Fund(int count,int seat=0)
        {
            var pool=State.Sides[seat].Don!;
            pool.Move(State,seat,"deck","active",pool.Ids("deck").Take(count).ToArray());
        }
        public void Do(string kind,Func<Choice,bool>? match=null,int[]? ids=null)
        {
            var moves=Moves;
            Check(moves.Select(a=>a.Key).Distinct().Count()==moves.Length,"non-unique action key");
            var valid=moves.Where(a=>a.Kind==kind && (match==null || match(a))).ToArray();
            Check(valid.Length==1,$"{State.Phase} expected {kind}, got {string.Join(",",moves.Select(m=>m.Key))}");
            State.Events.Clear();
            game.Apply(Referee.Specify(valid.Single(),ids));
            Me.Don!.Audit(0,Me);
            Opp.Don!.Audit(1,Opp);
        }
        public void Play(string id)=>Do("play",a=>a.Hand==Me.Hand.IndexOf(id));
        public void Activate(Piece u)=>Do("activate",a=>a.Source==u.Uid);
        public void Attack(Piece from,Piece to)=>Do("attack",a=>a.Source==from.Uid && a.Target==to.Uid);
        public void Target(Piece u)=>Do("select",a=>a.Target==u.Uid && a.Amount==1);
        public void HitLeader()
        {
            Attack(Opp.Leader,Me.Leader);
            Do("pass");Do("resolve");
        }
        public void Main(int owner=0)=>Check(State.Owner==owner && State.Actor==owner && State.Phase=="main" &&
            State.Fight==null && State.Flow==null && State.Queue.Count==0 && State.Look==null,"resume main");
    }

    public static void Run()
    {
        var pool=CardLibrary.Current.Value.Ready;
        Check(StarterNextPack.Ids.All(pool.ContainsKey),"missing reviewed card");
        ReturnDon();
        LifeTriggers();
        Blocking();
        Counters();
        Generation();
        KaidoEffects();
        FilmEffects();
        HandChoices();
        DeckEffects();
        CarinaCost();
        BattleEffects();
    }

    static void ReturnDon()
    {
        var t=new Table(Croc);
        var ally=t.Add(Mihawk);
        var enemy=t.Add(Page,1);
        t.Fund(6);
        t.Do("attach",a=>a.Target==1,[1]);
        t.Do("attach",a=>a.Target==ally.Uid,[2]);
        var pool=t.Me.Don!;
        pool.Move(t.State,0,"active","rested",[3,4]);
        pool.Freeze(3);
        t.Activate(t.Me.Leader);
        t.Do("decline");
        Check(!t.Me.Leader.Used && t.Me.Total==6,"decline without paying or consuming once per turn");
        t.Activate(t.Me.Leader);
        var pay=t.Moves.Single(a=>a.Kind=="returnDon");
        Check(pay.Don is {Zone:"field",Count:4,Destination:"deck"} && pay.Don.Eligible.Order().SequenceEqual([1,2,3,4,5,6]),
            "available, rested and attached DON are eligible");
        foreach(int[] bad in new int[][]{[1,2,3],[1,1,2,3],[1,2,3,7],[1,2,3,11]}){
            try{Referee.Specify(pay,bad);throw new InvalidOperationException("accepted invalid DON payment");}
            catch(RuleException e) when(e.Code=="don"){}
        }
        t.Do("returnDon",ids:[2,6,1,3]);
        Check(pool.Ids("active") is [5] && pool.Ids("rested") is [4] && t.Me.Total==2 &&
            pool.Cards.All(c=>c.Frozen!=true) && ally.Attached==0 && t.Me.Leader.Attached==0,
            "only chosen DON move, attachments and freeze clear");
        Check(t.State.Events.Where(e=>e.Type=="donMove" && e.To=="deck").SelectMany(e=>e.DonIds!).Order()
            .SequenceEqual([1,2,3,6]),"payment is auditable by individual DON");
        Check(t.Moves.Any(a=>a.Target==ally.Uid),"bounce may choose a friendly character");
        t.Target(enemy);
        t.Fund(2);
        Check(t.Opp.ShownHand is [Page] && t.Opp.Trash.Count==0 && !t.Moves.Any(a=>a.Kind=="activate"),
            "public bounce and once per turn");
        t.Main();
    }

    static void LifeTriggers()
    {
        foreach(var id in new[]{Scarlet,Boa,Who}){
            var t=new Table(owner:1);
            t.Me.Life[^1]=id;
            var victim=t.Add(Scarlet,1);
            if(id==Who){
                for(int i=0;i<5;i++)t.Add(i==0?Mihawk:Page);
                t.Fund(1);
                t.Me.Don!.Move(t.State,0,"active","attached",[1],target:t.Me.Board[0].Uid);
            }
            t.HitLeader();
            Check(t.Moves.Count(a=>a.Kind=="trigger")== (id==Who?5:1),"replacement options from Life");
            if(id==Who){
                t.Do("trigger",a=>a.Target==t.Me.Board[0].Uid);
                Check(t.Me.Trash is [Mihawk] && t.Me.Rested==1,"replacement releases attached DON before on play");
                t.Do("returnDon",ids:[1]);
                t.Target(victim);
                Check(t.Me.Total==0 && t.Opp.Trash is [Scarlet] && t.Me.Board.Count==5,"on play after trigger");
            }else t.Do("trigger");
            Check(t.Me.Board.Last().Id==id && !t.Me.Trash.Contains(id) && t.Me.Hand.Count==0 && t.Me.Life.Count==1,
                "trigger travels directly from Life to field");
            t.Main(1);
        }
    }

    static void Blocking()
    {
        var t=new Table(Croc,1);
        var blocker=t.Add(Blocker);
        var attacker=t.Add(Scarlet,1);
        t.Fund(1);
        t.Me.Don!.Move(t.State,0,"active","attached",[1],target:blocker.Uid);
        t.Attack(attacker,t.Me.Leader);
        t.Do("block");
        t.Target(attacker);
        Check(t.Opp.Draw[0]==Scarlet && t.Opp.KnownBottom==1 && t.Opp.Trash.Count==0 &&
            !t.Opp.Board.Contains(attacker) && blocker.Rested,"blocking sends attacker to deck bottom and ends battle");
        t.Main(1);

        t=new(Shanks,1);
        t.Add(Uta);
        var other=t.Add(Page,1);
        t.Fund(1);
        t.Attack(t.Opp.Leader,t.Me.Leader);
        t.Do("block");t.Do("returnDon");t.Target(other);
        Check(other.Rested && t.State.Phase=="counter","on-block effect resumes counter window");
    }

    static void Counters()
    {
        foreach(int hand in new[]{4,5}){
            var t=new Table(Croc,1);
            t.Me.Hand=[Mellow,..Enumerable.Repeat(Page,hand-1)];
            t.Fund(2);
            t.Attack(t.Opp.Leader,t.Me.Leader);
            t.Do("pass");t.Do("counterEvent");t.Target(t.Me.Leader);
            t.Do(hand==4?"effect":"unmet");
            Check(t.Me.Hand.Count==4 && t.Me.Hand.Contains(Festa)==(hand==4) && t.State.Fight?.Boost==4000,
                "draw condition counts the hand after playing the counter");
            t.Do("resolve");t.Main(1);
        }
        var b=new Table(owner:1);
        b.Me.Hand=[Blast];
        b.Fund(1);
        b.Attack(b.Opp.Leader,b.Me.Leader);
        b.Do("pass");b.Do("counterEvent");
        Check(b.Me.Rested==1 && b.Me.Active==0,"event fee paid first");
        b.Do("returnDon",ids:[1]);b.Target(b.Me.Leader);
        Check(b.Me.Total==0 && b.State.Fight?.Boost==4000,"same DON may pay the event and then return to deck");
        b.Do("resolve");b.Main(1);
    }

    static void Generation()
    {
        foreach(var leader in new[]{Kaido,Croc}){
            var t=new Table(leader);
            t.Me.Hand=[Island];
            t.Fund(3);t.Play(Island);t.Activate(t.Me.Stage!);t.Do("restSelf");
            if(leader==Kaido)t.Do("addDon",a=>a.Amount==1);
            else t.Do("unmet");
            Check(t.Me.Stage!.Rested && t.Me.Active==0 && t.Me.Rested==(leader==Kaido?4:3),
                "rest stage before checking leader");
            t.Main();
        }
        foreach(int total in new[]{4,10}){
            var t=new Table();
            t.Me.Hand=[Disaster];
            t.Fund(total);t.Play(Disaster);t.Do("effect");
            t.Do("addDon",a=>a.Amount==(total==4?1:0));
            Check(t.Me.Hand is [Festa] && t.Me.Rested==4 && t.Me.Active==(total==4?1:6),"draw then gain active DON up to cap");
            t.Main();
        }
    }

    static void KaidoEffects()
    {
        var t=new Table();
        t.Fund(9);t.Me.Hand=[Rush];t.Play(Rush);
        t.Do("returnDon");t.Do("select",a=>a.Amount==0);t.Do("effect");
        var runner=t.Me.Board.Single();
        Check(t.Me.Total==4 && runner.Rush && t.Moves.Any(a=>a.Kind=="attack" && a.Source==runner.Uid),
            "rush still applies with zero KO targets");
        t.Main();

        t=new();
        t.Fund(7);t.Opp.Life[^1]=Boa;t.Opp.FaceUp=[1];t.Opp.KnownLife=[1];
        t.Activate(t.Me.Leader);t.Do("returnDon");
        Check(t.Moves.Any(a=>a.Kind=="trashLife" && a.Target==0),"discarding opponent Life is optional");
        t.Do("trashLife",a=>a.Target<0);
        Check(t.Opp.Trash is [Boa] && t.Opp.FaceUp==null && t.Opp.KnownLife==null &&
            t.Opp.Hand.Count==0 && t.Opp.Board.Count==0,"trashing Life bypasses damage and triggers");
        t.Main();
    }

    static void FilmEffects()
    {
        var t=new Table(Shanks);
        var film=t.Add(Uta);var other=t.Add(Page);var bullet=t.Add(Bullet);
        t.Fund(7);t.Activate(t.Me.Leader);t.Do("returnDon");t.Do("select");
        Check(film.TurnPower==2000 && bullet.TurnPower==2000 && other.TurnPower==0 &&
            t.Me.Leader.TurnPower==0,"FILM characters only");
        t.Activate(bullet);t.Do("returnDon");t.Do("select");t.Do("effect");
        t.Attack(bullet,t.Opp.Leader);t.Do("pass");t.Do("resolve");t.Do("take");t.Do("take");
        Check(t.Opp.Life.Count==0 && t.Opp.Hand.Count==2,"double attack after resting no targets");
        t.Main();t.Do("end");
        Check(!bullet.DoubleAttack && film.TurnPower==0,"temporary effects expire");

        foreach(int total in new[]{7,8}){
            var b=new Table(Shanks,1);
            var shiki=b.Add(Shiki);shiki.Rested=true;
            b.Fund(total);b.Fund(2,1);
            for(int i=0;i<2;i++)b.Do("attach",a=>a.Target==2);
            b.Attack(b.Opp.Leader,shiki);b.Do("pass");b.Do("resolve");
            Check(b.Me.Board.Contains(shiki)==(total==8),"battle protection threshold");
            b.Main(1);
        }
    }

    static void HandChoices()
    {
        var t=new Table(Croc);
        t.Fund(4);t.Me.Hand=[Moria];t.Me.Trash=[Moria,Mihawk,Blocker,Page,Mellow];t.Play(Moria);
        Check(t.Moves.Count(a=>a.Kind=="recover" && a.Amount>0)==1,"exclude Moria, events, high cost and wrong traits");
        t.Do("recover",a=>a.Amount==2);
        Check(t.Me.Hand is [Mihawk] && t.Me.ShownHand is [Mihawk],"recover from public trash");
        t.Main();

        t=new();
        t.Fund(4);t.Me.Hand=[Ulti,Page,Who];t.Play(Ulti);t.Do("returnDon");
        Check(t.Moves.Single(a=>a.Hand>=0).Hand==0,"Page One name check");
        t.Do("deploy",a=>a.Hand==0);t.Main();
        Check(t.Me.Hand is [Who] && t.Me.Board.Last().Id==Page,"play selected card for free");

        t=new(Croc);
        var hawk=t.Add(Mihawk);
        t.Fund(1);t.Do("attach",a=>a.Target==hawk.Uid);
        t.Attack(hawk,t.Opp.Leader);t.Do("effect");
        Check(t.Me.Hand is [Festa,Mihawk],"draw two before discarding");
        t.Do("discard",a=>a.Hand==1);t.Do("discard");
        Check(t.Me.Trash is [Mihawk,Festa] && t.State.Phase=="block","both discards resolve before block");
    }

    static void DeckEffects()
    {
        foreach(int choice in new[]{0,1}){
            var t=new Table(Croc);
            var src=t.Add(Sentomaru);
            t.Me.Draw=[Festa,Pacifista,Page,Pacifista,Who];
            t.Me.KnownBottom=2;
            t.Fund(3);
            Check(!t.Moves.Any(a=>a.Kind=="activate" && a.Source==src.Uid),"Sentomaru requires attached DON");
            t.Do("attach",a=>a.Target==src.Uid);
            t.Activate(src);t.Do("effect");
            Check(t.Me.Rested==2 && t.Moves.Length==2,"pay two DON, merge equivalent copies");
            var search=t.View(0).GetProperty("me").GetProperty("search");
            Check(search.EnumerateArray().Select(c=>c.GetString()).SequenceEqual(t.Me.Draw.Order(StringComparer.Ordinal)),
                "owner sees deck contents without learning the shuffle");
            var opponent=t.View(1);
            Check(!opponent.GetProperty("cards").TryGetProperty(Pacifista,out _) &&
                opponent.GetProperty("actions").GetArrayLength()==0,"enemy cannot inspect deck choices");
            t.Do("deckPlay",a=>a.Amount==choice);
            Check(t.Me.Board.Count(u=>u.Id==Pacifista)==choice && t.Me.Draw.Count(id=>id==Pacifista)==2-choice &&
                t.Me.KnownBottom==0 && t.State.Random!=0,"shuffle after deck search even when declining");
            t.Main();
        }
        foreach(bool top in new[]{true,false}){
            var t=new Table(Croc,1);
            t.Me.Life[^1]=Kuma;
            t.HitLeader();t.Do("trigger");t.Do("effect");
            Check(t.Moves.Count(a=>a.Kind=="orderTop")==6 && t.Moves.Count(a=>a.Kind=="orderBottom")==6,
                "three cards stay together on one end");
            t.Do(top?"orderTop":"orderBottom",a=>a.Targets is [2,3,1]);
            var group=top?t.Me.Draw.TakeLast(3):t.Me.Draw.Take(3);
            Check(group.Reverse().SequenceEqual([Mihawk,Boa,Festa]) && t.Me.Board.Single().Id==Kuma,
                "top and bottom positions both use future draw order");
            var memory=top?"knownTop":"knownBottom";
            Check(t.View(0).GetProperty("me").GetProperty(memory).EnumerateArray().Select(c=>c.GetString())
                .SequenceEqual([Mihawk,Boa,Festa]) && !t.View(1).GetProperty("cards").TryGetProperty(Festa,out _),
                "the order chosen after a Life trigger stays private to the effect owner");
            t.Main(1);
        }
        var f=new Table(Shanks);
        f.Me.Draw=[Page,Festa,Armada,Scarlet,Moria];
        f.Me.Hand=[Festa];f.Fund(1);
        f.Play(Festa);f.Do("effect");
        Check(f.Moves.Select(a=>a.Amount).Order().SequenceEqual([0,2,3]),"FILM search includes events and excludes Festa");
        f.Do("search",a=>a.Amount==3);
        while(f.State.Look!=null)f.Do("bottom",a=>a.Amount==1);
        Check(f.Me.ShownHand is [Armada] && f.Me.KnownBottom==4,"search reveals selected card and orders the rest");
        f.Main();
    }

    static void CarinaCost()
    {
        foreach(int total in new[]{6,8,9}){
            var t=new Table(Shanks);
            var carina=t.Add(Carina);
            t.Me.Hand=[Page,Armada];t.Fund(total);t.Fund(total==6?6:10,1);
            t.Activate(carina);t.Do("decline");
            Check(!carina.Rested && !carina.Used && t.Me.Hand.Count==2,"declining preserves both parts of the cost");
            t.Activate(carina);
            Check(t.Moves.Single(a=>a.Kind=="discardCost").Hand==1,"the discarded card must have FILM");
            t.Do("discardCost");
            Check(carina.Rested && t.Me.Hand is [Page] && t.Me.Trash is [Armada],"joint cost paid before comparing DON");
            if(total==6)t.Do("unmet");
            else t.Do("addDon");
            Check(t.Me.Active==total && t.Me.Total==(total==6?6:10),"mandatory gain is capped by remaining DON");
            t.Main();
        }
    }

    static void BattleEffects()
    {
        foreach(bool block in new[]{true,false}){
            var t=new Table(Shanks);
            var z=t.Add(Zephyr);
            var strike=t.Add(Page,1);
            strike.Rested=true;
            t.Add(Boa,1);t.Fund(1);t.Activate(z);t.Do("returnDon");t.Do("effect");
            t.Attack(z,strike);
            Check(z.TurnPower==2000,"attribute test waits for blocker choice");
            t.Do(block?"block":"pass");
            Check(z.TurnPower==(block?2000:5000),"attribute bonus uses actual combatant");
            t.Do("resolve");t.Main();
        }
        var b=new Table(Shanks,1);
        var defender=b.Add(Scarlet);
        defender.Rested=true;
        var excluded=b.Add(Moria);
        var attacker=b.Add(Bullet,1);
        b.Me.Hand=[Armada];b.Fund(2);
        b.Attack(attacker,defender);b.Do("pass");b.Do("counterEvent");
        Check(b.Moves.Any(a=>a.Target==1) && b.Moves.All(a=>a.Target!=excluded.Uid),"counter targets FILM only");
        b.Target(defender);b.Do("resolve");
        Check(b.Me.Board.Contains(defender) && defender.KOShield,"shield persists after losing combat");
        b.Do("end");
        Check(!defender.KOShield,"shield expires at turn end");
    }
}
