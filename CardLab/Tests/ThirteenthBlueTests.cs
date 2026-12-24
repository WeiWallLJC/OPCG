using Table=CardLab.StarterTwentyTests.Table;
using static CardLab.BlueTables;
namespace CardLab;

internal static class ThirteenthBlueTests
{
    public static void Run(){
        const string Imu="OP13-079",Throne="OP13-099";
        var t=new Table(Imu);t.Us.Hand=[Duck];Activate(t,t.Us.Leader);t.Do("discardCost");t.Do("effect");
        Check(t.Us.Trash.Contains(Duck) && t.Us.Hand.Count==1,"Imu can pay hand even with no Celestial Dragon");
        t=new(Imu);var elder=t.Spawn(t.Us,"OP13-096");Activate(t,t.Us.Leader);t.Do("trashAlly");t.Do("effect");
        Check(t.Us.Trash.Contains(elder.Id) && t.Us.Hand.Count==1,"Imu can pay with Celestial Dragon");
        var s=new State{Phase="mulligan"};var game=new Referee(CardLibrary.Current.Value.Ready,s);
        game.Start([new(Imu,Enumerable.Repeat(Throne,50).ToArray()),new(Crew,Enumerable.Repeat(Duck,50).ToArray())],0);
        void Apply(string kind,int? amount=null)=>game.Apply(game.Legal().Single(x=>x.Kind==kind && (amount==null || x.Amount==amount)));
        Apply("keep");Apply("keep");Apply("effect");Apply("deckPlay",1);
        Check(s.Sides[0].Stage?.Id==Throne && s.Turn==1 && s.Actor==0,"Imu deploys after life setup and before first turn");
        t=new();var ally=t.Spawn(t.Us,Nami);var rival=t.Spawn(t.Them,Duck);t.Play("OP13-064");
        Check(t.Us.Leader.Silenced && ally.Silenced && !t.Us.Board.Last().Silenced,"Roger suppresses non-Roger units");
        Return(t,3);t.Do("effect");t.Do("select");
        Check(rival.UntilOwnEnd==-2000,"Roger reduces opposing board power");
        var roger=t.Us.Board.Last();for(int i=0;i<3;i++)t.Spawn(t.Us,Duck);
        t.Do("end");t.Do("end");t.Us.Hand=[Duck];t.Do("replace",a=>a.Target==roger.Uid);
        Check(!ally.Silenced && !t.Us.Leader.Silenced,"text resumes as soon as Roger leaves");
        t=new();rival=t.Spawn(t.Them,Duck);t.Play("OP13-119");t.Do("attachRested",a=>a.Amount==3);Pick(t,rival);
        Check(t.S.Actor==1 && t.Us.Leader.Attached==3 && t.Them.Hand.Contains(Duck),"Ace hands choice to opponent after successful bounce");
        t.Do("deploy",a=>a.Hand==0);Check(t.Them.Board.Single().Id==Duck && t.S.Actor==0,"rival plays returned character");
        t=new();t.Us.Life=[Duck];t.Play("OP13-057");t.Do("pay");t.Do("select");
        Check(t.Us.Leader.Unblockable,"one life makes leader unblockable");
        t=new();SetDon(t,0,9);Attach(t,t.Us.Leader);t.Play("OP13-066");Pick(t,null);t.Do("effect");t.Do("end");Add(t);
        Check(t.Us.Total==10,"Rayleigh deferred DON enters at turn end");
        t=new();var first=t.Spawn(t.Them,Duck);var second=t.Spawn(t.Them,Duck);Attach(t,t.Us.Leader);
        t.Play("OP13-077");t.Do("pay");t.Do("select",m=>m.Amount==2);
        Check(!t.Them.Board.Contains(first) && !t.Them.Board.Contains(second),"dual original power KO");
    }
}
