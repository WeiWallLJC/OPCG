using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class Pack37Tests
{
    const string Luffy="ST37-001",Nami="ST37-005",Guards="ST37-012",Counter="ST37-015",Trash="ST37-017",
        Leader="ST38-001",Sunday="ST38-003",Croc="ST38-008",Bentham="ST38-010",Bounce="ST38-015",
        Poison="ST38-017",Former="ST30-014",Plain="ST01-008";

    static void Check(bool ok,string message)
    {
        if(!ok)throw new InvalidOperationException("ST37/38: "+message);
    }
    static void Attack(Table t,Piece attacker,Piece target)=>
        t.Do("attack",m=>m.Source==attacker.Uid && m.Target==target.Uid);
    static void Select(Table t,Piece? target)=>t.Do("select",m=>m.Target==(target?.Uid??-1));
    static void Trigger(Table t,string id)
    {
        t.Us.Life=[id];t.Do("end");Attack(t,t.Them.Leader,t.Us.Leader);
        t.Do("pass");t.Do("resolve");t.Do("trigger");
    }

    public static void Run()
    {
        var library=CardLibrary.Current.Value;
        Check(Pack37.Ids.All(library.Ready.ContainsKey),"missing reviewed cards");
        Construction(library);
        EndLimit();
        Redirect();
        OnlyAlabasta();
        PayByKO();
        TwoModes();
        IndependentTargets();
    }

    static void Construction(CardLibrary library)
    {
        var cards=library.Ready.Values.Where(c=>c.Kind!=CardKind.Leader && c.Traits?.Contains("AlabastaKingdom")==true &&
            c.Colors.All(library.Ready[Luffy].Colors.Contains)).OrderBy(c=>c.Id,StringComparer.Ordinal);
        var deck=new Deck(Luffy,cards.SelectMany(c=>Enumerable.Repeat(c.Id,4)).Take(50).ToArray());
        library.Build(deck,deck);
        var bad=new Deck(Luffy,[Plain,..deck.Cards.Skip(1)]);
        try{library.Build(deck,bad);}
        catch(RuleException e) when(e.Code=="deck_trait"){return;}
        throw new InvalidOperationException("ST37-001 accepted an off-trait card of the correct color");
    }

    static void EndLimit()
    {
        foreach(bool spend in new[]{false,true}){
            var t=new Table(Luffy);
            t.Us.Hand=[Nami,Counter,Trash,Guards,Nami,Counter];
            if(!spend)t.Us.Hand.Add(Guards);
            t.Them.Leader.TurnPower=2000;
            Attack(t,t.Us.Leader,t.Them.Leader);t.Do("effect");t.Do("effect");
            Check(t.Us.Hand.Count==(spend?8:9) && t.S.AtEnd?.Count==1,"draw two on attack, delay the limit");
            t.Do("pass");t.Do("resolve");
            if(spend)t.Do("play",m=>m.Hand==0);
            var hand=t.Us.Hand.ToArray();
            t.Do("end");
            if(spend)t.Do("effect");
            else{
                t.Do("pickDiscard",m=>m.Hand==8);
                Check(t.Us.Hand.SequenceEqual(hand) && !t.Moves.Any(m=>m.Hand==8),"discard together, no duplicate slot");
                t.Do("pickDiscard",m=>m.Hand==0);
                Check(t.Us.Hand.SequenceEqual(hand[1..8]),"choose which seven to retain");
            }
            Check(t.S.Owner==1 && t.Us.Hand.Count==7 && t.Us.Trash.Count==(spend?0:2),
                "check remaining cards at end of turn, not at attack");
        }
        var idle=new Table(Luffy);
        idle.Us.Hand=Enumerable.Repeat(Nami,9).ToList();idle.Do("end");
        Check(idle.S.Owner==1 && idle.Us.Hand.Count==9,"no attack means no delayed discard");
    }

    static void Redirect()
    {
        var t=new Table(Luffy);
        var another=t.Spawn(t.Them,"ST02-002");
        t.Play(Guards);
        var guard=t.Us.Board.Single();
        Check(t.Moves.Any(m=>m.Kind=="attack" && m.Source==guard.Uid),"rush");
        t.Us.Hand=[Nami,Counter];t.Do("end");Attack(t,t.Them.Leader,t.Us.Leader);
        t.Do("discardCost",m=>m.Hand==0);t.Do("select");
        Check(t.S.Fight?.To==guard.Uid && !guard.Rested && t.Us.Trash.Single()==Nami,"redirect without resting");
        t.Do("pass");t.Do("resolve");Attack(t,another,t.Us.Leader);
        Check(t.S.Phase=="block" && t.S.Fight?.To==t.Us.Leader.Uid,"once per turn");
        t=new();t.Spawn(t.Us,Guards);t.Us.Hand=[Nami];t.Do("end");Attack(t,t.Them.Leader,t.Us.Leader);
        t.Do("discardCost");t.Do("unmet");
        Check(t.Us.Hand.Count==0 && t.S.Fight?.To==t.Us.Leader.Uid,"leader condition follows payment");
    }

    static void OnlyAlabasta()
    {
        foreach(int count in new[]{0,1,2}){
            var t=new Table();
            if(count>0)t.Spawn(t.Us,Nami);
            if(count==2)t.Spawn(t.Us,Plain);
            var victim=t.Spawn(t.Them,Sunday);victim.TurnPower=5000;
            t.Play(Trash);
            if(count==1)Select(t,victim);else t.Do("unmet");
            Check(t.Them.Board.Count==(count==1?0:1) && t.S.Phase=="main","base power, direct trash without KO trigger");
            t.Us.Hand=[Counter];t.Do("end");Attack(t,t.Them.Leader,t.Us.Leader);t.Do("pass");t.Do("counterEvent");
            if(count==1)Select(t,t.Us.Leader);else t.Do("unmet");
            Check(t.S.Fight!.Boost==(count==1?4000:0),"only a nonempty all-Alabasta character area qualifies");
        }
        var test=new Table();
        var reduced=test.Spawn(test.Them,Sunday);reduced.UntilOwnEnd=-1000;
        test.Spawn(test.Them,Guards);
        Trigger(test,Counter);
        Check(test.Moves.Single(m=>m.Target>=0).Target==reduced.Uid,"counter trigger checks current power");
        Select(test,reduced);
        Check(test.S.Phase=="main" && test.Them.Trash.Single()==Sunday,"trash skips KO effects");
        test=new();test.Spawn(test.Them,Plain);Trigger(test,Trash);
        Check(test.Moves.Count(m=>m.Target>=0)==2 && test.Moves.All(m=>m.Amount<=1),"single trigger target");
        Select(test,test.Them.Leader);Check(test.Them.Leader.TurnPower==-3000,"trigger can target leader");
    }

    static void PayByKO()
    {
        var t=new Table(Leader);
        t.Spawn(t.Us,Former).TurnCost=3;t.Spawn(t.Us,Plain);
        Check(!t.Moves.Any(m=>m.Kind=="activate" && m.Source==t.Us.Leader.Uid),"no activation without a payable KO");
        var eligible=t.Spawn(t.Us,Sunday);eligible.TurnCost=-4;
        t.Us.Draw.Add(Bentham);
        t.Do("activate",m=>m.Source==t.Us.Leader.Uid);
        Check(t.Moves.Single(m=>m.Kind=="koCost").Target==eligible.Uid,"cost checks printed cost and Baroque Works");
        t.Do("koCost");t.Do("effect");
        Check(t.Us.Hand.Single()==Bentham && t.Us.Trash.Single()==Sunday,"leader draws before KO trigger resolves");
        t.Do("deploy",m=>m.Hand==0);Select(t,null);
        Check(t.Us.Board.Any(u=>u.Id==Bentham) && !t.Moves.Any(m=>m.Kind=="activate" && m.Source==t.Us.Leader.Uid),
            "KO effect can use the drawn card");
        t=new(Leader);t.Us.Hand=[Plain];Attack(t,t.Us.Leader,t.Them.Leader);
        t.Do("discardCost");t.Do("effect");
        Check(t.Us.Hand.Count==1 && t.Us.Trash.Single()==Plain,"attack discard before draw");
        t=new(Leader);Attack(t,t.Us.Leader,t.Them.Leader);t.Do("decline");
        Check(t.S.Phase=="block" && t.Us.Hand.Count==0,"no card, no draw");
    }

    static void TwoModes()
    {
        var t=new Table(Leader);
        t.Us.Trash=[Plain,Former,Croc];t.Play(Croc);t.Do("mode",m=>m.Amount==1);
        Check(t.Moves.Single(m=>m.Amount>0).Amount==2,"revive only qualifying Baroque Works characters");
        t.Do("fromTrash",m=>m.Amount==2);
        var croc=t.Us.Board.Single(u=>u.Id==Croc);
        croc.Rested=true;
        var foe=t.Spawn(t.Them,Plain);t.Do("end");t.Them.Leader.TurnPower=3000;
        Attack(t,t.Them.Leader,croc);t.Do("pass");t.Do("resolve");
        t.Do("mode",m=>m.Amount==2);Select(t,foe);
        Check(t.Them.Trash.Single()==Plain && t.Us.Board.Single().Id==Former,"independent choice on KO");
        foreach(int mode in new[]{1,2}){
            t=new(Leader);
            var own=t.Spawn(t.Us,Former);var enemy=t.Spawn(t.Them,Nami);
            t.Play(Bounce);t.Do("mode",m=>m.Amount==mode);
            Check(t.Moves.Count(m=>m.Target>=0)==2,"both sides eligible");
            Select(t,mode==1?own:enemy);
            Check(mode==1?t.Us.Hand.Single()==Former:t.Them.Draw[0]==Nami,"return or place on bottom");
        }
        t=new();t.Us.Hand=[Bounce];t.Do("end");Attack(t,t.Them.Leader,t.Us.Leader);t.Do("pass");
        t.Do("counterEvent");t.Do("effect");
        Check(t.Us.Leader.CombatPower==3000,"the counter does not require the leader trait");
    }

    static void IndependentTargets()
    {
        foreach(bool main in new[]{false,true})
        foreach(bool removeEnemy in new[]{false,true}){
            var t=new Table(Leader);
            var own=t.Spawn(t.Us,Former);t.Spawn(t.Us,Plain);
            var enemy=t.Spawn(t.Them,Plain);t.Spawn(t.Them,Croc);
            if(main)t.Play(Poison);else Trigger(t,Poison);
            Check(t.Moves.Single(m=>m.Target>=0).Target==enemy.Uid,"enemy cost limit");
            Select(t,removeEnemy?enemy:null);
            Check(t.Moves.Single(m=>m.Target>=0).Target==own.Uid,"own target trait");
            Select(t,removeEnemy?null:own);
            Check(t.Us.Board.Contains(own)==removeEnemy && t.Them.Board.Contains(enemy)!=removeEnemy,
                "either half of the main and trigger can be skipped");
        }
    }
}
