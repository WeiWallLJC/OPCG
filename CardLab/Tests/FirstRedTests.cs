using System.Text.Json;
using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class FirstRedTests
{
    const string Zoro="OP01-001",Law="OP01-002",Luffy="OP01-003",Uta="OP01-005",
        Caribou="OP01-007",Carrot="OP01-009",Gordon="OP01-011",Jinbe="OP01-014",
        Chopper="OP01-015",Robin="OP01-017",Hyogoro="OP01-020",Franky="OP01-021",
        Rubber="OP01-024",Hawk="OP01-026",Star="OP01-028",Beam="OP01-029",Shanks="OP01-120";
    const string Duck="ST01-003",Sanji="ST01-004",Big="ST01-012",Guard="ST01-006",
        Green="ST12-005",Costly="ST02-013",Strike="ST01-005",Slash="ST01-013";

    static void Check(bool ok,string detail){
        if(!ok)throw new InvalidOperationException("OP01 Red: "+detail);
    }
    static void Select(Table t,Piece target)=>t.Do("select",m=>m.Target==target.Uid);
    static void Attack(Table t,Piece source,Piece target)=>t.Do("attack",m=>m.Source==source.Uid && m.Target==target.Uid);
    static bool CanAttack(Table t,Piece source,Piece target)=>t.Moves.Any(m=>m.Kind=="attack" &&
        m.Source==source.Uid && m.Target==target.Uid);
    static bool CanUse(Table t,Piece source)=>t.Moves.Any(m=>m.Kind=="activate" && m.Source==source.Uid);
    static void Use(Table t,Piece source)=>t.Do("activate",m=>m.Source==source.Uid);
    static void Attach(Table t,Piece target)=>t.Do("attach",m=>m.Target==target.Uid);
    static int Power(Table t,int seat,Piece unit){
        var view=JsonSerializer.SerializeToElement(new Referee(CardLibrary.Current.Value.Ready,t.S)
            .Project(seat,0,false,t.Moves),Wire.Json).GetProperty("me");
        var item=unit==t.S.Sides[seat].Leader?view.GetProperty("leader"):
            view.GetProperty("board").EnumerateArray().Single(v=>v.GetProperty("uid").GetInt32()==unit.Uid);
        return item.GetProperty("power").GetInt32();
    }
    static void Trigger(Table t,string card){
        t.Them.Life=[Duck,card];
        Attack(t,t.Us.Leader,t.Them.Leader);
        t.Do("pass");t.Do("resolve");t.Do("trigger");
    }

    public static void Run(){
        Leaders();Recovery();HandAndLife();KOAndBlock();MainAndBattle();Events();BlockLimits();
    }

    static void Leaders(){
        var t=new Table(Zoro);
        var duck=t.Spawn(t.Us,Duck);
        Check(Power(t,0,duck)==3000,"Zoro inactive");
        Attach(t,t.Us.Leader);Attach(t,t.Us.Leader);
        Check(Power(t,0,duck)==4000 && Power(t,0,t.Us.Leader)==7000,"Zoro one bonus only");
        t.Do("end");
        Check(Power(t,0,duck)==3000,"Zoro own turn only");

        t=new(Law);var returned=t.Spawn(t.Us,Sanji);
        for(int i=0;i<3;i++)t.Spawn(t.Us,Duck);
        Check(!CanUse(t,t.Us.Leader),"Law needs a full board");
        t.Spawn(t.Us,Duck);t.Us.Hand=[Green,Big,Costly,Star];
        Use(t,t.Us.Leader);
        Check(t.Us.Active==8 && t.Moves.Length==5 && t.Moves.All(m=>m.Kind=="returnCost"),"Law mandatory return after payment");
        t.Do("returnCost",m=>m.Target==returned.Uid);
        Check(t.Us.ShownHand!.Contains(Sanji) && t.Moves.Length==2 &&
            t.Moves.Single(m=>m.Hand>=0).Hand==0,"Law different color, character and cost");
        t.Do("deploy",m=>m.Hand==0);
        Check(t.Us.Active==8 && t.Us.Board.Last().Id==Green && !CanUse(t,t.Us.Leader),"Law swap once");
        t=new(Law);for(int i=0;i<5;i++)t.Spawn(t.Us,Green);
        Use(t,t.Us.Leader);t.Do("returnCost",m=>m.Target==t.Us.Board[0].Uid);
        t.Do("deploy");Check(t.Us.Board.Count==4 && t.Us.Hand.Single()==Green,"Law may play none");

        t=new(Luffy);var ally=t.Spawn(t.Us,Big,true);var active=t.Spawn(t.Us,"ST02-003");
        t.Spawn(t.Us,Costly,true);t.Spawn(t.Us,Green,true);
        Use(t,t.Us.Leader);
        Check(t.Moves.Length==3 && t.Us.Active==6 && t.Moves.Any(m=>m.Target==active.Uid),"Luffy union of traits and cost");
        Select(t,ally);
        Check(ally.TurnPower==1000 && !ally.Rested && active.TurnPower==0 && CanAttack(t,ally,t.Them.Leader)
            && !CanUse(t,t.Us.Leader),"Luffy readies and boosts same target");
    }

    static void Recovery(){
        var t=new Table();
        t.Us.Trash=["OP09-002",Green,Big,Star,Sanji];
        t.Play(Uta);
        Check(t.Moves.Length==2,"Uta excludes other Uta names, wrong type and high cost");
        t.Do("recover",m=>m.Amount==5);
        Check(t.Us.Hand.Single()==Sanji,"Uta recovers red character");
        t=new();var chopper=t.Spawn(t.Us,Chopper);
        t.Us.Trash=[Guard,Big,Gordon,Star,"ST01-010"];
        t.Us.Hand=[Sanji];Attach(t,chopper);Attack(t,chopper,t.Them.Leader);
        t.Do("discardCost");
        Check(t.Moves.Select(m=>m.Amount).Order().SequenceEqual([0,5,6]),"Chopper uses name and current trash after payment");
        t.Do("recover",m=>m.Amount==6);
        Check(t.Us.Hand.Single()==Sanji && t.S.Phase=="block","Chopper can recover the discarded card");
    }

    static void HandAndLife(){
        var t=new Table();
        t.Us.Hand=[Sanji];var top=t.Us.Draw[^1];
        t.Play(Gordon);t.Do("handBottom");
        Check(t.Us.Hand.Count==0 && t.Us.Draw[0]==Sanji,"Gordon pays before drawing");
        t.Do("effect");
        Check(t.Us.Hand.Single()==top && t.Us.KnownBottom==1 && !t.Us.HandTrashed,"Gordon bottom is not discard");
        t=new();t.Play(Gordon);t.Do("decline");
        Check(t.Us.Hand.Count==0 && t.S.Phase=="main","Gordon cannot draw without first paying");
        t=new();t.Us.Hand=[Sanji];t.Play(Gordon);t.Do("decline");
        Check(t.Us.Hand.Single()==Sanji && t.Us.KnownBottom==0,"Gordon optional");
        t=new();Trigger(t,Carrot);
        Check(t.Them.Board.Single().Id==Carrot && t.Them.Trash.Count==0,"Carrot from Life");
    }

    static void KOAndBlock(){
        var t=new Table();
        var caribou=t.Spawn(t.Them,Caribou,true);
        var target=t.Spawn(t.Us,Sanji);
        t.Spawn(t.Us,Strike);
        Attack(t,t.Us.Leader,caribou);t.Do("pass");t.Do("resolve");
        Check(t.S.Actor==1 && t.Moves.Length==2,"Caribou power cap");
        Select(t,target);Check(t.Us.Trash.Single()==Sanji && t.Them.Trash.Single()==Caribou,"on KO effect");

        t=new();var robin=t.Spawn(t.Us,Robin);
        var small=t.Spawn(t.Them,Sanji);small.TurnPower=-1000;
        var larger=t.Spawn(t.Them,Duck);larger.TurnPower=1000;
        Attach(t,robin);Attack(t,robin,t.Them.Leader);
        Check(t.Moves.Length==2,"Robin live power filter");
        Select(t,small);Check(t.Them.Board.Single()==larger && t.S.Phase=="block","Robin KO before block");

        t=new();var blocker=t.Spawn(t.Us,Jinbe);
        for(int i=0;i<4;i++)t.Spawn(t.Us,Duck);
        t.Us.Hand=[Sanji,"ST02-003",Strike,Star];Attach(t,blocker);t.Do("end");
        Attack(t,t.Them.Leader,t.Us.Leader);t.Do("block");
        Check(t.Moves.Count(m=>m.Hand==0)==5 && t.Moves.Length==6,"Jinbe red 2-cost deployment, replacement on full board");
        t.Do("deploy",m=>m.Target==t.Us.Board.Last().Uid);
        Check(t.Us.Board.Last().Id==Sanji && t.S.Phase=="counter" && t.S.Fight!.To==blocker.Uid,"Jinbe resumes battle");
        t=new();blocker=t.Spawn(t.Us,Jinbe);t.Do("end");
        Attack(t,t.Them.Leader,t.Us.Leader);t.Do("block");
        Check(t.S.Phase=="counter","Jinbe blocks without DON but no on-block deployment");
    }

    static void MainAndBattle(){
        var t=new Table();var old=t.Spawn(t.Us,Hyogoro);
        Use(t,old);t.Do("restSelf");Select(t,t.Us.Leader);
        Check(old.Rested && t.Us.Leader.TurnPower==2000 && !CanUse(t,old),"Hyogoro rest cost");
        old.Rested=false;Check(CanUse(t,old),"Hyogoro reuse on ready");

        t=new();var franky=t.Spawn(t.Us,Franky);var foe=t.Spawn(t.Them,Duck);
        Check(!CanAttack(t,franky,foe),"Franky before attaching");
        Attach(t,franky);Check(CanAttack(t,franky,foe),"Franky can attack active character");
        franky.Silenced=true;Check(!CanAttack(t,franky,foe),"Franky loses permission on silence");
        t=new();t.Play(Franky);franky=t.Us.Board.Single();foe=t.Spawn(t.Them,Duck);
        Attach(t,franky);Check(!CanAttack(t,franky,foe),"Franky cannot ignore summoning turn");

        foreach(string attacker in new[]{Strike,Slash,"ST01-001"}){
            t=new();t.Play(Rubber);var rubber=t.Us.Board.Single();
            Use(t,rubber);t.Do("attachRested",m=>m.Amount==2);
            Check(rubber.Attached==2 && !CanUse(t,rubber),"Luffy attaches to himself once");
            rubber.Rested=true;t.Do("end");
            if(attacker=="ST01-001")t.Them.Leader=new(2,attacker,0){Pool=t.Them.Don};
            Piece source=attacker=="ST01-001"?t.Them.Leader:t.Spawn(t.Them,attacker);
            Attack(t,source,rubber);t.Do("pass");t.Do("resolve");
            Check(t.Us.Board.Contains(rubber)==(attacker==Strike),"only Strike characters in battle");
        }
        t=new();var weak=t.Spawn(t.Us,Rubber,true);Attach(t,weak);t.Do("end");
        Attack(t,t.Spawn(t.Them,Strike),weak);t.Do("pass");t.Do("resolve");
        Check(!t.Us.Board.Contains(weak),"one DON does not confer immunity");
    }

    static void Events(){
        foreach(int life in new[]{0,2,3}){
            var t=new Table();t.Them.Hand=[Beam];t.Them.Life=Enumerable.Repeat(Duck,life).ToList();
            Attack(t,t.Us.Leader,t.Them.Leader);t.Do("pass");t.Do("counterEvent");
            Select(t,t.Them.Leader);
            Check(t.S.Fight!.Boost==(life<=2?4000:2000),"Beam Life threshold");
        }
        var m=new Table();m.Them.Hand=[Hawk];var attacker=m.Spawn(m.Us,Sanji);
        Attack(m,attacker,m.Them.Leader);m.Do("pass");m.Do("counterEvent");
        Select(m,m.Them.Leader);Check(m.S.Fight!.Boost==4000,"Red Hawk buff");
        Select(m,attacker);Check(m.Us.Trash.Single()==Sanji && m.S.Phase=="main","Hawk KO interrupts combat");
        m=new();m.Them.Hand=[Star];
        Attack(m,m.Us.Leader,m.Them.Leader);m.Do("pass");m.Do("counterEvent");Select(m,m.Us.Leader);
        m.Do("resolve");Check(m.Us.Leader.TurnPower==-2000 && m.Them.Life.Count==2,"Rafflesia lasts beyond combat");
        foreach(var (card,amount) in new[]{(Star,-2000),(Hawk,-10000),(Beam,1000)}){
            m=new();Trigger(m,card);var target=amount<0?m.Us.Leader:m.Them.Leader;
            Select(m,target);Check(target.TurnPower==amount && m.S.Phase=="main",card+" trigger");
        }
    }

    static void BlockLimits(){
        var t=new Table();var small=t.Spawn(t.Them,Guard);small.TurnPower=1000;
        var big=t.Spawn(t.Them,Guard);big.TurnPower=2000;
        t.Play(Shanks);var shanks=t.Us.Board.Single();
        Attack(t,shanks,t.Them.Leader);t.Do("effect");
        Check(t.Moves.Single(m=>m.Kind=="block").Source==big.Uid,"Shanks forbids current power 2000 or less");
        t.Do("block");t.Do("resolve");Attack(t,t.Us.Leader,t.Them.Leader);
        Check(t.Moves.Single(m=>m.Kind=="block").Source==small.Uid,"Shanks restriction ends with battle");
    }
}
