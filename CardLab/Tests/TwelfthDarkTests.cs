using Table=CardLab.StarterTwentyTests.Table;
using static CardLab.DarkTests;
namespace CardLab;

internal static class TwelfthDarkTests
{
    public static void Run(){
        Validate(TwelfthDark.Ids);
        var t=new Table("OP12-081");
        t.Spawn(t.Us,"OP12-089");t.Spawn(t.Us,"OP12-095");t.Do("attack",m=>m.Source==1);t.Do("effect");
        Check(t.Us.Hand.Count==1,"Koala checks live field costs");
        t=new Table("OP12-081");t.S.Owner=t.S.Actor=1;
        t.Them.Hand=["OP08-090"];t.Them.Trash=["OP08-083"];t.Do("play");t.Do("fromTrash",m=>m.Amount==1);
        t.Do("oppTake",m=>m.Target<0);
        Check(t.Them.Life.Count==1 && t.Us.Leader.Reacted,"Koala observes deployment by a character effect");
        t=new Table();t.Spawn(t.Us,"OP12-099");
        t.Play("OP08-117");t.Do("trashLifeCost");t.Do("select");t.Do("effect");t.Do("effect");
        Check(t.Us.Hand.Count==1 && t.Us.OwnEffectDrawLocked,"Kalgara reacts to own life loss");
        t.Play("OP07-096");t.Do("effect");t.Do("unmet");Check(t.Us.Hand.Count==1,"second draw by own effect prevented");
        t.Do("end");Check(!t.Us.OwnEffectDrawLocked,"draw lock expires");
        t=new Table("OP10-099");var foe=t.Spawn(t.Them,"OP08-099");
        t.Play("OP12-117");t.Do("pay");t.Do("addBottom",m=>m.Target==foe.Uid);
        Check(t.Them.Life[0]==foe.Id && t.Them.FaceUp?.Contains(0)!=true && t.Them.KnownLife!.Contains(0),"Slam Gibson keeps a known face-down life card");
        t=new Table();var target=t.Spawn(t.Them,"OP08-099");t.Spawn(t.Them,"OP12-102");
        t.Play("OP08-117");t.Do("trashLifeCost");Select(t,target);t.Do("protect");
        Check(t.Them.FaceUp!.Contains(1) && t.Them.Board.Contains(target),"Shirahoshi protects cost six from opponent removal");
        t=new Table();t.Spawn(t.Us,"OP12-099");t.Play("OP18-113");t.Do("trashLife",m=>m.Target!=0);
        t.Do("effect");t.Do("effect");Check(t.Us.Hand.Count==1&&t.Us.OwnEffectDrawLocked,"Kalgara also observes rival life");
        t=new Table();t.Them.Leader=new(2,"OP12-081",0){Pool=t.Them.Don};
        t.Us.Trash.Add("OP14-109");Trigger(t,"OP14-109");t.Do("fromTrash",m=>m.Amount==1);Check(t.S.Phase=="main"&&!t.Them.Leader.Reacted,"trigger does not satisfy by-character condition");
        t=new Table();t.Them.Leader=new(2,"OP12-081",0){Pool=t.Them.Don};Trigger(t,"OP13-106");
        Check(t.S.Phase=="main"&&!t.Us.Board.Single().Blocker,"Koala not triggered and Conney cannot respond to her own entry");
    }
}
