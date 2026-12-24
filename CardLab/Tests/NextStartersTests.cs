using System.Text.Json;
using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class NextStartersTests
{
    const string Tashigi="ST19-003",Hina="ST19-004",Garp="ST19-005",Cracker="ST20-002",
        Linlin="ST20-005",Whip="ST21-016";
    static void Check(bool ok,string why){
        if(!ok)throw new InvalidOperationException("ST19–21: "+why);
    }
    static void Pick(Table t,Piece u)=>t.Do("select",m=>m.Target==u.Uid);
    static bool CanActivate(Table t,Piece u)=>t.Moves.Any(m=>m.Kind=="activate" && m.Source==u.Uid);
    static void Activate(Table t,Piece u)=>t.Do("activate",m=>m.Source==u.Uid);
    static int Cost(Table t,Piece u){
        var game=new Referee(CardLibrary.Current.Value.Ready,t.S);
        var field=JsonSerializer.SerializeToElement(game.Project(0,0,false,[]),Wire.Json).GetProperty("me");
        return field.GetProperty("board").EnumerateArray().Single(x=>x.GetProperty("uid").GetInt32()==u.Uid)
            .GetProperty("cost").GetInt32();
    }
    public static void Run(){
        Check(NextStarters.Ids.All(CardLibrary.Current.Value.Ready.ContainsKey),"unregistered cards");
        EntryTurn();
        Recycle();
        SaveFromEffect();
        OpponentChoices();
        BlockWindow();
    }

    static void EntryTurn(){
        var t=new Table("OP10-001");
        var onKO=t.Spawn(t.Them,"OP01-113");
        t.Spawn(t.Them,Garp);
        t.Play(Tashigi);Pick(t,onKO);
        var unit=t.Us.Board.Single();
        Check(onKO.TurnCost==-4,"Smoker enables the on-play reduction");
        Activate(t,unit);
        Check(t.Moves.Single(m=>m.Target>=0).Target==onKO.Uid,"zero current cost only");
        Pick(t,onKO);
        Check(t.Them.Trash.Single()==onKO.Id && t.S.Phase=="main" && !CanActivate(t,unit) &&
            !t.S.Events.Any(e=>e.Type=="ko"),"trash is not KO and does not fire an on-KO ability");

        t=new();
        var immune=t.Spawn(t.Them,"ST06-004");
        immune.TurnCost=-5;
        t.Play(Tashigi);
        Check(t.S.Phase=="main","a non-Smoker leader does not reduce cost");
        Activate(t,t.Us.Board.Single());Pick(t,immune);
        Check(t.Them.Trash.Single()==immune.Id,"main does not require Smoker and bypasses KO immunity");
        t.Play(Tashigi);
        var fresh=t.Us.Board.Last();
        Check(CanActivate(t,fresh),"a second copy has its own timing window");
        t.Do("end");t.Do("end");
        Check(!CanActivate(t,fresh),"unused ability expires after the turn of entry");
    }

    static void Recycle(){
        var t=new Table();
        t.Play(Hina);t.Play(Garp);
        var hina=t.Us.Board[0];var garp=t.Us.Board[1];
        var enemy=t.Spawn(t.Them,Garp);
        Check(!CanActivate(t,hina) && !CanActivate(t,garp),"empty trash cannot fund either ability");
        t.Us.Trash=["ST01-003","ST01-004","ST01-005"];
        Activate(t,hina);t.Do("decline");
        Check(t.Us.Trash.Count==3 && CanActivate(t,hina),"declining does not consume the activation");
        Activate(t,hina);t.Do("bottomCost",m=>m.Amount==2);
        Check(t.Us.Draw[0]=="ST01-004" && t.Us.Trash.SequenceEqual(["ST01-003","ST01-005"]) &&
            t.Moves.Any(m=>m.Target==1),"pay the selected card first, leader also eligible");
        t.Do("attachRested",m=>m.Target==hina.Uid);
        Check(hina.Attached==1 && Cost(t,hina)==4 && !CanActivate(t,hina),"one rested DON, no own-turn cost bonus");
        Activate(t,garp);t.Do("bottomCost",m=>m.Amount==1);Pick(t,enemy);
        Check(t.Us.Draw.Take(2).SequenceEqual(["ST01-003","ST01-004"]) && enemy.TurnCost==-1 &&
            !CanActivate(t,garp),"each payment goes under all earlier payments");
        t.Do("end");
        Check(Cost(t,hina)==8 && enemy.TurnCost==0,"Hina gains four only in the opposing turn");
        t.Us.Don!.Move(t.S,0,"attached","rested",t.Us.Don.Ids("attached",hina.Uid),source:hina.Uid);
        Check(Cost(t,hina)==4,"losing attached DON removes the bonus immediately");
        t.Do("attack",m=>m.Source==2 && m.Target==1);
        t.Do("block",m=>m.Source==garp.Uid);
    }

    static void SaveFromEffect(){
        var t=new Table();
        t.Us.Hand=["ST01-003"];t.S.Owner=1;t.S.Phase="trigger";t.S.RevealedToOwner=Cracker;
        t.Do("trigger");t.Do("discardCost");t.Do("playTrigger");
        Check(t.Us.Board.Single().Id==Cracker && t.Us.Trash.Single()=="ST01-003","trigger discards before play");

        t=new();
        var cracker=t.Spawn(t.Them,Cracker);
        t.Spawn(t.Us,"ST14-013");
        t.Play("ST14-003");Pick(t,cracker);
        Check(t.Moves.Single(m=>m.Kind=="saveLife").Amount==1 && t.Moves.Any(m=>m.Kind=="decline"),
            "only the top life card is available and payment is optional");
        t.Do("saveLife");
        Check(t.Them.Life.Single()=="ST01-003" && t.Them.Trash.Single()=="ST01-004" &&
            t.Them.Board.Contains(cracker),"top life replaces an effect KO");
        t.Play("ST14-003");Pick(t,cracker);
        Check(t.Them.Trash.Contains(Cracker) && t.Them.Life.Count==1,"cannot pay twice in one turn");
        t=new();
        t.Them.Life.Clear();
        cracker=t.Spawn(t.Them,Cracker);
        t.Spawn(t.Us,"ST14-013");
        t.Play("ST14-003");Pick(t,cracker);
        Check(t.Them.Trash.Single()==Cracker && t.S.Phase=="main","no replacement at zero life");
        t=new();
        cracker=t.Spawn(t.Them,Cracker,true);
        t.Do("attack",m=>m.Target==cracker.Uid);t.Do("pass");t.Do("resolve");
        Check(t.Them.Trash.Single()==Cracker && t.Them.Life.Count==2,"no replacement after a battle loss");
    }

    static Table AskOpponent(int cards,int life){
        var t=new Table();
        t.Them.Hand=["ST01-003","ST01-004","ST01-005"];
        t.Them.Hand.RemoveRange(cards,3-cards);
        t.Them.Life.RemoveRange(life,2-life);
        t.Us.Hand=[Whip];
        t.Play(Linlin);t.Do("discardCost");t.Do("effect");
        Check(t.S.Actor==1 && t.Us.Trash.Single()==Whip && t.Moves.Any(m=>m.Kind=="chooseDiscard") &&
            t.Moves.Any(m=>m.Kind=="loseLife"),"opponent chooses, even with insufficient cards");
        return t;
    }
    static void OpponentChoices(){
        // ST20-005 FAQ permits choosing the life branch at zero life.
        var t=AskOpponent(3,0);t.Do("loseLife");
        Check(t.Them.Hand.Count==3 && t.Them.Trash.Count==0 && t.S.Actor==0,"no life to trash");
        t=AskOpponent(3,2);t.Do("loseLife");
        Check(t.Them.Life.Single()=="ST01-003" && t.Them.Trash.Single()=="ST01-004","trash only the top life card");
        t=AskOpponent(3,2);t.Do("chooseDiscard");t.Do("discard",m=>m.Hand==2);
        Check(t.Them.Trash.Count==0 && t.Them.Hand.Count==3 && !t.Moves.Any(m=>m.Hand==2),
            "the two discards are simultaneous, with distinct slots");
        t.Do("discard",m=>m.Hand==0);
        Check(t.Them.Hand.Single()=="ST01-004" && t.Them.Life.Count==2 && t.S.Actor==0,"opponent picked both cards");
        t=AskOpponent(1,2);t.Do("chooseDiscard");t.Do("discard");
        Check(t.Them.Hand.Count==0 && t.Them.Trash.Count==1 && t.S.Phase=="main","discard as many as possible");
        t=AskOpponent(0,2);t.Do("chooseDiscard");
        if(t.Moves.Any(m=>m.Kind=="empty"))t.Do("empty");
        Check(t.Them.Life.Count==2 && t.S.Phase=="main" && t.S.Actor==0,"empty hand is a legal choice");
        t=new();t.Us.Hand=[Whip];t.Play(Linlin);t.Do("decline");
        Check(t.Us.Hand.Single()==Whip && t.S.Phase=="main","declining the cost gives no opponent decision");
    }

    static void BlockWindow(){
        var t=new Table();
        var small=t.Spawn(t.Them,Garp);var large=t.Spawn(t.Them,Garp);large.TurnPower=1000;
        var victim=t.Spawn(t.Them,"ST01-003",true);
        t.Play(Whip);Pick(t,t.Us.Leader);
        Check(t.Us.Leader.TurnPower==1000 && t.Moves.Any(m=>m.Target==victim.Uid) &&
            !t.Moves.Any(m=>m.Target==large.Uid),"any opposing character up to 4000 current power");
        Pick(t,small);
        t.Do("attack",m=>m.Target==victim.Uid);
        Check(t.Moves.Single(m=>m.Kind=="block").Source==large.Uid,"only the chosen blocker is disabled");
        t.Do("pass");t.Do("resolve");t.Do("end");t.Do("end");
        t.Do("attack",m=>m.Source==1 && m.Target==2);
        Check(t.Moves.Count(m=>m.Kind=="block")==2,"block restriction expires");
        t=new();small=t.Spawn(t.Them,Garp);large=t.Spawn(t.Them,Garp);large.TurnPower=1000;
        t.S.Owner=1;t.S.Phase="trigger";t.S.RevealedToOwner=Whip;t.Do("trigger");
        Check(t.Moves.Single(m=>m.Target>=0).Target==small.Uid,"same power boundary on trigger");
        Pick(t,small);
        Check(t.Them.Board.Single()==large && t.Them.Trash.Single()==Garp,"trigger performs KO");
    }
}
