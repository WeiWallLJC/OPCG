namespace CardLab;

internal static class PoolTests
{
    static void Check(bool ok,string reason){
        if(!ok)throw new InvalidOperationException("Card pool: "+reason);
    }

    // Exercise interactions between unrelated sets. The synthetic leaders in
    // this test have all colors so the test can freely mix cards. These games
    // are not part of a training set or an estimate of deck performance.
    public static void Run(int rounds=2)
    {
        DrillScoreTests.Run();
        var lib=CardLibrary.Current.Value;
        // Do not allow an unregistered card to silently disappear from training.
        var expected=File.ReadLines(Program.Table).Select(line=>line.Split('\t',2)[0])
            .Where(id=>!CardLibrary.Excluded.ContainsKey(id)).ToHashSet(StringComparer.Ordinal);
        var missing=expected.Except(lib.Ready.Keys).ToArray();
        Check(expected.Count>0 && missing.Length==0,"unregistered cards "+string.Join(", ",missing));
        Check(expected.SetEquals(lib.Ready.Keys),"unlisted card or excluded ID registered for training");
        Check(lib.Candidates.Count==0,"unreviewed cards remain");
        var all=lib.Ready.Values.OrderBy(c=>c.Id,StringComparer.Ordinal).ToArray();
        var leaders=all.Where(c=>c.Kind==CardKind.Leader).ToArray();
        var main=all.Where(c=>c.Kind!=CardKind.Leader).ToArray();
        string[] colors=["Red","Green","Blue","Purple","Black","Yellow"];
        int games=0,steps=0;
        var dealt=new HashSet<string>();
        var rng=new Random(112302);
        int pairs=Math.Max((leaders.Length+1)/2,(main.Length+99)/100);
        for(int round=0;round<rounds;round++){
            rng.Shuffle(main);rng.Shuffle(leaders);
            for(int pair=0;pair<pairs;pair++){
                var cards=new Dictionary<string,Card>();
                Deck Make(int seat){
                    int i=pair*2+seat;
                    var leader=leaders[i%leaders.Length] with {Colors=colors,DeckTrait=null,MaxDeckCost=null,MaxDeckEventCost=null};
                    cards[leader.Id]=leader;
                    var ids=new List<string>();
                    for(int slot=0;slot<50;slot++){
                        var card=main[(50*i+slot)%main.Length];
                        ids.Add(card.Id);cards[card.Id]=card;
                    }
                    return new(leader.Id,[..ids]);
                }
                Deck[] decks=[Make(0),Make(1)];
                dealt.UnionWith(cards.Keys);
                int seed=rng.Next();
                var game=new Game(new([..cards.Values],decks),round%2,seed);
                try{
                    while(game.Status.Actor>=0){
                        game.Audit();
                        SampledForkTests.Sample(game,game.Revision);
                        var moves=game.Actions;
                        var selected=moves[rng.Next(moves.Count)];
                        int[]? paid=null;
                        if(selected.Don is {} payment){
                            var allowed=payment.Eligible.ToArray();
                            rng.Shuffle(allowed);
                            paid=allowed[..payment.Count];
                        }
                        game=game.Step(game.Status.Actor,game.Revision,selected.Key,donIds:paid);
                    }
                    game.Audit();
                    var log=game.Export();
                    Check(Game.Load(Wire.Copy(log)).Status==game.Status,"end state changed on reload");
                    games++;steps+=game.Revision;
                }catch(Exception ex){
                    throw new InvalidOperationException($"pool round={round} pair={pair} seed={seed} step={game.Revision}",ex);
                }
            }
        }
        Check(dealt.Count==all.Length,"an implemented card was never included");
        Console.WriteLine($"PASS mixed pool: {dealt.Count} unique cards in {games} test games, {steps} decisions");
    }

    public static void PaymentsAndLife(){
        var pool=CardLibrary.Current.Value.Ready;
        State s=new(){Owner=0,Actor=0,Turn=7,Phase="main"};
        Referee r=new(pool,s);
        Side us=s.Sides[0],them=s.Sides[1];
        void Reset(){
            s=new(){Owner=0,Actor=0,Turn=7,Phase="main"};r=new(pool,s);us=s.Sides[0];them=s.Sides[1];
            us.Leader=new(1,"ST08-001",0);them.Leader=new(2,"ST09-001",0);
            for(int seat=0;seat<2;seat++){
                var side=s.Sides[seat];side.Bind(new(seat));
                side.Draw=["ST01-003","ST01-004","ST01-005","ST01-003","ST01-004","ST01-005"];
                side.Life=["ST01-003","ST01-004"];side.Hand=[];
                side.Don!.Move(s,seat,"deck","active",side.Don.Ids("deck"));
            }
        }
        Piece Spawn(Side owner,string id){
            var piece=new Piece(s.Next++,id,1){Pool=owner.Don};
            owner.Board.Add(piece);return piece;
        }
        void Do(string kind,Func<Choice,bool>? predicate=null){
            var possible=r.Legal();
            var m=possible.FirstOrDefault(x=>x.Kind==kind && (predicate==null||predicate(x)));
            if(m==null)throw new Exception(kind+" unavailable, choices "+string.Join("/",possible.Select(x=>x.Kind)));
            r.Apply(m);
        }
        Reset();
        us.Hand=["OP04-041","ST01-004","ST01-005"];Do("play",a=>a.Hand==0);
        Do("discardCost",a=>a.Targets?.Length==2);
        Check(us.Hand.Count==0 && us.Trash.Count==2,"discard two simultaneously");
        Reset();
        us.Hand=["OP18-061"];us.Draw=["ST01-003","ST01-004","ST01-017","ST04-017","ST01-003","ST01-005"];
        Do("play");Do("effect");Do("search",a=>a.Targets?.Length==2);
        Check(us.Hand.Order().SequenceEqual(new[]{"ST01-017","ST04-017"}) && us.ShownHand?.Count==2,"public pair from top five");
        Reset();
        var attacker=Spawn(us,"ST04-003");var target=Spawn(them,"ST09-010");target.Rested=true;
        Do("attack",a=>a.Source==attacker.Uid && a.Target==target.Uid);Do("pass");Do("resolve");Do("saveLife",a=>a.Amount==0);
        Check(them.Board.Contains(target) && them.Life.Count==1 && them.Trash.Single()=="ST01-003","bottom Life replaces battle KO");
        attacker.Rested=false;
        Do("attack",a=>a.Source==attacker.Uid && a.Target==target.Uid);Do("pass");Do("resolve");
        Check(them.Board.Count==0 && them.Life.Count==1,"only once per turn");
        Check(r.Legal().All(x=>x.Kind=="attachRested"),"KO queues leader effect");
        Reset();
        us.Hand=["ST07-015"];them.Life.Clear();Do("play");Do("effect");
        Check(s.Actor==1 && r.Legal().Length==2,"defending player chooses at zero Life");
        Do("loseLife");Check(s.Phase=="main" && s.Actor==0 && us.Life.Count==2,"no-op at zero");
        Reset();
        var body=Spawn(us,"ST01-003");them.Hand=["EB01-010"];
        Do("attack",a=>a.Source==body.Uid);Do("pass");Do("counterEvent");Do("select",a=>a.Target==body.Uid);
        Check(s.Fight==null && us.Board.Count==0 && s.Phase!="counter","counter can remove the attacker");
        Console.WriteLine("PASS two-card choices, KO replacement, opponent decisions and attack cancellation");
    }
}
