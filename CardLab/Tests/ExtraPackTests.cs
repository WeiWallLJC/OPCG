using Table=CardLab.StarterTwentyTests.Table;
using System.Text.Json;
namespace CardLab;

internal static class ExtraPackTests
{
    static void Check(bool ok,string why){
        if(!ok)throw new InvalidOperationException("额外包 "+why);
    }
    static string Project(Table t,int seat){
        var game=new Referee(CardLibrary.Current.Value.Ready,t.S);
        return JsonSerializer.Serialize(game.Project(seat,0,false,[]));
    }
    public static void Run(){
        LifePrivacy();
        CounterDamage();
        StageOrder();
        ReturnActive();
        ReplacementWindows();
        PromoTests.Run();
        FiveNames();
        var t=new Table();
        var a=t.Spawn(t.Them,"ST01-004");a.TurnCost=-1;
        var b=t.Spawn(t.Them,"ST01-006");
        t.Play("EB01-046");t.Do("select",x=>x.Target==a.Uid);
        Check(t.Moves.All(x=>x.Target!=b.Uid),"先减费再判定当前零费");
        t.Do("select",x=>x.Target==a.Uid);
        Check(t.Them.Board.SequenceEqual([b]),"布鲁克仅击倒当前零费");
        t=new Table();
        a=t.Spawn(t.Us,"ST01-004");t.Play("EB02-021");t.Do("select",x=>x.Target==a.Uid);
        Check(a.Frozen && a.TurnPower==6000,"加攻与跳过刷新绑定同一人物");
        t=new Table();
        t.Us.Life.Add("ST01-006");t.Play("EB01-059");t.Do("select");t.Do("effect");
        Check(t.Us.Life.SequenceEqual(["ST01-003"]),"即使不选击倒对象也要从上到下弃到一张生命");
    }
    static void ReplacementWindows(){
        static Table Attack(int life){
            var t=new Table();t.Them.Life=t.Them.Life.Take(life).ToList();
            t.Spawn(t.Them,"EB05-052");var yamato=t.Spawn(t.Us,"OP01-121");
            t.Do("attack",a=>a.Source==yamato.Uid && a.Target==2);t.Do("pass");t.Do("resolve");return t;
        }
        var t=Attack(0);t.Do("acceptDamage");Check(t.S.Winner==0,"零血不替代时输掉对局");
        foreach(int life in new[]{0,1,2}){
            t=Attack(life);t.Do("avoidDamage");
            Check(t.S.Winner<0 && t.S.Phase=="main" && t.Them.Life.Count==life && t.Them.Trash.SequenceEqual(["EB05-052"]),
                "同一次双重攻击的两点伤害整体替代，零血也可以救");
        }
        t=new Table();
        var source=t.Spawn(t.Them,"EB04-043");var target=t.Spawn(t.Them,"ST06-008");
        t.Them.Trash=["ST01-003","ST01-004","ST01-005"];
        t.Play("EB01-059");t.Do("select",a=>a.Target==target.Uid);
        t.Do("saveTrash",a=>a.Amount==2);Check(t.Them.Trash.Count==3,"排顺序时尚未支付");
        t.Do("saveTrash",a=>a.Amount==1);t.Do("saveTrash",a=>a.Amount==3);t.Do("effect");
        Check(t.Them.Board.Contains(target)&&source.Reacted&&t.Them.Trash.Count==0&&t.Them.Draw[2]=="ST01-004","保护来源与被保护人物分开，按选择顺序回底");
        t=new Table("OP02-026");t.Us.Trash.Add("OP03-056");
        t.Play("EB03-031");t.Do("returnDon");t.Do("trashEvent",m=>m.Target==0);t.Do("effect");
        Check(t.Us.Hand.Count==2 && t.Us.Trash.Contains("OP03-056") && t.Us.Total==9,"只发动废弃区事件主要效果，未使用或移动事件");
    }
    static void FiveNames(){
        foreach(string last in new[]{"OP17-030","EB05-055","ST01-005"}){
            var t=new Table("EB06-001");t.Them.Leader.TurnPower=2000;
            foreach(string card in new[]{"EB02-017","EB02-019","EB02-022","EB02-054",last})t.Spawn(t.Us,card);
            t.Do("activate",m=>m.Source==1);t.Do("pay");t.Do("effect");
            Check(t.Us.Board.All(x=>x.TurnBase==(last=="OP17-030"?7000:(int?)null)),"五个不同卡名同时满足两种特征，按对方领袖当前力量设定基础力量");
        }
    }
    static void CounterDamage(){
        var t=new Table();
        var victim=t.Spawn(t.Them,"EB03-055");victim.TurnBase=0;
        t.Us.Life[0]="EB01-051";
        t.Play("EB01-059");t.Do("select",m=>m.Target==victim.Uid);t.Do("effect");
        string id=t.Us.Life[^1];
        Check(t.S.Actor==1 && t.Us.Life.Count==1,"优先完成当前事件余下的弃生命");
        t.Do("effect");
        Check(t.S.Actor==0 && t.S.RevealedToOwner==id && t.S.DamagedSeat==0 && t.S.Phase=="trigger",
            "对方回合的击倒效果由当前回合玩家承受伤害");
        Check(t.Them.Life.Count==2 && !Project(t,1).Contains(id) && !Project(t,-1).Contains(id),"未公开的生命身份不会出现在攻击方视角");
        t.Do("take");Check(t.S.Phase=="main" && t.S.Actor==0 && t.Us.Hand.Contains(id) && t.S.Direct==null,"取生命后恢复原行动者");
    }

    static void LifePrivacy(){
        static Table Arrange(int slot){
            var t=new Table();
            t.Them.Life=["ST01-005","ST01-006","ST01-008"];
            t.Them.KnownToSelf=[0,1,2];
            t.Play("EB01-052");t.Do("mode",x=>x.Amount==1);t.Do("effect");
            Check(t.S.Actor==0 && t.Them.KnownToRival?.Length==3,"发动方确认对手生命");
            t.Do("orderLife",x=>x.Amount==slot);t.Do("orderLife",x=>x.Amount==3);
            Check(t.Them.KnownToSelf==null && t.Them.KnownToRival?.Length==3,"只有操作者获知排序");
            return t;
        }
        var x=Arrange(1);var y=Arrange(2);
        Check(!x.Them.Life.SequenceEqual(y.Them.Life) && Project(x,0)!=Project(y,0),"操作者知道新顺序");
        Check(Project(x,1)==Project(y,1) && Project(x,-1)==Project(y,-1),"对手和观战不能还原顺序");
        var t=new Table();t.Us.FaceUp=[0,1];t.Play("EB01-052");t.Do("mode",a=>a.Amount==2);t.Do("effect");
        Check(t.Us.FaceUp==null && t.Us.KnownLife?.Length==2,"翻回背面仍保留先前公开信息");
    }
    static void StageOrder(){
        static Table Arrange(int slot){
            var t=new Table();
            t.Play("EB01-030");t.Us.Hand.Add("ST01-003");
            t.Do("activate",x=>x.Source==t.Us.Stage!.Uid);
            t.Do("handBottom",x=>x.Target==slot);t.Do("effect");
            Check(t.Us.Hand.Count==2 && t.Us.Stage==null,"舞台与手牌回底再抽二");
            return t;
        }
        var x=Arrange(0);var y=Arrange(1);
        Check(x.Us.Draw[0]!=y.Us.Draw[0] && Project(x,1)==Project(y,1) && Project(x,-1)==Project(y,-1),"舞台与手牌的先后顺序不公开");
    }
    static void ReturnActive(){
        var t=new Table();var luffy=t.Spawn(t.Us,"EB02-061");
        t.Us.Don!.Move(t.S,0,"active","rested",[2,3]);
        t.Do("attack",m=>m.Source==luffy.Uid && m.Target==2);
        t.Do("returnActive",don:[5,6]);t.Do("readySelf");t.Do("takeLife");
        Check(t.Us.Total==8 && t.Us.Rested==2 && !luffy.Rested && t.Us.Hand.Count==1,"仅归还活动咚后重置并取顶生命");
    }
}
