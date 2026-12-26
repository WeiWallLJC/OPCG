using System.Text.Json;
using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class CostWindowTests
{
    const string Leader="ST14-001",Jinbe="ST14-004",Haredas="ST14-008",Franky="ST14-009",
        Heracles="ST14-011",Luffy="ST14-012",Event="ST14-016",Sunny="ST14-017";
    static void Check(bool ok,string why){
        if(!ok)throw new InvalidOperationException("ST14: "+why);
    }
    static int Value(Table t,Piece u,string field){
        var game=new Referee(CardLibrary.Current.Value.Ready,t.S);
        var me=JsonSerializer.SerializeToElement(game.Project(0,0,false,[]),Wire.Json).GetProperty("me");
        var piece=u==t.Us.Leader?me.GetProperty("leader"):
            me.GetProperty("board").EnumerateArray().Single(x=>x.GetProperty("uid").GetInt32()==u.Uid);
        return piece.GetProperty(field).GetInt32();
    }
    static int Cost(Table t,Piece u)=>Value(t,u,"cost");
    static int Power(Table t,Piece u)=>Value(t,u,"power");
    static void Pick(Table t,Piece u)=>t.Do("select",m=>m.Target==u.Uid);
    public static void Run(){
        OpeningDonCosts();
        UnpaidReplay();
        Auras();
        MainEffects();
        Events();
        Protection();
    }

    static void OpeningDonCosts(){
        static void LeaveActive(Table t,int count){
            var don=t.Us.Don!;
            don.Move(t.S,0,"active","rested",don.Ids("active").Skip(count).ToArray());
        }
        // These main effects require active DON before activation, even though
        // the separate pay step lets the player choose which DON to rest.
        foreach(var (id,fee) in new[]{("EB04-032",2),("EB06-001",1),("OP05-119",1),
            ("OP13-026",1),("OP18-084",4),("P-011",1)}){
            bool leader=CardLibrary.Current.Value.Ready[id].Kind==CardKind.Leader;
            var t=new Table(leader?id:"ST01-001");
            var source=leader?t.Us.Leader:t.Spawn(t.Us,id);
            LeaveActive(t,fee-1);
            Check(!t.Moves.Any(m=>m.Kind=="activate" && m.Source==source.Uid),id+" cannot pay");
            var don=t.Us.Don!;
            don.Move(t.S,0,"rested","active",[don.Ids("rested").Last()]);
            var ids=don.Ids("active");
            t.Do("activate",m=>m.Source==source.Uid);
            Check(t.Us.Active==fee && t.Moves.Any(m=>m.Kind=="pay" && m.Cost==fee),id+" can pay exact cost");
            t.Do("pay",don:ids);
            Check(t.Us.Active==0 && ids.All(i=>don.Ids("rested").Contains(i)),id+" paid once");
        }

        var discard=new Table("OP17-020");
        LeaveActive(discard,0);
        discard.Us.Hand.Add("ST01-003");
        Check(discard.Moves.Single(m=>m.Kind=="activate").Hand==0,"alternative discard remains available");

        var optional=new Table();
        LeaveActive(optional,1);
        optional.Play("OP17-036");
        Check(optional.Us.Active==0 && optional.Moves.Single().Kind=="decline","optional extra event cost");
    }

    static void UnpaidReplay(){
        static void Reject(Func<Game> run,string code){
            try{run();}catch(RuleException e) when(e.Code==code){return;}
            throw new InvalidOperationException("unpaid activation accepted: "+code);
        }
        var setup=Samples.Demo();
        int i=Array.FindIndex(setup.Cards,c=>c.Id=="NORTH");
        setup.Cards[i]=setup.Cards[i] with {Abilities=[new(Timing.Main,Operation.Sequence,1,
            Plan:new([new(Operation.PayDon,2),new(Operation.Draw)],Once:false))]};
        var g=new Game(setup,0,14);
        foreach(string kind in new[]{"keep","keep"})g=g.Step(g.Status.Actor,g.Revision,g.Actions.Single(m=>m.Kind==kind).Key);
        // Captured with the former field activation check, at one available DON.
        var start=g.Export();
        var activate=new Entry(2,0,"activate:1:-1:-1:1","6FDDB21025AF3374E7FEF83C64FE07B0AB56C288CFFEB6AFA52A76A341C5ED1C");
        var decline=new Entry(3,0,"decline:1:0:0:-","78EB664FB3622270519CDA4F233AC21715BB60A4A79F80181EE3BCB605269FB0");
        Record Old(params Entry[] steps)=>start with {Steps=[..start.Steps,..steps]};
        var record=Old(activate,decline);
        var replay=Game.Load(record);
        Check(replay.Export().Steps.SequenceEqual(record.Steps),"preserve both historical frames");
        Reject(()=>g.Step(0,2,activate.Key),"illegal");
        Reject(()=>replay.Undo(2).Step(0,2,activate.Key),"illegal");
        Reject(()=>Game.Load(Old(activate)),"illegal");
        Reject(()=>Game.Load(Old(activate,decline with {Key="end:-1:-1:-1:0"})),"illegal");
        Reject(()=>Game.Load(Old(activate with {Check=""},decline)),"diverged");
        Reject(()=>Game.Load(Old(activate,decline with {Check=""})),"diverged");
        Reject(()=>Game.Load(Old(activate,decline with {Seat=1})),"actor");
    }

    static void Auras(){
        var t=new Table(Leader);
        var red=t.Spawn(t.Us,"ST01-012");
        var nonCrew=t.Spawn(t.Us,Jinbe);
        var black=t.Spawn(t.Us,Franky);
        t.Play(Sunny);t.Do("effect");
        Check(t.Us.Hand.Count==1 && Cost(t,red)==5 && Cost(t,nonCrew)==3 && Cost(t,black)==6,
            "Sunny draws once and raises only black Straw Hats");
        t.Do("attach",m=>m.Target==1);
        Check(Cost(t,red)==6 && Cost(t,nonCrew)==4 && Cost(t,black)==7 && Power(t,t.Us.Leader)==6000,
            "leader boosts every character before the power threshold");
        t.Play(Luffy);
        var luffy=t.Us.Board.Last();
        bool Rush()=>t.Moves.Any(m=>m.Kind=="attack" && m.Source==luffy.Uid && m.Target==2);
        Check(t.Us.Active==0 && Cost(t,luffy)==10 && Rush() && Power(t,t.Us.Leader)==7000,
            "pay printed eight, then count the fresh character itself at ten");
        t.Us.Stage!.Silenced=true;
        Check(Cost(t,luffy)==9 && !Rush(),"Rush disappears immediately when the stage is silenced");
        t.Us.Stage.Silenced=false;
        t.Us.Don!.Move(t.S,0,"attached","rested",t.Us.Don.Ids("attached",1),source:1);
        Check(Cost(t,luffy)==9 && !Rush() && Power(t,t.Us.Leader)==5000,"both leader effects require attached DON");

        t=new("ST06-001");
        black=t.Spawn(t.Us,Franky);
        t.Play(Sunny);
        Check(t.S.Phase=="main" && t.Us.Hand.Count==0 && Cost(t,black)==6,
            "a non-Crew leader loses the draw but the stage aura remains");
    }

    static void MainEffects(){
        var t=new Table(Leader);
        var target=t.Spawn(t.Us,Franky);
        var source=t.Spawn(t.Us,Haredas);
        t.Spawn(t.Us,"ST01-012");
        t.Spawn(t.Us,Jinbe);
        t.Do("attach",m=>m.Target==1);
        t.Do("activate",m=>m.Source==source.Uid);t.Do("restSelf");
        Check(t.Moves.Single(m=>m.Target>=0).Target==target.Uid,"black AND Straw Hat required");
        Pick(t,target);t.Do("effect");t.Do("discard");
        Check(source.Rested && t.Us.Trash.Single()=="ST01-012" && Cost(t,target)==8 &&
            Power(t,t.Us.Leader)==7000,"Haredas tests current cost after the boost, then draws and discards");
        t.Do("end");
        Check(Cost(t,target)==8 && Power(t,t.Us.Leader)==6000,"boost and leader power persist through opposing turn");
        t.Do("end");
        Check(Cost(t,target)==5 && target.ThroughCost==0 && Power(t,t.Us.Leader)==5000,"expiry and refresh");

        t=new(Leader);
        target=t.Spawn(t.Us,"ST14-005");
        source=t.Spawn(t.Us,Haredas);
        var jinbe=t.Spawn(t.Us,Jinbe);
        var heracles=t.Spawn(t.Us,Heracles);
        t.Do("activate",m=>m.Source==source.Uid);t.Do("restSelf");Pick(t,target);t.Do("unmet");
        Check(Cost(t,target)==6 && t.Us.Draw.Count==5,"below eight keeps the cost bonus but skips both hand changes");
        t.Do("activate",m=>m.Source==jinbe.Uid);Pick(t,target);
        Check(!jinbe.Rested && !t.Moves.Any(m=>m.Kind=="activate" && m.Source==jinbe.Uid),"Jinbe is once per turn");
        t.Do("activate",m=>m.Source==heracles.Uid);t.Do("restSelf");Pick(t,target);
        Check(heracles.Rested && Cost(t,target)==10,"individual temporary increases stack");
        target.TurnCost=-11;
        Check(Cost(t,target)==0,"clamp only after all modifiers");
    }

    static void Events(){
        var t=new Table(Leader);
        var target=t.Spawn(t.Us,Jinbe);
        t.Play(Event);t.Do("effect");Pick(t,target);
        Check(Cost(t,target)==6 && t.Us.Hand.Single()=="ST01-012","main draws and accepts non-Crew");
        t=new(Leader);
        var eligible=t.Spawn(t.Them,"ST14-005");
        var tooBig=t.Spawn(t.Them,Jinbe);
        eligible.TurnCost=-1;tooBig.TurnCost=1;
        t.S.Owner=1;t.S.Phase="trigger";t.S.RevealedToOwner=Event;
        t.Do("trigger");
        Check(t.Moves.Single(m=>m.Target>=0).Target==eligible.Uid,"trigger checks current cost, not printed cost");
        Pick(t,eligible);
        Check(t.Them.Board.Single()==tooBig && t.Them.Trash.Single()==eligible.Id,"trigger resolves KO");
    }

    static void Protection(){
        foreach(bool attached in new[]{false,true})foreach(bool large in new[]{false,true}){
            var t=new Table(Leader);
            var franky=t.Spawn(t.Us,Franky);
            if(large)t.Spawn(t.Us,"ST14-013");
            t.Spawn(t.Them,"ST14-013");
            if(attached)t.Do("attach",m=>m.Target==franky.Uid);
            Check(Power(t,franky)==(attached?7000:6000),"no own-turn defensive power");
            t.Do("end");
            bool immune=attached && large;
            Check(Power(t,franky)==(immune?8000:6000),"only our own six-cost character enables Franky");
            t.Them.Hand.Add("ST14-003");
            t.Do("play",m=>m.Hand==t.Them.Hand.Count-1);Pick(t,franky);
            Check(t.Us.Board.Contains(franky)==immune,"opponent's KO obeys both gates");
            if(!immune)continue;
            // The same turn can also contain effects controlled by Franky's owner.
            t.S.Phase="effect";t.S.Actor=0;
            t.S.Queue.Add(new(0,-1,Event,new(Timing.Trigger,Operation.Sequence,1,
                Plan:new([new(Operation.KnockOut,Aim:Aim.BothCharacters)]))));
            Pick(t,franky);
            Check(!t.Us.Board.Contains(franky),"Franky is vulnerable to his own side's KO");
        }
    }
}
