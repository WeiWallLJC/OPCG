using Table=CardLab.StarterTwentyTests.Table;
namespace CardLab;

internal static class SeventhBlueTests
{
    const string Duck="ST01-003",Moria="OP07-042",Doffy="OP07-048",Foxy="OP07-059",Chopper="OP07-066";
    static void Check(bool pass,string test){
        if(!pass)throw new InvalidOperationException("OP07: "+test);
    }
    static void Pick(Table t,Piece target)=>t.Do("select",a=>a.Target==target.Uid);
    static void Activate(Table t,Piece target)=>t.Do("activate",a=>a.Source==target.Uid);
    static void Counter(Table t,string card){
        t.Them.Hand.Add(card);t.Do("attack",a=>a.Source==t.Us.Leader.Uid && a.Target==t.Them.Leader.Uid);
        t.Do("pass");t.Do("counterEvent");
    }
    public static void Run(){
        Warlords();Island();Foxies();Events();
    }
    static void Warlords(){
        var t=new Table();t.Them.Leader=new(2,"OP01-060",0){Pool=t.Them.Don};
        var victim=t.Spawn(t.Them,Moria);t.Spawn(t.Them,Moria);var payer=t.Spawn(t.Them,Duck);
        t.Play("OP03-122");Pick(t,victim);t.Do("saveBottom");
        Check(victim.Reacted && t.Them.Board.Contains(victim) && !t.Them.Board.Contains(payer) &&
            t.Them.Draw[0]==Duck,"Moria excludes his own name and pays with another ally");
        t=new();t.Us.Hand=["OP07-045",Doffy,Moria,Duck];t.Play("OP07-045");
        t.Do("deploy",a=>a.Hand>=0);Check(t.Us.Board.Last().Id==Doffy,"Jinbe excludes high cost, wrong trait and own name");
        t=new();var law=t.Spawn(t.Us,"OP07-047");t.Them.Hand=[Duck,Duck,Duck,Duck,Duck,Chopper];
        Activate(t,law);t.Do("effect");t.Do("effect");t.Do("handBottom",a=>a.Hand==5);
        Check(t.Us.Hand.Single()==law.Id && t.Them.Hand.Count==5 && t.Them.Draw[0]==Chopper,"Law lets opponent select");
        foreach(bool deploy in new[]{false,true}){
            t=new();var card=t.Spawn(t.Us,Doffy);t.Us.Draw.Add(deploy?Doffy:Duck);
            Activate(t,card);t.Do("pay");t.Do("effect");
            Check(t.Moves.All(a=>a.Kind!="keepTop") && t.Us.PublicTop,"Doflamingo reveals and cannot keep");
            t.Do(deploy?"playTop":"bottomTop");
            Check(card.Used && (deploy?t.Us.Board.Last().Rested:t.Us.Draw[0]==Duck),"rested or bottom");
        }
        foreach(string end in new[]{"handTop","handBottom"}){
            t=new();t.Play("OP07-053");t.Do("effect");t.Do(end,a=>a.Hand==0);
            Check(t.Moves.All(a=>a.Kind==end),"Ace must use a single end for both cards");
            t.Do(end);
            Check(t.Us.Hand.Count==0 && t.Us.Draw[end=="handTop"?^1:0]=="ST01-011","return order on chosen end");
        }
    }
    static void Island(){
        var t=new Table();t.Spawn(t.Us,"OP07-052");var rival=t.Spawn(t.Them,Chopper);
        t.Play("OP07-050");Pick(t,rival);Check(t.Them.Hand.Single()==Chopper,"Sandersonia counts herself");
        t=new();t.Spawn(t.Us,"OP07-050");var own=t.Spawn(t.Us,Chopper);
        t.Play("OP07-052");Pick(t,own);Check(t.Us.Draw[0]==Chopper,"Marigold can bottom a friendly character");
        t=new("OP01-060");t.Spawn(t.Us,Moria);t.Play("OP07-057");Pick(t,t.Us.Leader);
        Check(t.Us.Leader.TurnPower==2000 && t.Us.Leader.Unblockable && !t.Us.Board.Single().Unblockable,"Perfume Femur single target");
        t=new();t.Play("OP07-058");t.Us.Hand=[Duck];Activate(t,t.Us.Stage!);t.Do("discardCost");
        Check(t.Us.Stage!.Rested && t.Us.Trash.Single()==Duck,"island pays both costs even before leader check");
        t=new("OP07-038");var snake=t.Spawn(t.Us,"OP07-050");t.Play("OP07-058");
        Check(!t.Moves.Any(m=>m.Kind=="activate" && m.Source==t.Us.Stage!.Uid),"no activation without a discard");
        t.Us.Hand=[Duck];Activate(t,t.Us.Stage!);t.Do("discardCost");Pick(t,snake);
        Check(!t.Us.Stage!.Used && t.Us.Stage.Rested && t.Us.Hand.Single()==snake.Id,"stage payment does not add a once-per-turn restriction");
    }
    static void Foxies(){
        var t=new Table(Foxy);var enemy=t.Spawn(t.Them,Duck,true);t.Them.Leader.Rested=true;
        for(int i=0;i<3;i++)t.Spawn(t.Us,Chopper);
        t.Do("attack",a=>a.Source==1 && a.Target==2);t.Do("returnDon");Pick(t,t.Them.Leader);Pick(t,enemy);
        Check(enemy.Frozen && t.Them.Leader.Frozen && t.Us.Total==7,"Foxy freezes one of each kind");
        t=new(Foxy);enemy=t.Spawn(t.Them,Duck);t.Play("OP07-063");t.Do("returnDon");Pick(t,enemy);
        Check(enemy.NoAttackThrough==t.S.Turn+1,"Capote after DON return");
        t.Play(Chopper);t.Do("addDon",a=>a.Amount==1);Check(t.Us.Total==10,"Chopper adds rested DON");
        t=new(Foxy);t.Us.Hand=[Chopper,Duck];t.Play("OP07-070");t.Do("deploy",a=>a.Hand>=0);
        Check(t.Us.Board.Last().Id==Chopper,"Big Bun deploys only Foxy Pirates");
        t=new(Foxy);var boss=t.Spawn(t.Us,"OP07-071");t.Us.Don!.Move(t.S,0,"active","deck",[1]);
        Activate(t,boss);t.Do("addDon",a=>a.Amount==1);Check(t.Us.Total==10 && boss.Used,"Foxy main once");
        int RivalPower(){
            var state=new Referee(CardLibrary.Current.Value.Ready,t.S).Project(0,0,false,[]);
            return System.Text.Json.JsonSerializer.SerializeToElement(state,Wire.Json)
                .GetProperty("other").GetProperty("board")[0].GetProperty("power").GetInt32();
        }
        t.Spawn(t.Them,Duck);int normal=RivalPower();t.Do("end");
        Check(RivalPower()==normal-1000,"Foxy weakens opposing characters only during their turn");
        boss.Silenced=true;Check(RivalPower()==normal,"silencing Foxy removes the debuff");
        t=new(Foxy);t.Us.Leader.Rested=true;t.Play("OP07-078");Pick(t,t.Us.Leader);
        Check(!t.Us.Leader.Rested,"Nine-Tails Rush readies Foxy leader");
        t=new();t.Play("OP07-061");t.Do("returnDon");
        Check(t.Us.Total==9 && t.Us.Hand.Count==0,"leader condition after DON cost");
        t=new("OP06-042");t.Play("OP07-061");t.Do("returnDon");t.Do("effect");
        Check(t.Us.Hand.Count==1,"Vinsmoke leader gets the draw");
        t=new();t.Us.Draw.Add(Chopper);t.Play("OP07-072");t.Do("returnDon");t.Do("effect");t.Do("search",a=>a.Amount==1);
        while(t.Moves.Any(a=>a.Kind=="bottom"))t.Do("bottom",a=>a.Amount==1);
        t.Do("deploy",a=>a.Hand==0);Check(t.Us.Board.Last().Id==Chopper,"Porche deploys the purple card just found");
    }
    static void Events(){
        var t=new Table();var ally=t.Spawn(t.Them,Chopper);Counter(t,"OP07-055");Pick(t,t.Them.Leader);Pick(t,ally);
        Check(t.Them.Hand.Single()==Chopper,"Snake Dance returns one ally after boosting");
        t=new();ally=t.Spawn(t.Them,Chopper);Counter(t,"OP07-056");t.Do("returnCost");Pick(t,t.Them.Leader);
        Check(t.Them.Hand.Single()==Chopper,"Slave Arrow requires an ally at cost two or above");
        t=new();var enemy=t.Spawn(t.Us,Duck);Counter(t,"OP07-075");t.Do("returnDon");Pick(t,t.Us.Leader);Pick(t,enemy);
        Check(t.Us.Leader.TurnPower==-2000 && enemy.TurnPower==-2000,"beam weakens one leader and one character");
        t=new();enemy=t.Spawn(t.Us,Duck);Counter(t,"OP07-076");t.Do("returnDon");Pick(t,t.Them.Leader);Pick(t,enemy);
        Check(enemy.Rested,"beam sword rests one character");
    }
}
