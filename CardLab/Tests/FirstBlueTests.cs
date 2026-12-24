using System.Text.Json;
using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class FirstBlueTests
{
    const string Doffy="OP01-060",Kaido="OP01-061",Croc="OP01-062",Arlong="OP01-063",
        Alvida="OP01-064",Discount="OP01-067",Moria="OP01-068",Caesar="OP01-069",
        Mihawk="OP01-070",Jinbe="OP01-071",Smiley="OP01-072",Sort="OP01-073",
        Kuma="OP01-074",Pacifista="OP01-075",Perona="OP01-077",Hancock="OP01-078",
        Sunday="OP01-079",Monet="OP01-082",MrOne="OP01-083",Bon="OP01-084",
        Galdino="OP01-085",Overheat="OP01-086",Agents="OP01-087",Spada="OP01-088",
        Cutlass="OP01-089",Duck="ST01-003",Pistol="ST01-015",Disaster="ST04-014",
        Sables="ST03-015",Guard="ST01-014";

    static void Check(bool pass,string message){
        if(!pass)throw new InvalidOperationException("OP01 blue: "+message);
    }
    static JsonElement View(Table t,int seat=0)=>JsonSerializer.SerializeToElement(
        new Referee(CardLibrary.Current.Value.Ready,t.S).Project(seat,0,false,t.Moves),Wire.Json);
    static JsonElement Unit(Table t,Piece p)=>View(t).GetProperty("me").GetProperty("board")
        .EnumerateArray().Single(x=>x.GetProperty("uid").GetInt32()==p.Uid);
    static void Give(Table t,Piece p,int n=1){
        for(int i=0;i<n;i++)t.Do("attach",a=>a.Target==p.Uid);
    }
    static void Attack(Table t,Piece p,Piece? to=null)=>t.Do("attack",m=>m.Source==p.Uid &&
        m.Target==(to??t.Them.Leader).Uid);
    static void Pick(Table t,Piece? unit)=>t.Do("select",m=>m.Target==(unit?.Uid??-1));
    static void Defend(Table t,bool blockStep=false){
        t.S.Owner=t.S.Actor=1;
        Attack(t,t.Them.Leader,t.Us.Leader);
        if(!blockStep)t.Do("pass");
    }
    static void Trigger(Table t,string card){
        t.Us.Life[^1]=card;
        Defend(t);t.Do("resolve");t.Do("trigger");
    }
    static Piece KnockOut(Table t,string card){
        var u=t.Spawn(t.Us,card,true);
        t.S.Owner=t.S.Actor=1;
        Attack(t,t.Them.Leader,u);
        t.Do("pass");t.Do("resolve");
        Check(t.Us.Trash.Contains(card),"battle KO expected for "+card);
        return u;
    }
    public static void Run(){
        Leaders();EnemyHand();Powers();Discounts();OnKO();OnPlay();Attacks();Counters();Triggers();
    }
    static void Leaders(){
        var t=new Table(Doffy);
        Give(t,t.Us.Leader);Attack(t,t.Us.Leader);
        Check(t.S.Phase=="block","Doffy needs two attached DON");
        foreach(string id in new[]{Kuma,Duck,Discount,Overheat}){
            t=new(Doffy);t.Us.Draw.Add(id);Give(t,t.Us.Leader,2);Attack(t,t.Us.Leader);
            Check(t.Moves.Any(m=>m.Kind=="decline"),"can decline the extra DON");
            t.Do("pay");t.Do("effect");
            Check(t.Us.Active==7 && t.Us.PublicTop && !t.Moves.Any(m=>m.Kind=="bottomTop"),"reveal without optional bottom");
            Check(t.Moves.Any(m=>m.Kind=="playTop")== (id==Kuma),"requires a low cost Warlord character");
            if(id==Kuma){
                t.Do("playTop");Check(t.Us.Board.Single() is {Id:Kuma,Rested:true},"rested entry");
            }else{
                t.Do("keepTop");Check(t.Us.Draw.Last()==id && t.Us.PublicTop,"known card remains on top");
            }
            Check(t.S.Phase=="block","resume Doffy attack");
        }
        t=new(Kaido);var u=t.Spawn(t.Them,Duck,true);var second=t.Spawn(t.Them,Duck);
        Give(t,t.Us.Leader);t.Us.Don!.Move(t.S,0,"active","deck",[9,10]);
        Attack(t,t.Us.Leader,u);t.Do("pass");t.Do("resolve");
        t.Do("addDon",a=>a.Amount==1);
        Check(t.Us.Total==9 && t.Us.Active==8,"Kaido adds active DON on enemy KO");
        t.Play(Pistol);Pick(t,second);Check(t.S.Phase=="main" && t.Us.Total==9,"Kaido once per turn");
        t=new(Kaido);u=t.Spawn(t.Them,Duck);t.Play(Pistol);Pick(t,u);
        Check(t.S.Phase=="main","Kaido without attached DON");
        t=new(Kaido);Give(t,t.Us.Leader);u=t.Spawn(t.Them,Kuma);
        t.Play(Pistol);Pick(t,u);
        Check(t.S.Actor==0,"Kaido before opponent's KO trigger");
        t.Do("addDon");t.Do("deploy");Check(t.S.Phase=="main","both simultaneous triggers resolved");
        t=new(Croc);Give(t,t.Us.Leader);t.Us.Hand=[Duck,Duck,Duck,Duck];
        t.Play(Disaster);
        Check(t.Moves.All(m=>m.Source!=t.Us.Leader.Uid),"no leader action in the middle of the Event");
        t.Do("effect");t.Do("addDon",a=>a.Amount==0);t.Do("unmet");
        Check(!t.Us.Leader.Reacted && t.Us.Hand.Count==5,"count hand after the Event's draw");
        t=new(Croc);Give(t,t.Us.Leader);t.Us.Hand=[Duck,Pistol];
        t.Play(Pistol);Pick(t,null);t.Do("decline");
        Check(!t.Us.Leader.Reacted,"declined draw does not use the limit");
        t.Do("play",m=>m.Hand==1);Pick(t,null);t.Do("effect");
        Check(t.Us.Hand.Count==2 && t.Us.Leader.Reacted,"second Event draws");
        t=new(Croc);Give(t,t.Us.Leader);Trigger(t,Pistol);Pick(t,null);
        Check(t.Us.Hand.Count==0 && t.S.Phase=="main","trigger is not activating an Event");
        t=new(Croc);Give(t,t.Us.Leader);t.Us.Hand=["ST04-016"];Defend(t);
        t.Do("counterEvent");t.Do("returnDon",don:[1]);Pick(t,t.Us.Leader);
        Check(t.S.Phase=="counter" && !t.Us.Leader.Reacted,"leader lost its DON before Event finished");
        t=new(Croc);t.Us.Hand=[Spada];Defend(t);
        var cards=new Dictionary<string,Card>(CardLibrary.Current.Value.Ready);
        cards[Spada]=cards[Spada] with {Abilities=[new(Timing.Counter,Operation.Sequence,1,Plan:new([new(Operation.AttachRested)]))]};
        var eventGame=new Referee(cards,t.S);
        eventGame.Apply(eventGame.Legal().Single(m=>m.Kind=="counterEvent"));
        eventGame.Apply(eventGame.Legal().Single(m=>m.Kind=="attachRested" && m.Target==t.Us.Leader.Uid));
        Check(eventGame.Legal().Any(m=>m.Kind=="effect" && m.Source==t.Us.Leader.Uid),"DON attached by the Event qualifies");
    }
    static void EnemyHand(){
        foreach(string? card in new string?[]{Pistol,Duck,null}){
            var t=new Table();t.Play(Arlong);var a=t.Us.Board.Single();
            t.Them.Life=[Duck,Caesar];t.Them.Hand=card==null?[]:[card];
            Check(!t.Moves.Any(m=>m.Kind=="activate" && m.Source==a.Uid),"Arlong needs attached DON");
            Give(t,a);t.Do("activate",m=>m.Source==a.Uid);t.Do("restSelf");
            Check(t.Moves.All(x=>x.Hand<0 && !x.Label.Contains(Pistol) && !x.Label.Contains(Duck)),"anonymous hand choice");
            t.Do("revealEnemy");
            if(card==Pistol){
                Check(t.Moves.Length==2 && t.Them.ShownHand?.Single()==Pistol,"revealed Event");
                t.Do("oppLifeBottom",m=>m.Target<0);
                Check(t.Them.Life.Count==1 && t.Them.Draw[0]==Caesar && t.Them.KnownBottom==0 &&
                    new[]{0,1,-1}.All(seat=>!View(t,seat).GetRawText().Contains(Caesar)),"face-down Life never disclosed");
            }else Check(t.Them.Life.Count==2,"empty hand or character ends effect");
            Check(t.S.Phase=="main" && a.Rested,"Arlong's payment remains");
        }
    }
    static void Powers(){
        var t=new Table(Croc);
        var m=t.Spawn(t.Us,Moria);var sm=t.Spawn(t.Us,Smiley);var one=t.Spawn(t.Us,MrOne);
        t.Us.Hand=[Duck,Duck,Duck,Duck];t.Us.Trash=[Pistol,Duck,Sables,Guard,Perona];
        Give(t,sm);Give(t,one);
        Check(Unit(t,m).GetProperty("keywords").GetString()=="none" && Unit(t,sm).GetProperty("power").GetInt32()==6000
            && Unit(t,one).GetProperty("power").GetInt32()==5000,"hand size and complete pairs of Events");
        t.Us.Hand.Add(Monet);t.Us.Trash.Add(Spada);
        Check(Unit(t,m).GetProperty("keywords").GetString()=="doubleAttack" && Unit(t,sm).GetProperty("power").GetInt32()==7000
            && Unit(t,one).GetProperty("power").GetInt32()==6000,"continuous power follows current counts");
        t.Do("end");
        Check(Unit(t,m).GetProperty("keywords").GetString()=="none" && Unit(t,sm).GetProperty("power").GetInt32()==1000
            && Unit(t,one).GetProperty("power").GetInt32()==3000,"own turn only");
        t=new();one=t.Spawn(t.Us,MrOne);Give(t,one);t.Us.Trash=[Pistol,Guard];
        Check(Unit(t,one).GetProperty("power").GetInt32()==4000,"requires a Baroque Works leader");
    }
    static void Discounts(){
        var t=new Table();var first=t.Spawn(t.Us,Discount);var second=t.Spawn(t.Us,Discount);
        t.Us.Hand=[Sables,Overheat,Spada,Guard];
        int Cost()=>t.Moves.Single(a=>a.Kind=="play" && a.Hand==0).Cost;
        int printed=Cost();Give(t,first);Check(Cost()==printed-1,"blue main discount");
        Give(t,second);Check(Cost()==printed-2,"stacking");
        first.Silenced=true;Check(Cost()==printed-1,"silenced discount");
        first.Silenced=false;Defend(t);
        Check(t.Moves.Single(a=>a.Kind=="counterEvent" && a.Hand==1).Cost==0 &&
            t.Moves.Single(a=>a.Kind=="counterEvent" && a.Hand==2).Cost==0 &&
            t.Moves.Single(a=>a.Kind=="counterEvent" && a.Hand==3).Cost==1,"counter cost floor and color");
        t.Do("counterEvent",a=>a.Hand==1);
        Check(t.Us.Active==8 && t.Us.Trash.Single()==Overheat,"zero cost payment");
    }
    static void OnKO(){
        var t=new Table();t.Us.Draw=[Smiley,Duck,Smiley,Monet];t.Us.KnownTop=2;t.Us.PublicTop=true;
        KnockOut(t,Caesar);t.Do("effect");
        Check(t.Moves.Count(a=>a.Kind=="deckPlay")==2,"one Smiley option even with duplicate copies");
        t.Do("deckPlay",a=>a.Amount==1);
        Check(t.Us.Board.Single().Id==Smiley && t.Us.Draw.Count==3 && t.Us.KnownTop==0 && !t.Us.PublicTop,"deck play and shuffle");
        t=new();t.Us.Hand=[Kuma,Pacifista];KnockOut(t,Kuma);
        Check(t.Moves.Where(a=>a.Hand>=0).Single().Hand==1,"Kuma requires Pacifista");
        t.Do("deploy",a=>a.Hand==1);Check(t.Us.Board.Single().Id==Pacifista,"Pacifista from hand");
        t=new(Croc);t.Us.Trash=[Duck,Pistol];KnockOut(t,Sunday);
        t.Do("recover",a=>a.Amount==2);
        Check(t.Us.Hand.Single()==Pistol && t.Us.Trash.SequenceEqual([Duck,Sunday]),"Sunday recovers an Event");
        t=new();KnockOut(t,Sunday);
        Check(t.S.Phase=="main","wrong leader for Sunday");
    }
    static void OnPlay(){
        foreach(string id in new[]{Sort,Perona}){
            var t=new Table();t.Us.Draw=[Pistol,Guard,Mihawk,Bon,Kuma];
            t.Play(id);t.Do("effect");
            Check(t.Moves.Length==240 && t.Moves.All(m=>m.Targets!.Length==5),"whole packet of five, two destinations");
            Check(!View(t,1).GetRawText().Contains(Mihawk),"private order window");
            t.Do("orderBottom",a=>a.Targets is [1,3,4,2,5]);
            Check(t.Us.Draw.SequenceEqual([Pistol,Bon,Guard,Mihawk,Kuma]) && t.Us.KnownBottom==5 && t.S.Winner<0,"reorder without deck loss");
            t=new();t.Us.Draw=[Pistol,Duck];t.Play(id);t.Do("effect");
            Check(t.Moves.Length==4,"short deck");
            t.Do("orderTop",a=>a.Targets is [2,1]);Check(t.Us.Draw.Last()==Pistol,"top order");
        }
        foreach(string id in new[]{Mihawk,Jinbe}){
            var t=new Table();var friend=t.Spawn(t.Us,Duck);var enemy=t.Spawn(t.Them,Discount);
            t.Play(id);
            Check(t.Moves.Any(m=>m.Target==enemy.Uid)==(id==Mihawk),"cost cap");
            Pick(t,friend);Check(t.Us.Draw.First()==Duck && t.Us.Board.Single().Id==id,"may target either player");
        }
        var own=new Table(Croc);var victim=own.Spawn(own.Them,Kuma);
        own.Play(Galdino);Pick(own,victim);own.Do("end");
        Check(victim.NoAttackThrough==own.S.Turn && !own.Moves.Any(a=>a.Kind=="attack" && a.Source==victim.Uid),"restrict following opposing turn");
        own.Do("end");Check(victim.NoAttackThrough==0,"expires on opposing turn end");
    }
    static void Attacks(){
        var t=new Table();var u=t.Spawn(t.Us,Alvida);var v=t.Spawn(t.Them,Duck);t.Spawn(t.Them,Kuma);
        Give(t,u);t.Us.Hand=[Guard];Attack(t,u);t.Do("discardCost");
        Check(t.Moves.Count(m=>m.Target>=0)==1,"Alvida cost restriction");Pick(t,v);t.Do("pass");
        Check(t.Moves.Any(m=>m.Kind=="counter") && t.Us.Trash.Single()==Guard,"bounced card available in the same battle");
        t=new();u=t.Spawn(t.Us,Hancock);Give(t,u);t.Us.Hand=[Duck,Duck,Duck,Duck,Duck];Attack(t,u);t.Do("effect");
        Check(t.Us.Hand.Count==6,"Hancock attack at five");
        t=new();u=t.Spawn(t.Us,Hancock);Give(t,u);Defend(t,true);t.Do("block");t.Do("effect");
        Check(t.Us.Hand.Count==1 && t.S.Phase=="counter","Hancock block draw");
        t=new();u=t.Spawn(t.Us,Bon);Give(t,u);t.Us.Draw=[Galdino,Overheat,Duck,Spada,Agents];
        Attack(t,u);t.Do("effect");
        Check(t.Moves.Where(m=>m.Amount>0).Select(m=>m.Amount).Order().SequenceEqual([1,2]),"only Baroque Works Events");
        t.Do("search",m=>m.Amount==2);
        while(t.Moves.Any(a=>a.Kind=="bottom"))t.Do("bottom",m=>m.Amount==1);
        Check(t.Us.Hand.Single()==Spada && t.S.Phase=="block","search then order the rest");
    }
    static void Counters(){
        var t=new Table(Croc);var active=t.Spawn(t.Us,Duck);t.Spawn(t.Them,Monet,true);
        t.Us.Hand=[Overheat];Defend(t);t.Do("counterEvent");Pick(t,t.Us.Leader);
        Check(t.Moves.Single(a=>a.Target>=0).Target==active.Uid,"Overheat requires active and low cost");
        Pick(t,active);Check(t.Us.Hand.Single()==Duck && t.S.Fight?.Boost==4000,"Overheat bounces own character");
        t=new(Croc);var u=t.Spawn(t.Them,Kuma);
        t.Us.Hand=[Agents,Galdino,Kuma];Defend(t);t.Do("counterEvent");
        Check(t.Moves.Single(a=>a.Hand>=0).Hand==0,"Officer Agents filter");
        t.Do("deploy",a=>a.Hand==0);Pick(t,u);
        Check(u.NoAttackThrough==t.S.Turn && t.S.Phase=="counter","Galdino during opposing turn");
        t.Do("resolve");t.Do("take");t.Do("end");Check(u.NoAttackThrough==0,"same opposing turn expiry");
        t=new();t.Us.Hand=[Spada];Defend(t);t.Do("counterEvent");Pick(t,t.Us.Leader);t.Do("effect");
        Check(t.Moves.Length==12 && t.S.Fight?.Boost==2000,"Desert Spada sorts three");
        t.Do("orderTop",a=>a.Targets is [3,1,2]);Check(t.S.Phase=="counter","Spada resume");
        t=new();t.Us.Hand=[Cutlass];Defend(t);
        Check(!t.Moves.Any(a=>a.Kind=="counterEvent"),"Cutlass needs Warlord leader");
        t=new(Croc);u=t.Spawn(t.Them,Kuma);t.Us.Hand=[Cutlass];Defend(t);
        t.Do("counterEvent");Pick(t,u);Check(t.Them.Hand.Single()==Kuma,"Cutlass returns enemy unit");
    }
    static void Triggers(){
        var t=new Table();Trigger(t,Monet);Check(t.Us.Board.Single().Id==Monet,"Monet from Life");
        t=new();var v=t.Spawn(t.Them,Duck);Trigger(t,Jinbe);Pick(t,v);
        Check(t.Us.Board.Single().Id==Jinbe && t.Them.Draw[0]==Duck,"Jinbe from Life gets on-play");
        t=new();v=t.Spawn(t.Them,Kuma,true);Trigger(t,Overheat);Pick(t,v);
        Check(t.Them.Hand.Single()==Kuma,"Overheat trigger has neither active restriction nor cost three cap");
        t=new();t.Us.Hand=[Sunday];Trigger(t,Agents);t.Do("deploy",a=>a.Hand==0);
        Check(t.Us.Board.Single().Id==Sunday,"Officer Agents trigger");
        t=new();Trigger(t,Spada);t.Do("effect");t.Do("discard",a=>a.Hand==0);
        Check(t.Us.Hand.Count==1 && t.Us.Trash.Count==2,"Spada trigger draws two then discards");
    }
}
