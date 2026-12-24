using System.Text.Json;
using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class SongTests
{
    const string Gordon="ST16-002",Backlight="ST11-003",Genesis="ST11-004",Invincible="ST11-005",WeAre="EB02-020";
    static void Check(bool ok,string reason)
    {
        if(!ok)throw new InvalidOperationException("ST16-002: "+reason);
    }
    static JsonElement View(Table t,int seat)
    {
        var game=new Referee(CardLibrary.Current.Value.Ready,t.S);
        return JsonSerializer.SerializeToElement(game.Project(seat,0,false,t.Moves),Wire.Json);
    }
    static int Defense(Table t)=>View(t,0).GetProperty("battle").GetProperty("defensePower").GetInt32();
    static void Attack(Table t,Piece from,Piece to)
    {
        t.Do("attack",m=>m.Source==from.Uid && m.Target==to.Uid);
        Check(t.S.Phase=="effect" && t.S.Actor==0,"response precedes blocking");
    }
    static void Pick(Table t,int hand)=>t.Do("pickDiscard",m=>m.Hand==hand);

    public static void Run()
    {
        var card=CardLibrary.Current.Value.Ready[Gordon];
        Check(card.Power==0 && card.Keywords.HasFlag(Keyword.Blocker),"printed power and blocker");
        ZeroCards();
        PrivateBatch();
        BlockAndDefendAgain();
        TwoCopies();
    }

    static void ZeroCards()
    {
        foreach(bool hasSong in new[]{false,true}){
            var t=new Table();
            var gordon=t.Spawn(t.Us,Gordon);
            t.Us.Hand=hasSong?[Genesis,Gordon]:[Gordon];
            t.Do("end");Attack(t,t.Them.Leader,t.Us.Leader);
            Check(t.Moves.Count(m=>m.Kind=="pickDiscard")==(hasSong?1:0),"only Music cards can be picked");
            t.Do("commitDiscard");
            Check(t.S.Phase=="block" && t.Us.Trash.Count==0 && t.Us.Hand.Count==(hasSong?2:1) &&
                t.Moves.Any(m=>m.Kind=="block" && m.Source==gordon.Uid),"zero skips target selection but allows blocking");
        }
    }

    static void PrivateBatch()
    {
        var t=new Table();
        var gordon=t.Spawn(t.Us,Gordon);
        var other=t.Spawn(t.Us,"ST01-003",true);
        string[] hand=[Backlight,Gordon,WeAre,Backlight,Genesis];
        t.Us.Hand=[..hand];
        t.Do("end");Attack(t,t.Them.Leader,other);
        Check(t.Moves.Where(m=>m.Kind=="pickDiscard").Select(m=>m.Hand).Order().SequenceEqual([0,2,3,4]),
            "exclude FILM without Music, include Music without FILM");
        Pick(t,3);
        Check(!t.Moves.Any(m=>m.Kind=="pickDiscard" && m.Hand==3) &&
            t.Moves.Any(m=>m.Kind=="pickDiscard" && m.Hand==0),"distinct slots even when names match");
        var branch=new Referee(CardLibrary.Current.Value.Ready,t.S.Copy());
        Check(branch.Legal().Select(m=>m.Key).SequenceEqual(t.Moves.Select(m=>m.Key)),"branch preserves pending choices");
        Pick(t,0);Pick(t,2);
        Check(t.Us.Hand.SequenceEqual(hand) && t.Us.Trash.Count==0 && t.Moves.All(m=>m.Kind!="select"),
            "no card moves or target choices before committing");
        foreach(int viewer in new[]{1,-1}){
            var view=View(t,viewer);
            Check(view.GetProperty("actions").GetArrayLength()==0 &&
                !view.GetRawText().Contains(Backlight,StringComparison.Ordinal) &&
                !view.GetRawText().Contains(WeAre,StringComparison.Ordinal),"pending picks are private");
        }
        t.Do("commitDiscard");
        Check(t.Us.Hand.SequenceEqual([Gordon,Genesis]) &&
            t.Us.Trash.Order().SequenceEqual(new[]{Backlight,Backlight,WeAre}.Order()),"commit precisely the selected slots");
        Check(t.Moves.All(m=>m.Kind=="select") && t.Moves.Select(m=>m.Target).Order().SequenceEqual(
            new[]{t.Us.Leader.Uid,gordon.Uid,other.Uid}.Order()),"choose exactly one own leader or character");
        int before=Defense(t);
        t.Do("select",m=>m.Target==other.Uid);
        Check(Defense(t)==before+3000 && gordon.CombatPower==0 && t.Us.Leader.CombatPower==0,"three cards give one target +3000");
        t.Do("pass");t.Do("resolve");
        Check(t.Us.Board.Contains(other) && other.CombatPower==0,"defended character survives and loses the battle bonus");
    }

    static void BlockAndDefendAgain()
    {
        var t=new Table();
        var gordon=t.Spawn(t.Us,Gordon);
        var attacker=t.Spawn(t.Them,"ST02-002");
        t.Us.Hand=[Backlight,Genesis,Invincible,WeAre,Backlight,Genesis,Invincible];
        t.Do("end");Attack(t,t.Them.Leader,t.Us.Leader);
        for(int h=0;h<6;h++)Pick(t,h);
        t.Do("commitDiscard");t.Do("select",m=>m.Target==gordon.Uid);
        Check(Defense(t)==5000 && gordon.CombatPower==6000,"buffing Gordon does not buff the original defender");
        t.Do("block",m=>m.Source==gordon.Uid);
        Check(t.S.Fight!.To==gordon.Uid && Defense(t)==6000,"bonus follows the blocker");
        t.Do("resolve");
        Check(t.Us.Board.Contains(gordon) && gordon.Rested && gordon.CombatPower==0,"blocker survives and resets");

        Attack(t,attacker,t.Us.Leader);
        Pick(t,0);
        Check(t.Moves.Length==1 && t.Moves[0].Kind=="commitDiscard","selecting the last card still requires confirmation");
        t.Do("commitDiscard");t.Do("select",m=>m.Target==t.Us.Leader.Uid);
        Check(Defense(t)==6000 && t.Us.Hand.Count==0 && t.Us.Trash.Count==7,"rested Gordon can respond to each attack");
        t.Do("pass");t.Do("resolve");
        Check(t.Us.Leader.CombatPower==0 && t.Us.Life.Count==2,"leader bonus ends with this battle");
    }

    static void TwoCopies()
    {
        var t=new Table();
        var left=t.Spawn(t.Us,Gordon);
        var right=t.Spawn(t.Us,Gordon);
        t.Us.Hand=[Backlight,Genesis];
        t.Do("end");Attack(t,t.Them.Leader,t.Us.Leader);
        t.Do("pickDiscard",m=>m.Source==right.Uid && m.Hand==0);
        Check(t.Moves.All(m=>m.Source==right.Uid),"finish the selected source before another one");
        t.Do("commitDiscard");t.Do("select",m=>m.Target==t.Us.Leader.Uid);
        Check(t.Moves.All(m=>m.Source==left.Uid),"second response uses a fresh set of slots");
        Pick(t,0);t.Do("commitDiscard");t.Do("select",m=>m.Target==t.Us.Leader.Uid);
        Check(t.S.Phase=="block" && Defense(t)==7000 && t.Us.Trash.Count==2,"two responses stack on the same leader");
    }
}
