using Table=CardLab.StarterTwentyTests.Table;
namespace CardLab;

internal static class SharedSeriesTests
{
    static void Check(bool ok,string why){
        if(!ok)throw new InvalidOperationException("跨系列效果 "+why);
    }
    static bool CanAttack(Table t,Piece u)=>t.Moves.Any(a=>a.Kind=="attack" && a.Source==u.Uid);
    static void Target(Table t,Piece u)=>t.Do("select",a=>a.Target==u.Uid && a.Targets?.Length==1);
    public static void Run(){
        CombinedPower();
        Conditions();
        Restrictions();
        BottomCost();
        Protections();
        OrderingPrivacy();
        StageAndTriggers();
        DiscardResponses();
        DonIdentity();
        LateSeries();
        MultiStepTargets();
        CrossSeriesConditions();
    }

    static void CrossSeriesConditions(){
        var t=new Table();
        var a=t.Spawn(t.Them,"ST01-004");var b=t.Spawn(t.Them,"ST01-005");
        var tooLarge=t.Spawn(t.Them,"ST01-003");tooLarge.TurnBase=10000;
        a.TurnBase=6000;a.TurnPower=2000;
        t.Play("OP14-017");t.Do("select");
        Check(a.TurnBase==5000 && b.TurnBase==6000 && a.TurnPower==2000 && tooLarge.TurnBase==10000,
            "交换当前基础力量，不搬移临时加成，只能选符合条件的一对");
        t.Do("end");
        Check(a.TurnBase==null && b.TurnBase==null,"交换只在本回合有效");
        t=new Table("OP14-001");
        var own=t.Spawn(t.Us,"ST02-003");var other=t.Spawn(t.Us,"ST02-004");
        t.Spawn(t.Us,"ST01-003");
        t.Do("activate",m=>m.Source==1);t.Do("select");
        Check(own.TurnBase==1000 && other.TurnBase==3000,"交换己方特征人物的基础力量");
        t=new Table();
        t.Them.Don!.Move(t.S,1,"active","deck",[12]);
        a=t.Spawn(t.Them,"ST01-004");
        t.Play("OP12-078");t.Do("unmet");Target(t,a);
        Check(t.Us.Hand.Count==0 && a.TurnPower==-3000,"咚更多时跳过抽牌，减攻仍然结算");
        t=new Table("OP09-081");
        var augur=t.Spawn(t.Us,"OP18-080");t.Us.Hand.Add("ST01-003");
        t.Do("activate",m=>m.Source==1);t.Do("discardCost");t.Do("effect");t.Do("effect");
        Check(augur.Reacted && t.Us.Hand.Count==1,"领袖效果弃牌后抽一张");
        t=new Table();var zoro=new Piece(t.S.Next++,"OP18-092",t.S.Turn){Pool=t.Us.Don};t.Us.Board.Add(zoro);
        t.Us.Trash.AddRange(Enumerable.Repeat("ST01-003",9));
        Check(!CanAttack(t,zoro),"废弃区 9 张无速攻");
        t.Us.Trash.Add("ST01-004");
        Check(CanAttack(t,zoro),"废弃区 10 张时没有 12 费人物也获得速攻");
    }

    static void MultiStepTargets(){
        var t=new Table();
        var first=t.Spawn(t.Them,"ST01-004");var second=t.Spawn(t.Them,"ST01-005");
        t.Play("OP08-118");Target(t,first);
        Check(t.Moves.All(a=>a.Target!=first.Uid),"雷利的两次减攻不可叠给同一名人物");
        Target(t,second);
        Check(first.UntilOwnEnd==-3000 && second.UntilOwnEnd==-2000,"分别减攻");
        Target(t,first);
        Check(t.Them.Board.SequenceEqual([second]),"减攻后检查可击倒目标");
        t.Do("end");Check(second.UntilOwnEnd==-2000,"跨回合减攻");
        t.Do("end");Check(second.UntilOwnEnd==0,"对方回合结束还原");
        t=new Table();
        first=t.Spawn(t.Them,"ST01-003");
        t.Play("OP08-118");t.Do("select",m=>m.Targets?.Length==0);
        Target(t,first);Check(t.Them.Board.Count==0,"不减攻仍可击倒原本的低力量人物");
        t=new Table("ST07-001");
        var angel=t.Spawn(t.Us,"OP08-101");
        t.Do("activate",m=>m.Source==angel.Uid);t.Do("trashLifeCost");t.Do("effect");
        Check(t.Us.Life.Count==1 && t.S.AtEnd?.Count==1,"先弃生命再登记回合结束时回复");
        string top=t.Us.Draw[^1];t.Do("end");t.Do("effect");
        Check(t.Us.Life.Count==2 && t.Us.Life[^1]==top,"到回合结束时才取当时的牌顶");
        t=new Table();
        var straw=t.Spawn(t.Us,"ST01-004",true);var karoo=t.Spawn(t.Us,"ST01-003",true);var other=t.Spawn(t.Us,"ST02-003",true);
        t.Play("OP09-033");t.Do("effect");
        Check(straw.AllEffectsShieldEnd>0 && other.AllEffectsShieldEnd==0 && karoo.AllEffectsShieldEnd==0,"只保护符合特征的人物");
        t.S.ExtraTurns=1;t.Do("end");
        Check(straw.AllEffectsShieldEnd>t.S.Turn,"连续自己的回合不消耗到对手回合结束的保护");
        t.Do("end");Check(straw.AllEffectsShieldEnd==t.S.Turn,"对手回合仍有保护");
        t.Do("end");Check(straw.AllEffectsShieldEnd==0,"对方回合结束失去保护");
    }

    static void CombinedPower(){
        var t=new Table();
        var a=t.Spawn(t.Them,"ST01-003");
        var b=t.Spawn(t.Them,"ST01-006");
        var c=t.Spawn(t.Them,"ST01-004");
        t.Play("OP05-007");
        Check(t.Moves.Length==5 && t.Moves.Any(m=>m.Targets?.Length==0),"合计力量限制需允许不选、三个单选和唯一的双选");
        t.Do("select",m=>m.Targets?.Length==2);
        Check(t.Them.Board.SequenceEqual([c]) && t.Them.Trash.SequenceEqual([a.Id,b.Id]),"合计 4000 击倒两名");
    }

    static void Conditions(){
        var t=new Table();
        var two=t.Spawn(t.Them,"ST01-004");
        var three=t.Spawn(t.Them,"ST01-005");
        t.Play("OP05-103");t.Do("unmet");
        t.Spawn(t.Us,"OP05-111");
        t.Play("OP05-103");
        Check(!t.Moves.Any(m=>m.Target==three.Uid),"不能超过对手的生命数");
        Target(t,two);
        Check(t.Them.Board.SequenceEqual([three]),"指定名字存在才可按生命数击倒");

        t=new Table();
        var rival=t.Spawn(t.Them,"ST01-005");
        t.Spawn(t.Us,"OP05-092");
        t.Play("OP05-116");
        Target(t,rival);
        Check(!t.Them.Board.Contains(rival),"结算降费后读取场上费用");

        t=new Table();
        t.Spawn(t.Us,"OP05-092");
        t.Spawn(t.Them,"ST01-005");
        t.Play("OP05-102");
        Check(t.Moves.All(m=>m.Target<0),"非天龙人人物登场后光环即时消失");
    }

    static void Restrictions(){
        var t=new Table();
        var law=t.Spawn(t.Us,"EB04-005");
        var first=t.Spawn(t.Them,"ST01-005");
        Check(!CanAttack(t,law),"基础力量达标的对方人物不足");
        t.Spawn(t.Them,"ST01-008");
        Check(CanAttack(t,law),"恰好两人允许攻击");
        first.TurnBase=0;
        Check(!CanAttack(t,law),"基础力量改变后重算");

        t=new Table();
        t.Play("OP05-003");
        var inazuma=t.Us.Board.Single();
        inazuma.TurnPower+=4000;
        Check(!CanAttack(t,inazuma),"速攻条件不能由自身满足");
        var other=t.Spawn(t.Us,"ST01-005");
        other.TurnPower+=2000;
        Check(CanAttack(t,inazuma),"其他人物达到 7000 获得速攻");

        t=new Table();
        var prince=t.Spawn(t.Us,"OP18-045");
        t.Us.Trash=Enumerable.Repeat("ST01-014",10).ToList();
        Check(t.Moves.Single(m=>m.Source==prince.Uid && m.Kind=="attack").Amount==6000 &&
            CardLibrary.Current.Value.Ready[prince.Id].Named("Sanji"),"别名和废弃区事件计数");
    }

    static void BottomCost(){
        var t=new Table();
        var ally=t.Spawn(t.Us,"ST01-003");
        t.Play("OP05-056");
        Check(t.Moves.Single(m=>m.Kind=="bottomCost").Target==ally.Uid,"费用排除自身");
        t.Do("bottomCost");t.Do("effect");
        Check(t.Us.Hand.Count==1 && t.Us.Draw[0]==ally.Id && t.Us.KnownBottom==1,"付费后抽牌和已知牌底");
        var me=t.Spawn(t.Us,"OP06-016");
        var target=t.Spawn(t.Them,"ST01-005");
        t.Do("activate",m=>m.Source==me.Uid);t.Do("bottomCost");Target(t,target);
        Check(t.Us.Draw[0]==me.Id && target.TurnPower==-3000,"来源回牌底后效果继续");
    }

    static void OrderingPrivacy(){
        static Table Put(params int[] slots){
            var t=new Table();
            t.Them.Trash=["ST01-003","ST01-004","ST01-005","ST01-006"];
            t.Play("OP05-079");t.Do("effect");
            foreach(int i in slots){
                Check(t.S.Actor==1 && t.Them.Trash.Count==4,"对方选牌顺序及选取过程应保密");
                t.Do("recycle",a=>a.Target==i);
            }
            Check(t.Them.Trash.SequenceEqual(["ST01-006"]) && t.Them.KnownBottom==3,"对方自己选三张回底");
            return t;
        }
        static string View(Table t,int player){
            var r=new Referee(CardLibrary.Current.Value.Ready,t.S);
            return System.Text.Json.JsonSerializer.Serialize(r.Project(player,0,false,[]));
        }
        var x=Put(1,0,2);var y=Put(2,0,1);
        Check(x.Them.Draw.Take(3).SequenceEqual(["ST01-005","ST01-003","ST01-004"]),"选牌次序决定实际牌底");
        Check(View(x,0)==View(y,0) && View(x,1)!=View(y,1),"对手只能看出哪些牌被移出废弃区，不能推断顺序");
        var empty=new Table();empty.Play("OP05-079");empty.Do("effect");empty.Do("empty");
        Check(empty.S.Phase=="main","空废弃区不能卡住结算");
    }

    static void StageAndTriggers(){
        var t=new Table();
        for(int i=0;i<4;i++)t.Spawn(t.Us,"ST01-003");
        t.Us.Stage=new(t.S.Next++,"ST01-017",1){Pool=t.Us.Don};
        t.Us.Draw.Add("OP05-117");
        t.Play("OP08-100");t.Do("effect");
        t.Do("playSeen",a=>a.Amount==1 && a.Target<0);
        Check(t.Us.Board.Count==5 && t.Us.Stage?.Id=="OP05-117" && t.Us.Trash.Contains("ST01-017"),
            "满场登场舞台，只替换旧舞台");

        t=new Table();
        var u=t.Spawn(t.Them,"ST01-003",true);
        var v=t.Spawn(t.Them,"ST01-004",true);
        t.Them.Don!.Move(t.S,1,"active","attached",t.Them.Don.Ids("active").Take(1).ToArray(),target:u.Uid);
        t.Play("OP15-031");
        Check(!t.Moves.Any(a=>a.Target==v.Uid),"费用与附着咚数必须相等");
        Target(t,u);
        Check(t.Them.Rested==1 && t.Them.Board.Single()==v,"击倒后附着咚回到费用区");

        t=new Table();
        t.Spawn(t.Them,"ST01-003");
        t.Play("OP09-051");t.Do("select",a=>a.Target<0);t.Do("bottomSelf");
        Check(t.Us.Draw[0]=="OP09-051" && t.Us.Board.Count==0,"没有选对手人物也必须检查己方大人物数量");
    }

    static void DiscardResponses(){
        var t=new Table("OP12-040");
        t.Us.Hand=["ST06-008","ST19-001"];
        t.Us.Draw.Add("ST01-005");
        t.Play("ST19-002");t.Do("discardCost");t.Do("effect");
        Check(t.Us.Hand.Count==3,"先结算本身的抽牌");
        t.Do("effect");t.Do("effect");
        Check(t.Us.Hand.Count==5 && t.S.Phase=="main","海军卡弃几张补几张");
        t=new Table("OP12-040");
        t.Us.Hand=["ST01-004","ST01-005"];
        t.Play("EB05-042");t.Do("effect");
        t.Do("discard",a=>a.Hand==0);t.Do("discard",a=>a.Hand==0);
        Check(t.S.Phase=="main" && t.Us.Hand.Count==2,"非海军来源不能补牌");
    }

    static void DonIdentity(){
        var t=new Table("OP07-001");
        var from=t.Spawn(t.Us,"ST01-003");var to=t.Spawn(t.Us,"ST01-004");
        var don=t.Us.Don!;
        don.Move(t.S,0,"active","attached",[8,3],target:t.Us.Leader.Uid);
        don.Move(t.S,0,"active","attached",[6],target:from.Uid);
        don.Move(t.S,0,"active","attached",[2],target:to.Uid);
        t.Do("activate",m=>m.Source==t.Us.Leader.Uid);
        var move=t.Moves.Single(a=>a.Kind=="transferDon" && a.Target==to.Uid && a.Amount==2);
        Check(move.Don!.Eligible.Order().SequenceEqual([3,6,8]),"转移不列出已附着给该目标的咚");
        foreach(int[] invalid in new int[][]{[3,3],[6,2],[6,18]}){
            try{Referee.Specify(move,invalid);throw new InvalidOperationException("接受了无效咚");}
            catch(RuleException ex)when(ex.Code=="don"){}
        }
        t.Do("transferDon",m=>m.Key==move.Key,[3,6]);
        Check(don.Ids("attached",to.Uid).SequenceEqual([2,3,6]) && from.Attached==0 &&
            don.Ids("attached",t.Us.Leader.Uid).SequenceEqual([8]),"附着咚跨持有者转移，保留编号");
        Check(t.S.Events.Where(e=>e.From=="attached" && e.To=="attached" && e.Target==to.Uid)
            .SelectMany(e=>e.DonIds!).SequenceEqual([3,6]),"回放可追溯每张咚");

        t=new Table();
        var enemy=t.Spawn(t.Them,"ST01-003");
        t.Them.Don!.Move(t.S,1,"active","rested",[14,18]);
        t.Play("OP15-015");
        Check(t.Moves.Where(m=>m.Kind=="giveRivalDon").Select(m=>m.Amount).Order().SequenceEqual([14,18]),
            "限定横置咚时不得选对方的活动咚");
        t.Do("giveRivalDon",m=>m.Amount==18);Target(t,enemy);
        Check(t.Them.Don.Ids("attached",enemy.Uid).SequenceEqual([18]) && enemy.TurnPower==-1000,"新附着后重算目标");

        t=new Table("OP08-058");
        t.Do("attack",m=>m.Source==1);t.Do("showLife");
        Check(t.Us.FaceUp?.Order().SequenceEqual([0,1])==true,"最上方两张生命同时翻开");
        t.Do("addDon",m=>m.Amount==0);
        t=new Table("OP08-058");t.Us.FaceUp=[0];
        t.Do("attack",m=>m.Source==1);
        Check(t.Moves.All(m=>m.Kind!="showLife"),"第二张生命为正面时不能支付翻面费用");
    }

    static void LateSeries(){
        var t=new Table();
        t.Play("P-001");var luffy=t.Us.Board.Single();
        t.Us.Trash=Enumerable.Repeat("ST01-003",14).ToList();
        var source=t.Spawn(t.Us,"OP15-093");
        var other=t.Spawn(t.Them,"ST01-003",true);
        t.Do("activate",a=>a.Source==source.Uid);t.Do("trashSelf");Target(t,luffy);
        Check(luffy.ExtraAttribute=="Slash" && luffy.CharacterRush && t.Moves.Any(a=>a.Kind=="attack" &&
            a.Source==luffy.Uid && a.Target==other.Uid) && !t.Moves.Any(a=>a.Kind=="attack" &&
            a.Source==luffy.Uid && a.Target==t.Them.Leader.Uid),"弃置自身后满 15 张，速攻仅限人物");
        t.Do("end");
        Check(!luffy.CharacterRush && luffy.ExtraAttribute==null,"额外属性和速攻在回合结束后一起移除");

        t=new Table();
        t.Them.Stage=new(t.S.Next++,"P-142",1){Pool=t.Them.Don};
        var chopper=t.Spawn(t.Them,"ST01-006");
        t.Play("OP05-010");Target(t,chopper);t.Do("saveStage");
        Check(t.Them.Stage==null && t.Them.Trash.Contains("P-142") && t.Them.Board.Contains(chopper),"舞台替代击倒");
    }

    static void Protections(){
        var t=new Table();
        var enemy=t.Spawn(t.Them,"P-104");
        t.Play("OP10-046");
        Check(!t.Moves.Any(a=>a.Target==enemy.Uid),"费用门槛在离场免疫前判断");
        t.Do("select",m=>m.Target<0);
        t=new Table();
        enemy=t.Spawn(t.Them,"P-104");
        enemy.TurnCost=-5;
        t.Play("OP10-046");Target(t,enemy);
        Check(t.Them.Board.Contains(enemy),"任一方场上十咚时不受回手效果影响");
        t=new Table();
        var protectedUnit=t.Spawn(t.Them,"OP14-003");
        protectedUnit.TurnPower=-5000;
        t.Play("OP05-010");Target(t,protectedUnit);
        Check(t.Them.Board.Contains(protectedUnit),"低基础力量人物的击倒免疫");
        t.Play("OP05-007");Target(t,protectedUnit);
        Check(!t.Them.Board.Contains(protectedUnit),"高基础力量人物可击倒");
    }
}
