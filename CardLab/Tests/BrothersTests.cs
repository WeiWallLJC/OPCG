using System.Text.Json;
using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class BrothersTests
{
    const string Ivankov="ST13-005",Dadan="ST13-006",Sabo="ST13-008",Shanks="ST13-009",Luffy="ST13-015",
        ChildSabo="ST13-007",ChildAce="ST13-010",ChildLuffy="ST13-014";

    static void Check(bool ok,string message)
    {
        if(!ok)throw new InvalidOperationException("ST13: "+message);
    }

    public static void Run()
    {
        var cards=CardLibrary.Current.Value.Ready;
        Check(Brothers.Ids.All(cards.ContainsKey),"missing reviewed cards");
        Check(cards[Ivankov].Keywords.HasFlag(Keyword.Blocker) && cards[Dadan].Keywords.HasFlag(Keyword.Blocker),"blockers");
        ReplaceLife();
        PlayChildren();
        KnockOut();
        FlipDown();
        MainAction();
    }

    static void ReplaceLife()
    {
        var t=new Table();
        t.Us.Life=[ChildAce,ChildSabo,ChildLuffy];
        t.Us.FaceUp=[1];
        t.Us.Hand=[Sabo,ChildSabo,Shanks,"ST07-015"];
        t.Play(Ivankov);
        t.Do("trashLifeCost",m=>m.Target==0);
        Check(t.Us.Trash.SequenceEqual([ChildAce]) && t.Us.FaceUp!.SequenceEqual([0]),"bottom life and index shift");
        Check(t.Moves.Single(m=>m.Hand>=0).Hand==0,"exactly cost five, character only");
        t.Do("handLife",m=>m.Hand==0);
        Check(t.Us.Life.SequenceEqual([ChildSabo,ChildLuffy,Sabo]) && t.Us.FaceUp!.SequenceEqual([0]),
            "revealed five-cost character is placed face down on top");
        var game=new Referee(CardLibrary.Current.Value.Ready,t.S);
        var view=JsonSerializer.SerializeToElement(game.Project(-1,0,false,t.Moves),Wire.Json);
        var known=view.GetProperty("me").GetProperty("knownLife").EnumerateArray().ToArray();
        Check(known.Length==2 && known[0].GetProperty("id").GetString()==Sabo &&
            !known[0].GetProperty("faceUp").GetBoolean(),"revealed card is public, middle life stays private");
        t.Do("end");t.Do("attack",a=>a.Target==t.Us.Leader.Uid);t.Do("pass");t.Do("resolve");t.Do("take");
        Check(t.Us.ShownHand?.Contains(Sabo)==true && t.Us.Life.Count==2,
            "revealed life stays known when received after damage");

        t=new();
        t.Us.Life=[ChildAce,ChildSabo];t.Us.Hand=[Luffy];t.Play(Ivankov);
        t.Do("trashLifeCost",m=>m.Target==1);t.Do("handLife",m=>m.Hand<0);
        Check(t.Us.Life.SequenceEqual([ChildAce]) && t.Us.Hand.Single()==Luffy,"may decline after paying");
    }

    static void PlayChildren()
    {
        var t=new Table();
        t.Us.Hand=[ChildSabo,ChildLuffy,ChildAce,ChildAce,Sabo,"ST13-013"];
        t.Play(Dadan);
        Check(t.Moves.Count(m=>m.Hand>=0)==4,"two-cost named children only");
        t.Do("deploy",m=>m.Hand==2);
        Check(!t.Moves.Any(m=>m.Hand>=0 && t.Us.Hand[m.Hand]==ChildAce),"duplicate Ace excluded");
        var branch=new Referee(CardLibrary.Current.Value.Ready,t.S.Copy());
        Check(branch.Legal().Select(m=>m.Key).SequenceEqual(t.Moves.Select(m=>m.Key)),
            "simulation branches preserve previously chosen names");
        t.Do("deploy",m=>m.Hand==1);t.Do("deploy",m=>m.Hand==0);
        Check(t.Us.Board.Select(u=>u.Id).SequenceEqual([Dadan,ChildAce,ChildLuffy,ChildSabo]) && t.S.Phase=="main",
            "choose all three in any order");

        t=new();
        for(int i=0;i<3;i++)t.Spawn(t.Us,"ST01-003");
        t.Us.Hand=[ChildSabo,ChildAce,ChildSabo,ChildLuffy];t.Play(Dadan);
        t.Do("deploy",m=>m.Hand==0);
        var first=t.Us.Board.Single(u=>u.Id==ChildSabo);
        t.Do("deploy",m=>m.Hand==0 && m.Target==first.Uid);
        Check(!t.Moves.Any(m=>m.Hand==0) && t.Moves.Any(m=>m.Hand==1),
            "replacing a child does not free its name for a second play");
        t.Do("deploy",m=>m.Hand<0);
        Check(t.S.Phase=="main" && t.Us.Hand.SequenceEqual([ChildSabo,ChildLuffy]),"may stop early");

        t=new();t.Spawn(t.Us,ChildSabo);t.Us.Hand=[ChildSabo,ChildLuffy];t.Play(Dadan);
        t.Do("deploy",m=>m.Hand==0);t.Do("deploy",m=>m.Hand<0);
        Check(t.Us.Board.Count(u=>u.Id==ChildSabo)==2 && t.S.Phase=="main","distinctness is local to this effect");
    }

    static void KnockOut()
    {
        var t=new Table();
        t.Us.Life=[ChildAce,ChildLuffy];
        var reduced=t.Spawn(t.Them,Shanks);reduced.TurnCost=-2;
        var increased=t.Spawn(t.Them,Luffy);increased.TurnCost=1;
        t.Play(Sabo);t.Do("trashLifeCost",m=>m.Target==1);
        Check(t.Us.Trash.Single()==ChildLuffy && t.Moves.Single(m=>m.Target>=0).Target==reduced.Uid,
            "top life paid before checking current field cost");
        t.Do("select",m=>m.Target==reduced.Uid);
        Check(t.Them.Board.Single()==increased && t.Them.Trash.Single()==Shanks,"KO only the chosen character");
        t=new();t.Us.Life.Clear();t.Spawn(t.Them,Luffy);t.Play(Sabo);
        Check(!t.Moves.Any(m=>m.Kind=="trashLifeCost"),"cannot pay at zero life");
        t.Do("decline");
        Check(t.S.Phase=="main" && t.Them.Board.Count==1,"no free KO");
    }

    static void FlipDown()
    {
        foreach(int hand in new[]{6,7,8}){
            var t=new Table();
            t.Us.Life=[ChildAce,ChildSabo,ChildLuffy];t.Us.FaceUp=[0,1];
            t.Them.Hand=Enumerable.Repeat("ST01-003",hand).ToList();
            t.Them.Life=[Luffy,Sabo];t.Play(Shanks);
            Check(t.Moves.Count(m=>m.Kind=="flipDown")==2 && !t.Moves.Any(m=>m.Target==2),"only face-up life");
            t.Do("flipDown",m=>m.Target==1);
            Check(t.Us.FaceUp!.SequenceEqual([0]) && Referee.PublicLife(t.Us,1),"turn down a known interior card");
            if(hand<7)t.Do("unmet");
            else t.Do("trashLife",m=>m.Target==(hand==7?-1:0));
            Check(t.Them.Life.Count==(hand==7?1:2) && (hand!=7 || t.Them.Trash.Single()==Sabo),
                "check seven cards after payment and optionally trash only the top life");
        }
    }

    static void MainAction()
    {
        foreach(bool hasLife in new[]{false,true}){
            var t=new Table();var source=t.Spawn(t.Us,Luffy);
            t.Us.Life=hasLife?[ChildAce,ChildSabo]:[];
            t.Do("activate",m=>m.Source==source.Uid);t.Do("effect");
            Check(source.ThroughPower==2000,"power gain precedes life check");
            if(hasLife){t.Do("effect");t.Do("effect");}else t.Do("unmet");
            Check(t.Us.Hand.Count==(hasLife?1:0) && t.Us.Trash.Count==(hasLife?1:0) &&
                (!hasLife || t.Us.Life.Single()==ChildAce && t.Us.Trash.Single()==ChildSabo),"conditional draw and top life trash");
            Check(!t.Moves.Any(m=>m.Kind=="activate" && m.Source==source.Uid),"only once per turn");
            t.Do("end");Check(source.ThroughPower==2000,"expires after the opponent's turn");
            t.Do("end");Check(source.ThroughPower==0 && t.Moves.Any(m=>m.Kind=="activate" && m.Source==source.Uid),
                "power and activation reset on next turn");
        }
    }
}
