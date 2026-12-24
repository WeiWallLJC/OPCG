using Table=CardLab.StarterTwentyTests.Table;
namespace CardLab;

internal static class PromoTests
{
    static void Check(bool ok,string why){
        if(!ok)throw new InvalidOperationException("宣传卡 "+why);
    }
    public static void Run(){
        var t=new Table();t.Us.Hand=["ST01-005","ST01-003"];
        t.Play("P-046");t.Do("orderHand",a=>a.Hand==1);t.Do("decline");
        Check(t.Us.Hand.SequenceEqual(["ST01-005","ST01-003"]),"取消放底不影响手牌");
        t.Play("P-046");t.Do("orderHand",a=>a.Hand==1);t.Do("orderHand");
        Check(t.Us.Hand.Count==2 && t.Us.Draw.Take(2).SequenceEqual(["ST01-005","ST01-003"]),"整手牌按序放底后抽回");
        t=new Table();var a=t.Spawn(t.Them,"ST01-003");var b=t.Spawn(t.Them,"ST01-005");
        t.Us.Hand=["ST01-006","ST01-011"];t.Play("P-055");t.Do("discardCost");t.Do("effect");
        Check(t.S.Actor==1 && t.Moves.Length==2,"交由对手选择自己的人物");
        t.Do("bottomCharacter",m=>m.Target==b.Uid);
        Check(t.Them.Draw[0]==b.Id && t.Them.Board.Contains(a) && t.Us.Trash.Count==2,"对方人物放底");
        t=new Table();a=t.Spawn(t.Us,"P-051");t.Us.Hand=["ST01-003","ST01-004"];
        t.Do("attack",m=>m.Source==a.Uid&&m.Target==2);
        t.Do("pickDiscard",m=>m.Hand==0);t.Do("pickDiscard");t.Do("commitDiscard");t.Do("select");
        Check(a.CombatPower==2000 && t.Us.Hand.Count==0,"按本次实际弃牌张数给自己加攻");
        t=new Table();t.Them.Leader=new(2,"ST11-001",0){Pool=t.Them.Don};
        t.Spawn(t.Them,"ST01-003");t.Spawn(t.Them,"ST01-005");t.Them.Hand=["P-059"];
        t.Do("attack",m=>m.Source==1&&m.Target==2);t.Do("pass");t.Do("counterEvent");
        t.Do("select",m=>m.Targets?.Length==2);t.Do("select",m=>m.Target==2);
        Check(t.Them.Hand.Count==2 && t.Them.Board.Count==0 && t.S.Fight!=null,"可同时收回两名人物并选择领袖");
        t.Do("resolve");Check(t.Them.Life.Count==2 && t.S.Phase=="main","反击有效");
        t=new Table("P-086");a=t.Spawn(t.Us,"ST01-003");t.Do("activate",m=>m.Source==1);
        t.Do("decline");Check(t.Us.Total==10 && t.Us.Board.Contains(a),"组合费用取消无损");
        t=new Table("P-086");a=t.Spawn(t.Us,"ST01-003");t.Do("activate",m=>m.Source==1);t.Do("returnDon",don:[1,4,8]);
        Check(t.Us.Total==7 && t.Us.Draw[0]==a.Id && t.Us.Board.Count==0,"咚和人物均支付完成后再处理登场");
        t=new Table();a=t.Spawn(t.Them,"P-111");b=t.Spawn(t.Them,"ST01-005");
        t.Play("EB01-059");t.Do("select",m=>m.Target==b.Uid);t.Do("saveByDon",don:[11]);t.Do("effect");
        Check(t.Them.Active==9 && a.Reacted && t.Them.Board.Contains(b),"罗宾通过横置一张咚保住同伴");
        t=new Table();t.Play("P-134");t.Do("effect");t.Do("search",m=>m.Amount==0);
        t.Do("bottom",m=>m.Amount==1);t.Do("bottom",m=>m.Amount==1);t.Do("effect");
        Check(t.Us.Hand.SequenceEqual(["ST01-004"]),"没拿牌，余牌排底后再抽一张");
        t=new Table();a=t.Spawn(t.Us,"P-136");b=t.Spawn(t.Us,"OP01-121");
        t.Us.Don!.Move(t.S,0,"active","rested",[1]);t.Do("activate",m=>m.Source==a.Uid);t.Do("restSelf");
        Check(t.Moves.All(m=>m.Target!=b.Uid) && a.Rested,"乌索普须横置，不能给非草帽人物贴咚");
        t.Do("attachRested",m=>m.Target==1);Check(t.Us.Leader.Attached==1,"草帽领袖可贴咚");
        Premium();
    }
    static void Premium(){
        var t=new Table("OP01-002");
        t.Them.Don!.Move(t.S,1,"active","deck",[11,12,13]);t.Play("PRB02-005");t.Do("effect");
        Check(t.Them.RestAtMain==1 && t.Them.Active==7,"先预约，不提前横置");
        t.Do("end");t.Do("restAtMain",don:[16]);
        Check(t.S.Actor==1 && t.Them.Rested==1 && t.Them.Active==8 && t.S.Phase=="main","补咚完毕再让对方指定横置的咚");
        t=new Table();var zor=t.Spawn(t.Them,"PRB02-006");var other=t.Spawn(t.Them,"ST01-003");
        var hody=t.Spawn(t.Us,"P-062");t.Do("activate",m=>m.Source==hody.Uid);t.Do("select",m=>m.Target==zor.Uid);
        Check(t.S.Actor==1 && !zor.Rested && !other.Rested,"对方决定替代");
        t.Do("redirectRest");Check(!zor.Rested && other.Rested && t.S.Actor==0,"替代后回到发动者继续处理原效果");
        Check(CardLibrary.Current.Value.Ready["P-162"].Named("Sanji"),"王子也视作山治");
        Check(CardLibrary.Current.Value.Ready["P-117"].DeckTrait=="EastBlue","娜美限制主牌组特征");
    }
}
