using System.Text.Json;
using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

// ST13-002 and ST13-003 rulings, including Makino's unpaid cost:
// https://en.onepiece-cardgame.com/pdf/qa_st-13.pdf
internal static class FaceLifeTests
{
    const string Ace="ST13-002",Luffy="ST13-003",Sabo5="ST13-008",Ace5="ST13-011",Luffy5="ST13-015",
        Event5="ST07-015",Shanks="ST13-009",Makino="ST13-012",Child="ST13-007",Trigger="ST29-012";

    static void Check(bool ok,string message)
    {
        if(!ok)throw new InvalidOperationException("ST13 face-up life: "+message);
    }
    static JsonElement View(Table t,int seat)
    {
        var game=new Referee(CardLibrary.Current.Value.Ready,t.S);
        return JsonSerializer.SerializeToElement(game.Project(seat,0,false,t.Moves),Wire.Json);
    }
    static bool CanActivate(Table t)=>t.Moves.Any(m=>m.Kind=="activate" && m.Source==t.Us.Leader.Uid);
    static void Activate(Table t)
    {
        for(int i=0;i<2;i++){
            Check(!CanActivate(t),"two attached DON required");
            t.Do("attach",m=>m.Target==t.Us.Leader.Uid);
        }
        t.Do("activate",m=>m.Source==t.Us.Leader.Uid);
        Check(t.Us.Leader.Attached==2 && t.Us.Active==8,"attached DON are not an additional payment");
    }

    public static void Run()
    {
        AceSearch();
        LuffyLife();
        Damage();
        MakinoCost();
    }

    static void AceSearch()
    {
        var t=new Table(Ace);
        t.Us.Life=[Child,Luffy5,Shanks];t.Us.FaceUp=[0,2];t.Us.KnownLife=[1];
        t.Us.Draw=[Luffy5,Shanks,Child,Trigger,Event5,Sabo5,Ace5];
        Activate(t);t.Do("effect");
        Check(t.Moves.Select(m=>m.Amount).Order().SequenceEqual([0,1,2]),"only five-cost characters can be added");
        Check(View(t,0).GetProperty("me").GetProperty("search").GetArrayLength()==5 &&
            !View(t,-1).GetProperty("me").TryGetProperty("search",out _) &&
            !View(t,1).GetProperty("cards").TryGetProperty(Sabo5,out _),"top five are private");
        t.Do("search",m=>m.Amount==2);
        foreach(int n in new[]{3,1,2})t.Do("bottom",m=>m.Amount==n);
        Check(t.Us.Draw.SequenceEqual([Event5,Child,Ace5,Trigger,Luffy5,Shanks]) && t.Us.KnownBottom==4,
            "the chosen bottom order is the future draw order");
        Check(t.Us.Hand.Count==0 && t.Us.Life[^1]==Sabo5 && t.Us.FaceUp!.Contains(3) && !CanActivate(t),
            "selected card goes face up to life, only once per turn");
        var other=View(t,1).GetProperty("other");
        Check(other.GetProperty("knownLife")[0].GetProperty("id").GetString()==Sabo5 &&
            !other.TryGetProperty("knownBottom",out _),"only selected card is revealed");
        t.Do("end");t.Do("effect");
        Check(t.S.Owner==1 && t.Us.Life.SequenceEqual([Luffy5]) && t.Us.FaceUp is not {Length:>0} &&
            Referee.PublicLife(t.Us,0) && t.Us.Trash.Order().SequenceEqual(new[]{Child,Shanks,Sabo5}.Order()),
            "all face-up life is trashed, even from other effects, but known face-down life remains");

        t=new(Ace);t.Us.Draw=[Child,Ace5];Activate(t);t.Do("effect");
        t.Do("search",m=>m.Amount==0);t.Do("bottom",m=>m.Amount==1);
        Check(t.Us.Life.Count==2 && t.Us.Draw.SequenceEqual([Child,Ace5]) && !CanActivate(t),"may add nothing");
    }

    static void LuffyLife()
    {
        var t=new Table(Luffy);
        t.Us.Life.Clear();t.Us.Hand=[Ace5,Sabo5,Child,Event5];t.Us.Trash=[Event5,Luffy5,Shanks];
        Activate(t);t.Do("discardCost",m=>m.Hand==0);
        Check(t.Moves.Where(m=>m.Hand>=0).Select(m=>m.Hand).SequenceEqual([0]) &&
            t.Moves.Where(m=>m.Hand<0).Select(m=>m.Amount).Order().SequenceEqual([0,2,4]),
            "both zones allow only five-cost characters, including the card just discarded");
        t.Do("addFaceLife",m=>m.Hand==0);
        t.Do("addFaceLife",m=>m.Hand<0 && m.Amount==4);
        Check(t.Us.Life.SequenceEqual([Sabo5,Ace5]) && t.Us.FaceUp!.Order().SequenceEqual([0,1]) &&
            t.Us.Hand.SequenceEqual([Child,Event5]) && t.Us.Trash.SequenceEqual([Event5,Luffy5,Shanks]) &&
            !CanActivate(t),"one card from each zone, life checked only before the first choice");

        foreach(int count in new[]{0,1}){
            t=new(Luffy);t.Us.Life.Clear();t.Us.Hand=[Child,Ace5,Luffy5];Activate(t);
            t.Do("discardCost",m=>m.Hand==0);
            if(count==1)t.Do("addFaceLife",m=>m.Hand==1);
            t.Do("addFaceLife",m=>m.Hand<0 && m.Amount==0);
            Check(t.S.Phase=="main" && t.Us.Life.Count==count && !CanActivate(t),"stop after zero or one card");
        }
        t=new(Luffy);t.Us.Hand=[Sabo5];Activate(t);t.Do("discardCost");t.Do("unmet");
        Check(t.Us.Trash.Single()==Sabo5 && t.Us.Life.Count==2,"life condition checked after paying");
    }

    static void CheckBottom(Table t)
    {
        Check(t.Us.Draw[0]==Trigger && t.Us.KnownBottom==1 && t.Us.Hand.Count==0 && t.Us.Trash.Count==0,
            "face-up life goes to the deck bottom instead of the hand");
        Check(View(t,0).GetProperty("me").GetProperty("knownBottom")[0].GetString()==Trigger &&
            !View(t,1).GetProperty("other").TryGetProperty("knownBottom",out _) &&
            t.S.Events.Any(e=>e.Audience<0 && e.Type=="lifeToBottom" && e.Card==Trigger),"public movement, private deck order");
    }
    static void Hit(Table t,bool twice=false,bool banish=false)
    {
        t.Do("end");t.Them.Leader.DoubleAttack=twice;t.Them.Leader.Banish=banish;
        t.Do("attack",m=>m.Target==t.Us.Leader.Uid);t.Do("pass");t.Do("resolve");
    }
    static void Damage()
    {
        foreach(bool faceUp in new[]{true,false}){
            var t=new Table(Luffy);
            t.Us.Life=[Child,Trigger];t.Us.KnownLife=[1];
            if(faceUp)t.Us.FaceUp=[1];
            Hit(t);
            if(faceUp){
                Check(t.S.Phase=="main" && t.S.Actor==1 && t.S.RevealedToOwner==null,"no trigger window for face-up life");
                CheckBottom(t);
            }else{
                Check(t.Moves.Any(m=>m.Kind=="trigger"),"known face-down life can still trigger");
                t.Do("take");
                Check(t.Us.Hand.Single()==Trigger && t.Us.ShownHand!.Single()==Trigger,"known face-down life enters hand");
            }
        }
        var twice=new Table(Luffy);
        twice.Us.Life=[Child,Trigger];twice.Us.FaceUp=[1];
        Hit(twice,twice:true);
        CheckBottom(twice);
        Check(twice.S.RevealedToOwner==Child && twice.Us.Life.Count==0,"continue double attack past a redirected life");
        twice.Do("take");Check(twice.Us.Hand.Single()==Child,"second life enters hand normally");

        var banish=new Table(Luffy);
        banish.Us.Life=[Child,Trigger];banish.Us.FaceUp=[1];
        Hit(banish,banish:true);
        Check(banish.Us.Trash.Single()==Trigger && banish.Us.KnownBottom==0 && banish.S.Phase=="main",
            "banished life is not being added to the hand and is not redirected");
    }
    static void MakinoCost()
    {
        foreach(int target in new[]{0,1}){
            var t=new Table(Luffy);
            t.Us.Life=target==1?[Child,Sabo5,Trigger]:[Trigger,Child,Sabo5];
            t.Us.FaceUp=[target==1?2:0];
            t.Play(Makino);t.Do("takeLife",m=>m.Target==target);
            CheckBottom(t);
            Check(t.S.Phase=="main" && t.S.Flow==null && t.Us.Life.SequenceEqual([Child,Sabo5]) &&
                t.Us.KnownToSelf is not {Length:>0},"replacement does not pay Makino's cost or permit reordering");
        }
    }
}
