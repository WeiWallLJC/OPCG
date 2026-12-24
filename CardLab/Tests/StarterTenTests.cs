namespace CardLab;

internal static class StarterTenTests
{
    const string Small="ST01-003", Two="ST01-002", Vito="ST02-002", Page="ST04-012",
        Luffy="ST01-001", Croc="ST03-001", Uta="ST11-001", NewGenesis="ST11-004",
        Law="ST10-001", Heat="ST10-011", Wire="ST10-014", Kid="ST10-013",
        Ace="ST13-011", Jet="ST13-018", Giant="ST14-014", Newgate="ST15-002";

    static void Check(bool ok,string reason)
    {
        if(!ok)throw new InvalidOperationException("ST10–18 "+reason);
    }

    sealed class Table
    {
        public readonly State S;
        readonly Referee game;
        public Side Me=>S.Sides[0];
        public Side Opp=>S.Sides[1];
        public Choice[] Moves=>game.Legal();
        public Table(string leader=Luffy,int owner=0)
        {
            S=new(){Turn=11,Owner=owner,Actor=owner,Phase="main"};
            var pool=CardLibrary.Current.Value.Ready;
            // Only the name gate of New Genesis needs Uta. Do not install an
            // unimplemented leader in the shared catalogue or use its abilities.
            if(leader==Uta && !pool.ContainsKey(Uta))
                pool=new(pool){[Uta]=new(Uta,CardKind.Leader,["Green"],0,5000,0,5,Name:"Uta")};
            game=new(pool,S);
            Me.Leader=new(1,leader,0);
            Opp.Leader=new(2,Luffy,0);
            for(int i=0;i<2;i++){
                var side=S.Sides[i];
                side.Bind(new(i));
                side.Life=[Small,Two];
                side.Draw=[Small,Two,Page,Vito,Two,Small];
            }
        }
        public Piece Add(string id,int seat=0,bool rested=false)
        {
            var side=S.Sides[seat];
            var unit=new Piece(S.Next++,id,1){Pool=side.Don,Rested=rested};
            side.Board.Add(unit);
            return unit;
        }
        public void Fund(int n)
        {
            var pool=Me.Don!;
            pool.Move(S,0,"deck","active",pool.Ids("deck").Take(n).ToArray());
        }
        public void Do(string kind,Func<Choice,bool>? where=null)
        {
            var moves=Moves;
            var options=moves.Where(a=>a.Kind==kind && (where==null || where(a))).ToArray();
            Check(options.Length==1,$"{S.Phase} expected {kind}, got {string.Join(", ",moves.Select(m=>m.Key))}");
            var a=options.Single();
            int[]? ids=a.Don is {} d?d.Eligible.TakeLast(d.Count).ToArray():null;
            S.Events.Clear();
            game.Apply(Referee.Specify(a,ids));
            Me.Don!.Audit(0,Me);
            Opp.Don!.Audit(1,Opp);
        }
        public void Play(string id,int spare=0)
        {
            Fund(CardLibrary.Current.Value.Ready[id].Cost+spare);
            Me.Hand.Add(id);
            Do("play",a=>a.Hand==Me.Hand.Count-1);
        }
        public void Attack(Piece unit,Piece target)=>Do("attack",a=>a.Source==unit.Uid && a.Target==target.Uid);
        public void Pick(Piece? u=null)=>Do("select",a=>u==null?a.Targets is []:a.Target==u.Uid);
        public void Trigger(string id)
        {
            Me.Life.Add(id);
            Attack(Opp.Leader,Me.Leader);
            Do("pass");Do("resolve");Do("trigger");
        }
        public void Counter(string id)
        {
            Me.Hand.Add(id);Fund(1);
            Attack(Opp.Leader,Me.Leader);
            Do("pass");Do("counterEvent");
        }
        public void Main()=>Check(S.Phase=="main" && S.Actor==S.Owner && S.Flow==null &&
            S.Queue.Count==0 && S.Fight==null && S.Look==null,"unexpected pending step");
    }

    public static void Run()
    {
        Check(StarterTen.Ids.All(CardLibrary.Current.Value.Ready.ContainsKey),"missing card");
        ReturnAndPlay();
        ReturnedDon();
        DonEffects();
        NewGenesisSearch();
        ReadyAndPower();
        Brothers();
        Counters();
        BigCharacters();
        BounceAndDeploy();
    }

    static void ReturnAndPlay()
    {
        var t=new Table(Law);
        var small=t.Add(Small,1);
        t.Add(Vito,1);t.Fund(3);
        t.Me.Hand=[Page,Ace];
        t.Do("activate");t.Do("decline");
        Check(!t.Me.Leader.Used && t.Me.Active==3,"cancel Law without spending DON");
        t.Do("activate");t.Do("returnDon");
        Check(t.Me.Total==0 && t.Moves.Length==2,"Law checks current power ≤3000");
        t.Pick(small);
        Check(t.Opp.Draw[0]==Small && t.Moves.Single(a=>a.Hand>=0).Hand==0,"bottom then cost ≤4");
        t.Do("deploy",a=>a.Hand==0);t.Fund(3);
        Check(t.Me.Board.Single().Id==Page && !t.Moves.Any(m=>m.Kind=="activate"),"Law once");
        t.Main();

        foreach(bool valid in new[]{false,true}){
            t=new();
            if(valid)t.Add(Vito,1);
            t.Play("ST10-004");
            if(valid)t.Do("effect");
            Check(t.Me.Board.Single().Rush==valid,"Sanji checks a character, excluding opposing leader");
            t.Main();
        }
    }

    static void ReturnedDon()
    {
        var t=new Table();
        var heat=t.Add(Heat);t.Play(Kid);t.Do("returnDon");t.Do("effect");t.Do("effect");
        Check(t.Me.Leader.ThroughPower==1000 && heat.ThroughPower==2000 && heat.Reacted,"Kid then Heat");
        var other=t.Add(Kid);
        t.Attack(other,t.Opp.Leader);t.Do("returnDon");t.Do("effect");
        Check(t.Me.Leader.ThroughPower==2000 && heat.ThroughPower==2000 && t.S.Phase=="block","Heat once only");

        t=new(owner:1);
        heat=t.Add(Heat);
        var wire=t.Add(Wire);
        t.Counter("ST04-016");t.Do("returnDon");t.Pick(t.Me.Leader);t.Do("effect");
        Check(t.Me.Hand is [Small] && wire.Reacted && !heat.Reacted,"Wire draws on opponent turn before discarding");
        t.Do("discard");
        Check(t.Me.Trash.Contains(Small) && t.S.Phase=="counter","Wire resumes counter");
    }

    static void DonEffects()
    {
        var t=new Table();
        t.Play("ST10-009",1);t.Do("pay");t.Do("addDon",a=>a.Amount==1);
        Check(t.Me.Active==1 && t.Me.Rested==5,"Jean Bart pays one for one active DON");
        t.Main();
        t=new();
        var small=t.Add(Two,1);t.Add(Vito,1);
        t.Play("ST10-017");
        Check(t.Moves.Length==2,"Punk Vise cost ≤2");
        t.Pick(small);t.Do("addDon",a=>a.Amount==1);
        Check(t.Me.Rested==4 && small.Rested,"Punk Vise main adds rested DON");
        t.Main();
        t=new(owner:1);t.Trigger("ST10-017");t.Do("addDon",a=>a.Amount==1);
        Check(t.Me.Active==1 && t.Me.Rested==0,"trigger adds active DON without resting a character");
        t.Main();
    }

    static void NewGenesisSearch()
    {
        foreach(bool take in new[]{true,false}){
            var t=new Table(Uta);
            t.Me.Draw=[Vito,Small,"ST05-004",NewGenesis];
            t.Play(NewGenesis);t.Do("effect");
            Check(t.Moves.Select(a=>a.Amount).Order().SequenceEqual([0,2]),"FILM excluding New Genesis");
            t.Do("search",a=>a.Amount==(take?2:0));
            while(t.S.Look!=null)t.Do("bottom",a=>a.Amount==1);
            Check(t.Me.Hand.Count==(take?1:0) && t.Me.KnownBottom==(take?2:3),"bottom remaining cards first");
            t.Do("select",a=>a.Amount==1);
            Check(t.Me.Active==1,"ready DON even when taking no cards");
            t.Main();
        }
        var order=new Table();
        order.Play("ST12-014");order.Do("effect");
        Check(order.Moves.Count(a=>a.Kind=="orderTop")==6 && order.Moves.Count(a=>a.Kind=="orderBottom")==6,
            "Duval places all three cards together");
        order.Do("orderTop",a=>a.Targets is [3,1,2]);
        Check(order.Me.Draw[^1]==Vito,"order from top");
        order.Main();
    }

    static void ReadyAndPower()
    {
        var t=new Table("ST12-001");
        var cost=t.Add(Two);t.Add(Small);var ready=t.Add(Ace,rested:true);t.Add(Kid,rested:true);
        t.Fund(1);t.Do("attach",a=>a.Target==t.Me.Leader.Uid);t.Attack(t.Me.Leader,t.Opp.Leader);
        Check(t.Moves.Count(a=>a.Kind=="returnCost")==3,"return requires at least two cost");
        t.Do("returnCost",a=>a.Target==cost.Uid);
        Check(t.Moves.Length==2,"no ready above 7000 power");
        t.Pick(ready);
        Check(!ready.Rested && t.Me.Hand is [Two] && t.Me.Leader.Reacted && t.S.Phase=="block","return before ready");

        t=new(owner:1);t.Trigger("ST12-002");
        Check(t.Me.Board.Single().Id=="ST12-002","Kuina from Life");
        t.Main();
        t=new();
        var kuina=t.Add("ST12-002");var page=t.Add(Page,1);t.Add(Ace,1);
        t.Do("activate",a=>a.Source==kuina.Uid);t.Do("restSelf");
        Check(kuina.Rested && t.Moves.Length==2,"rest Kuina before choosing cost ≤4");
        t.Pick(page);Check(page.Rested,"rest opposing character");t.Main();

        foreach(bool enough in new[]{false,true}){
            t=new();if(enough)t.Opp.Life.Add(Small);
            var slash=t.Add("ST01-013",rested:true);t.Add(Page,rested:true);
            t.Play("ST12-007",2);t.Do("pay");
            if(enough){Check(t.Moves.Length==2,"Rika only readies Slash");t.Pick(slash);}else t.Do("unmet");
            Check(t.Me.Rested==4 && slash.Rested!=enough,"payment before life gate");t.Main();

            t=new();var sanji=t.Add("ST12-011");
            t.Me.Hand=[..Enumerable.Repeat(Small,enough?5:6)];
            t.Fund(1);t.Do("attach",a=>a.Target==sanji.Uid);t.Attack(sanji,t.Opp.Leader);
            t.Do(enough?"effect":"unmet");
            Check(sanji.ThroughPower==(enough?2000:0),"Sanji hand threshold");
        }
    }

    static void Brothers()
    {
        foreach(var (child,adult) in new[]{("ST13-007","OP09-027"),("ST13-010",Ace)}){
            foreach(bool match in new[]{false,true}){
                var t=new Table();
                var unit=t.Add(child);t.Me.Life[^1]=match?adult:child;
                t.Do("activate",a=>a.Source==unit.Uid);t.Do("trashSelf");
                Check(t.Me.Trash is [var paid] && paid==child && t.Moves.Any(a=>a.Kind=="playLife")==match,
                    "pay child to reveal matching five-cost character");
                if(match){
                    t.Do("playLife");t.Do("effect");
                    Check(t.Me.Leader.ThroughPower==2000 && t.Me.Board.Single().Id==adult,"leader bonus after play");
                    if(adult==Ace){t.Do("effect");Check(t.Me.Board.Single().Rush,"Ace after reducing Life");}
                }else{
                    t.Do("decline");
                    Check(t.Me.Leader.ThroughPower==0 && t.Me.KnownLife is [1] && t.Me.FaceUp==null,
                        "no bonus on mismatch, reveal without flipping");
                }
                t.Main();
            }
        }
        var high=new Table();
        high.Me.Life.Add(Vito);high.Play(Ace);high.Do("unmet");
        Check(!high.Me.Board.Single().Rush,"no Rush at three Life");
    }

    static void Counters()
    {
        var t=new Table(owner:1);
        var victim=t.Add(Two,1);t.Add(Small,1);
        t.Counter("ST10-015");t.Pick(t.Me.Leader);
        Check(t.Moves.Length==2 && t.S.Fight?.Boost==2000,"counter boost before KO ≤2000");
        t.Pick(victim);Check(t.Opp.Trash is [Two] && t.S.Phase=="counter","resume after KO");

        foreach(bool zero in new[]{false,true}){
            t=new(owner:1);if(zero)t.Me.Life.Clear();
            t.Counter(Jet);t.Pick();t.Do(zero?"effect":"unmet");
            Check(t.Me.Hand.Count==(zero?1:0),"Jet draws at zero even with no boost target");
        }
        t=new(owner:1);t.Me.Hand.Add(Page);t.Trigger(Jet);
        t.Do("takeLife",a=>a.Target==0);t.Do("handLife",a=>a.Hand==0);
        Check(t.Me.Hand is [Small] && t.Me.Life is [Two,Page] && t.Me.KnownToSelf is [1],"bottom Life to hand, replace on top");
        t.Main();
        t=new(owner:1);t.Me.Trash=[Vito,Two,Jet];t.Trigger(Giant);
        Check(t.Moves.Single(a=>a.Amount>0).Amount==2,"recover only characters of cost ≤2");
        t.Do("recover",a=>a.Amount>0);
        Check(t.Me.ShownHand is [Two],"public recovery");
        t.Main();
    }

    static void BigCharacters()
    {
        foreach(bool qualifies in new[]{false,true}){
            var t=new Table();
            t.Add(Kid).TurnCost=qualifies?1:0;
            t.Add(Kid,1).TurnCost=1;
            t.Me.Hand=[..Enumerable.Repeat(Small,6)];
            t.Play("ST14-006");if(qualifies)t.Do("effect");
            Check(t.Me.Hand.Count==(qualifies?7:6),"Nami checks own current cost and six remaining cards");
            t.Main();

            t=new(owner:1);t.Add(Kid).TurnCost=qualifies?1:0;t.Add(Kid,1).TurnCost=1;
            t.Me.Hand=[Giant];t.Fund(1);
            t.Attack(t.Opp.Leader,t.Me.Leader);t.Do("pass");
            Check(t.Moves.Any(a=>a.Kind=="counterEvent")==qualifies,"Giant Rifle own field only");
            if(qualifies){
                t.Do("counterEvent");t.Pick(t.Me.Leader);
                Check(t.S.Fight?.Boost==3000,"Giant Rifle +3000");
            }
        }
        var robin=new Table();
        robin.Add(Kid).TurnCost=1;
        var target=robin.Add(Page,1);
        robin.Play("ST14-007");robin.Pick(target);
        Check(target.TurnCost==-5,"Robin on play");
        var attacker=robin.Add("ST14-007");
        robin.Attack(attacker,robin.Opp.Leader);robin.Pick(target);
        Check(target.TurnCost==-10,"Robin on attack");

        var white=new Table();
        var victim=white.Add(Vito,1);white.Add(Page,1);
        white.Play(Newgate);white.Do("attachRested",a=>a.Target==white.Me.Leader.Uid);
        var unit=white.Me.Board.Single();
        white.Do("activate",a=>a.Source==unit.Uid);white.Do("restSelf");
        Check(white.Me.Leader.Attached==1 && unit.Rested && white.Moves.Length==2,"attach then rest Newgate");
        white.Pick(victim);Check(white.Opp.Trash is [Vito],"Newgate KO");
        white.Main();
    }

    static void BounceAndDeploy()
    {
        foreach(bool warlord in new[]{true,false}){
            var t=new Table(warlord?Croc:Luffy);
            t.Add(Page);var enemy=t.Add(Two,1);t.Add(Ace,1);
            t.Play("ST17-002");
            var law=t.Me.Board.Last();
            t.Do("returnCost",a=>a.Target==law.Uid);
            Check(t.Me.Hand is ["ST17-002"],"Law may pay by returning himself");
            if(warlord){
                Check(t.Moves.Length==3,"bounce either side, cost ≤4");
                t.Pick(enemy);
            }else t.Do("unmet");
            Check(t.Opp.Hand.Count==(warlord?1:0),"Warlord gate after cost");
            t.Main();
        }
        foreach(int count in new[]{0,1}){
            var t=new Table();
            if(count>0)t.Me.Hand.Add(Page);
            t.Play("ST18-002",4);t.Do(count>0?"discard":"effect");t.Do("effect");
            Check(t.Me.Hand is [Small,Two] && t.Me.Trash.Count==count,"O-Nami discard before drawing two");
            t.Main();
        }
        var purple=new Table();
        purple.Me.Hand=[Page,"ST18-002",Two,Kid];
        purple.Play("ST18-005");purple.Do("returnDon");
        Check(purple.Moves.Single(a=>a.Hand>=0).Hand==1,"only purple Straw Hats of cost ≤5");
        purple.Do("deploy",a=>a.Hand==1);
        Check(purple.Me.Total==6 && purple.Me.Board[^1].Id=="ST18-002","deploy after payment, no draw under eight DON");
        purple.Main();
    }
}
