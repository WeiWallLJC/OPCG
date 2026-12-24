using Table=CardLab.StarterTwentyTests.Table;
using static CardLab.BlueTables;
namespace CardLab;

internal static class TenthBlueTests
{
    public static void Run(){
        const string Usopp="OP10-042",Leo="OP10-057",Mansherry="OP10-056",Sabo="OP10-049";
        var t=new Table(Usopp);var small=t.Spawn(t.Them,Duck);t.Play("OP10-044");t.Do("restCost");Pick(t,small);
        Check(t.Us.Leader.Rested && t.Them.Hand.Contains(Duck),"rest Dressrosa leader for Cub");
        t=new(Usopp);t.Play(Mansherry);Check(t.Moves.All(a=>a.Kind!="restCost"),"no partial rest for Mansherry");
        t=new(Usopp);var ally=t.Spawn(t.Us,"OP10-048");small=t.Spawn(t.Them,Duck);
        t.Play(Mansherry);t.Do("restCost");Pick(t,small);
        Check(t.Us.Leader.Rested && t.Us.Hand.Single()==ally.Id && t.Them.Hand.Contains(Duck),"aura makes Sai cost four");
        t=new(Usopp);t.Us.Draw.Add("OP10-044");t.Us.Draw.Add(Leo);t.Play(Leo);t.Do("restCost");Search(t,2);t.Do("discard");
        Check(t.Us.Trash.Single()=="OP10-044","Leo discards even when taking only one");
        t=new("OP01-091");var hero=t.Spawn(t.Them,Sabo);var saved=t.Spawn(t.Them,Duck);t.Play("OP01-094");Return(t,6);t.Do("select");t.Do("protect");
        Check(t.Them.Hand.Single()==hero.Id && t.Them.Board.Single()==saved,"Sabo returns instead of being KO'd with ally");
        t=new();Enemy(t,Usopp);saved=t.Spawn(t.Them,"OP10-048",true);KO(t,saved);t.Do("effect");
        Check(t.Them.Hand.Count==1,"battle KO triggers Usopp");
        t=new(Usopp);t.Us.Hand=["OP04-079","OP04-089",Duck];t.Play("OP10-058");t.Do("effect");
        t.Do("reveal",a=>a.Targets is [0,1]);t.Do("deploy",a=>a.Hand==0);t.Do("deploy",a=>a.Hand==0);
        Check(!t.Us.Board[1].Rested && t.Us.Board[2].Rested && t.Us.ShownHand?.Count is null or 0,"Rebecca reveals both before playing in two postures");
        t=new();var victim=t.Spawn(t.Them,Law);t.Play("OP10-041");Pick(t,victim);Pick(t,victim);
        Check(t.Them.Trash.Single()==Law,"Radio Knife resolves rest before KO");
        t=new();victim=t.Spawn(t.Them,Duck);var fish=t.Spawn(t.Us,"OP10-069");
        Attach(t,fish);Attack(t,fish);t.Do("returnDon",don:[t.Us.Don!.Ids("attached",fish.Uid).Single()]);
        Check(t.S.Phase=="block" && t.Them.Board.Contains(victim),"Fighting Fish must retain an attached DON after payment");
        t=new();t.Us.Trash=["OP10-079","OP10-060"];t.Play("OP10-067");Return(t);t.Do("recover",a=>a.Amount==1);t.Do("select",a=>a.Amount==1);
        Check(t.Us.Hand.Single()=="OP10-079","Senor Pink returns a purple event and readies DON");
        t=new();t.Us.Hand=["OP10-066"];t.Play("OP10-071");Return(t);t.Do("deploy",a=>a.Hand==0);
        Check(t.Us.Board.Last().Id=="OP10-066","Doflamingo plays a family character");
        t=new();t.Spawn(t.Them,"OP10-066");victim=t.Spawn(t.Us,Duck);Attack(t);t.Do("pay");Pick(t,victim);
        Check(victim.Rested && t.Them.Active==8,"Giolla reacts on attack");
    }
}
