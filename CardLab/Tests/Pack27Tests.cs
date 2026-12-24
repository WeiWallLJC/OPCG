using System.Text.Json;
using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class Pack27Tests
{
    const string Pizarro="ST27-001",Kuzan="ST27-003",Momo="ST28-004",Usopp="ST29-002",Kaku="ST29-003",
        Nami="ST29-008",Lucci="ST29-013",Marco="ST30-008",Oars="ST30-009",Buggy="ST30-011",Galdino="ST30-014",
        Six="ST30-005",Seven="ST29-006",Teach="OP09-081",Fullalead="OP09-099";
    static void Check(bool ok,string why){
        if(!ok)throw new InvalidOperationException("ST27–30: "+why);
    }
    static void Pick(Table t,Piece u)=>t.Do("select",m=>m.Target==u.Uid);
    static int Power(Table t,Piece unit){
        var r=new Referee(CardLibrary.Current.Value.Ready,t.S);
        var me=JsonSerializer.SerializeToElement(r.Project(0,0,false,[]),Wire.Json).GetProperty("me");
        var u=unit==t.Us.Leader?me.GetProperty("leader"):me.GetProperty("board").EnumerateArray()
            .Single(x=>x.GetProperty("uid").GetInt32()==unit.Uid);
        return u.GetProperty("power").GetInt32();
    }
    static void Trigger(Table t,string id){
        t.S.Owner=1;t.S.Actor=0;t.S.Phase="trigger";t.S.RevealedToOwner=id;
    }
    static void EnemyEffect(Table t,Operation op,params Piece[] targets){
        t.S.Owner=t.S.Actor=1;t.S.Phase="effect";
        t.S.Queue.Add(new(1,-1,"ST14-016",new(Timing.Main,Operation.Sequence,1,
            Plan:new([new(op,targets.Length,Aim.EnemyUnit)]))));
        t.Do("select",m=>m.Targets!=null && m.Targets.Order().SequenceEqual(targets.Select(u=>u.Uid).Order()));
    }
    public static void Run(){
        Check(Pack27.Ids.All(CardLibrary.Current.Value.Ready.ContainsKey),"registration");
        PirateStage();
        SuppressOnPlay();
        RestedEntry();
        AttachedPayment();
        LifeThresholds();
        Protection();
        Distribution();
    }

    static void PirateStage(){
        foreach(bool matching in new[]{false,true}){
            var t=new Table(matching?Teach:"ST06-001");
            t.Play(Pizarro);t.Play("ST14-017");t.Us.Hand=[Six];
            var unit=t.Us.Board.Single();
            bool CanBoost()=>t.Moves.Any(m=>m.Kind=="activate" && m.Source==unit.Uid);
            Check(!CanBoost(),"an arbitrary stage cannot pay");
            t.Play(Fullalead);
            var stage=t.Us.Stage!;
            t.Do("activate",m=>m.Source==unit.Uid);t.Do("restCost");
            Check(stage.Rested && !unit.Rested,"rest only the named stage");
            t.Do(matching?"effect":"unmet");
            Check(unit.TurnPower==(matching?4000:0),"leader trait is tested after payment");
            Check(!t.Moves.Any(m=>m.Kind=="activate" && m.Source==stage.Uid),"the rested stage cannot pay a second cost");
            stage.Rested=false;
            Check(!CanBoost(),"once per turn even after readying");
            EnemyEffect(t,Operation.KnockOut,unit);t.Do("effect");
            Check(t.Us.Hand.SequenceEqual([Six,"ST01-012"]),"on-KO draw has no leader restriction");
        }
        var search=new Table(Teach);
        search.Play(Fullalead);
        search.Us.Hand=[Six];
        search.Us.Draw=["ST01-003",Marco,Kuzan,Seven];
        search.Do("activate",m=>m.Source==search.Us.Stage!.Uid);search.Do("discardCost");
        Check(search.Us.Stage!.Rested && search.Us.Trash.Single()==Six,"Fullalead pays both costs together");
        search.Do("effect");
        Check(search.Moves.Where(m=>m.Kind=="search" && m.Amount>0).Single().Amount==2,
            "Fullalead looks at three and can take only a Blackbeard Pirates card");
        search.Do("search",m=>m.Amount==2);search.Do("bottom",m=>m.Amount==1);
        Check(search.Us.Hand.Single()==Kuzan && search.Us.ShownHand!.Contains(Kuzan) &&
            search.Us.Draw.Take(2).Order().SequenceEqual(new[]{Marco,Seven}.Order()),"reveal the pick and return both misses");
    }

    static void SuppressOnPlay(){
        var t=new Table(Teach);
        t.Spawn(t.Them,Pizarro);
        t.Play(Usopp);
        Check(t.S.Phase=="main" && t.Us.Board.Single().Id==Usopp,"Teach suppresses the on-play ability, not the entry");
        t.Us.Hand=[Six,Seven];
        for(int i=0;i<2;i++){
            t.Do("activate",m=>m.Source==1);t.Do("discardCost",m=>m.Hand==0);t.Do("effect");
        }
        Check(t.Them.OnPlayLocked && t.S.Copy().Sides[1].OnPlayLocked && t.Us.Trash.Count==2 &&
            !t.Moves.Any(m=>m.Kind=="activate" && m.Source==1),"repeatable payment, no activation with an empty hand");
        t.Them.Hand=[Six];t.Them.Life[^1]="ST29-004";
        t.Do("attack",m=>m.Source==1 && m.Target==2);t.Do("pass");t.Do("resolve");
        t.Do("trigger");t.Do("discardCost");t.Do("playTrigger");
        Check(t.S.Phase=="main" && t.Them.Board.Last().Id=="ST29-004",
            "life trigger can play Sanji this turn but the on-play search is suppressed");
        t.Do("end");
        t.Them.Hand.Add(Usopp);t.Do("play",m=>m.Hand==t.Them.Hand.Count-1);
        Check(t.S.Phase=="main" && t.Them.OnPlayLocked,"lock survives Teach's end of turn");
        t.Them.Hand.Add(Usopp);
        t.S.AtEnd=[new(1,2,t.Them.Leader.Id,new(Timing.End,Operation.Sequence,1,
            Plan:new([new(Operation.Deploy,Where:new(Kind:CardKind.Character))])))];
        t.Do("end");t.Do("deploy",m=>m.Hand==t.Them.Hand.Count-1);
        Check(t.S.Phase=="main" && t.S.Owner==0 && !t.Them.OnPlayLocked && t.Them.Board.Count(u=>u.Id==Usopp)==2,
            "a play during end-step resolution is still suppressed");
        t.Do("end");
        t.Them.Hand.Add(Usopp);t.Do("play",m=>m.Hand==t.Them.Hand.Count-1);
        Check(t.Moves.Any(m=>m.Kind=="select"),"later turns regain on-play abilities");
    }

    static void RestedEntry(){
        var t=new Table();
        var kuzan=t.Spawn(t.Us,Kuzan);
        t.Us.Trash=[Pizarro,Kuzan,Six];
        EnemyEffect(t,Operation.KnockOut,kuzan);
        Check(t.Moves.Count(m=>m.Kind=="fromTrash" && m.Amount>0)==1 &&
            t.Moves.Any(m=>m.Kind=="fromTrash" && m.Amount==0),"optional revival checks trait and cost");
        t.Do("fromTrash",m=>m.Amount==1);
        Check(t.Us.Board.Single() is {Id:Pizarro,Rested:true},"Kuzan deploys rested");

        t=new();
        var marco=t.Spawn(t.Us,Marco);
        t.Us.Hand=[Kaku,Six,Seven];
        EnemyEffect(t,Operation.KnockOut,marco);
        Check(t.Moves.Single(m=>m.Kind=="discardCost").Hand==1,"exactly 6000 in hand");
        t.Do("discardCost");t.Do("effect");
        var returned=t.Us.Board.Single();
        Check(returned.Id==Marco && returned.Uid!=marco.Uid && returned.Rested && t.Us.Trash.Single()==Six,
            "Marco returns as a fresh rested instance");
    }

    static void AttachedPayment(){
        var t=new Table();
        var ally=t.Spawn(t.Us,Six);
        t.Play(Momo);
        var momo=t.Us.Board.Last();
        Check(Power(t,t.Us.Leader)==6000,"two life activates the leader bonus");
        t.Us.Life.Add("ST01-003");
        Check(Power(t,t.Us.Leader)==5000,"three life disables the leader bonus");
        t.Do("attach",m=>m.Target==1,[8]);
        Check(!t.Moves.Any(m=>m.Kind=="activate" && m.Source==momo.Uid),"one attached DON is insufficient");
        t.Do("attach",m=>m.Target==ally.Uid,[9]);t.Do("attach",m=>m.Target==ally.Uid,[10]);
        t.Do("activate",m=>m.Source==momo.Uid);
        var choice=t.Moves.Single(m=>m.Kind=="detachDon");
        Check(choice.Don is {Zone:"attached",Destination:"rested",Count:2} &&
            choice.Don.Eligible.Order().SequenceEqual([8,9,10]),"only attached numbered DON may pay");
        t.Do("detachDon",don:[10,8]);t.Do("effect");t.Do("effect");
        Check(t.Us.Leader.Attached==0 && ally.Attached==1 && t.Us.Rested==8 && t.Us.Total==10 &&
            t.Us.Don!.Ids("attached",ally.Uid).Single()==9,"payment can span two hosts without returning DON to deck");
        Check(Power(t,momo)==8000 && t.Moves.Any(m=>m.Kind=="attack" && m.Source==momo.Uid) &&
            !t.Moves.Any(m=>m.Kind=="activate" && m.Source==momo.Uid),"gain power and Rush");
        t.Us.Life.RemoveAt(2);t.Do("end");
        Check(!momo.Rush && Power(t,momo)==7000 && Power(t,t.Us.Leader)==5000,"own-turn bonuses expire");
    }

    static void LifeThresholds(){
        var t=new Table();
        var cheap=t.Spawn(t.Them,Usopp);cheap.TurnCost=-1;
        var other=t.Spawn(t.Them,Usopp);
        t.Play(Usopp);
        Check(t.Moves.Single(m=>m.Target>=0).Target==cheap.Uid,"Usopp considers adjusted cost");
        Pick(t,cheap);t.Do("end");t.Do("end");
        t.Them.Life.Add(Six);
        t.Do("attack",m=>m.Source==t.Us.Board.Single().Uid && m.Target==2);Pick(t,other);
        Check(other.Rested,"attack recounts rival life");
        t=new();
        var kaku=t.Spawn(t.Us,Kaku);
        Check(Power(t,kaku)==6000,"Kaku includes equality");
        t.Them.Life.RemoveAt(1);
        Check(Power(t,kaku)==5000,"Kaku switches off when ahead");
        t.Us.Life.Clear();t.S.Owner=1;
        Check(Power(t,kaku)==6000,"Kaku applies on the other turn");
        var three=t.Spawn(t.Them,Usopp);
        t.Spawn(t.Them,Kaku);
        Trigger(t,Kaku);t.Do("trigger");
        Check(t.Moves.Single(m=>m.Target>=0).Target==three.Uid,"Kaku trigger has a fixed cap");
        Pick(t,three);
        t=new();
        t.Us.Life[^1]=Lucci;
        var rival=t.Spawn(t.Them,Usopp);
        t.Spawn(t.Them,Kaku);
        t.S.Owner=t.S.Actor=1;
        t.Do("attack",m=>m.Source==2 && m.Target==1);t.Do("pass");t.Do("resolve");t.Do("trigger");
        Check(t.Moves.Single(m=>m.Target>=0).Target==rival.Uid,"Lucci counts remaining life after revealing damage");
        Pick(t,rival);
    }

    static void Protection(){
        var t=new Table("ST06-001");
        Trigger(t,Nami);t.Do("trigger");t.Do("unmet");
        Check(t.Us.Board.Count==0 && t.Us.Trash.Single()==Nami,"Nami requires a Luffy leader to enter");
        t=new();Trigger(t,Nami);t.Do("trigger");t.Do("playTrigger");
        var nami=t.Us.Board.Single();var egg=t.Spawn(t.Us,Kaku);var unrelated=t.Spawn(t.Us,Six);
        EnemyEffect(t,Operation.KnockOut,nami,egg,unrelated);t.Do("protect");
        Check(t.Us.FaceUp?.Single()==1 && t.Us.Board.SequenceEqual([nami,egg]) && t.Us.Trash.Single()==Six,
            "one top-life flip replaces the simultaneous Egghead KOs including Nami");
        EnemyEffect(t,Operation.KnockOut,egg);
        Check(!t.Us.Board.Contains(egg),"already face-up top life cannot pay");
        t=new();
        nami=t.Spawn(t.Us,Nami);
        EnemyEffect(t,Operation.Bounce,nami);
        Check(t.Us.Hand.Single()==Nami && t.Us.FaceUp==null,"Nami cannot replace a bounce");

        t=new();
        var oars=t.Spawn(t.Us,Oars);var six=t.Spawn(t.Us,Six);
        var smaller=t.Spawn(t.Us,Kaku);
        six.TurnPower=-1000;
        EnemyEffect(t,Operation.KnockOut,oars,six,smaller);t.Do("protect");
        Check(t.Us.Board.Single()==six && t.Us.Hand.Count==1 && t.Us.Trash.SequenceEqual([Oars,Kaku]),
            "base power, not current power; Oars is trashed only once in a board wipe");
        t=new();
        var buggy=t.Spawn(t.Us,Buggy);six=t.Spawn(t.Us,Six);
        EnemyEffect(t,Operation.SendBottom,six);t.Do("protect");
        Check(buggy.Rested && t.Us.Board.Contains(six),"rest Buggy to prevent non-KO removal");
        EnemyEffect(t,Operation.Bounce,six);
        Check(t.Us.Hand.Single()==Six,"rested Buggy cannot pay again");
    }

    static void Distribution(){
        var t=new Table();
        var first=t.Spawn(t.Us,Six);var second=t.Spawn(t.Us,Six);
        var third=t.Spawn(t.Us,Six);var wrong=t.Spawn(t.Us,Seven);
        first.TurnPower=1000;wrong.TurnPower=-1000;
        t.Play(Galdino);
        t.Us.Don!.Move(t.S,0,"active","rested",[3,4]);
        t.Do("activate",m=>m.Source==t.Us.Board.Last().Uid);t.Do("restSelf");
        Check(t.Moves.Count(m=>m.Target>=0)==6 && !t.Moves.Any(m=>m.Target==wrong.Uid),"three exact base-power targets");
        t.Do("attachRested",m=>m.Target==first.Uid && m.Amount==2,[2,4]);
        Check(!t.Moves.Any(m=>m.Target==first.Uid) && t.Moves.Any(m=>m.Target==third.Uid),"different second recipient");
        t.Do("attachRested",m=>m.Target==second.Uid && m.Amount==1,[1]);
        Check(t.S.Phase=="main" && first.Attached==2 && second.Attached==1 && third.Attached==0 &&
            t.Us.Don.Ids("rested").Single()==3,"up to two recipients, each with its own DON count");
    }
}
