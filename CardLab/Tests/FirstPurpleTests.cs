using System.Text.Json;
using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class FirstPurpleTests
{
    const string King="OP01-091",Kaido="OP01-094",King7="OP01-096",Queen="OP01-097",Orochi="OP01-098",
        Guard="OP01-099",Speed="OP01-104",Bao="OP01-105",Hawkins="OP01-106",Kamazo="OP01-108",
        Maria="OP01-111",Page="OP01-112",March="OP01-115",Smile="OP01-116",Horn="OP01-117",
        Mortar="OP01-118",Thunder="OP01-119",Small="ST01-003",Three="ST02-005";
    static void Check(bool ok,string issue){
        if(!ok)throw new InvalidOperationException("OP01 purple: "+issue);
    }
    static JsonElement View(Table t,int seat)=>JsonSerializer.SerializeToElement(
        new Referee(CardLibrary.Current.Value.Ready,t.S).Project(seat,0,false,t.Moves),Wire.Json);
    static void Attack(Table t,Piece from,Piece to)=>t.Do("attack",a=>a.Source==from.Uid && a.Target==to.Uid);
    static void Pick(Table t,Piece u)=>t.Do("select",a=>a.Target==u.Uid && a.Targets is {Length:1});
    static void Back(Table t,int n)=>t.Us.Don!.Move(t.S,0,"active","deck",t.Us.Don.Ids("active").Take(n).ToArray());
    static void Trigger(Table t,string id){
        t.S.Owner=1;t.S.Actor=0;t.S.Phase="trigger";t.S.RevealedToOwner=id;t.Do("trigger");
    }
    public static void Run(){
        BoardAndCosts();
        Protection();
        Reveal();
        SearchAndDeploy();
        CounterAndTrigger();
        SearchReplayAndEstimate();
    }

    static void SearchReplayAndEstimate(){
        // Exactly one searchable copy: mixing the inspected deck with hidden
        // Life would intermittently remove a legal move from the rollout.
        string[] ids=[Orochi,Guard,Speed,Bao,Hawkins,Kamazo,Maria,Page,March,Horn,Mortar,Thunder,Queen];
        var deck=new Deck(King,[..ids.SelectMany(id=>Enumerable.Repeat(id,4)).Take(49),Smile]);
        var setup=CardLibrary.Current.Value.Build(deck,deck);
        for(int seed=1;seed<=128;seed++){
            var game=new Game(setup,0,seed);
            void Do(Choice move)=>game=game.Step(game.Status.Actor,game.Revision,move.Key);
            Do(game.Actions.Single(a=>a.Kind=="keep"));Do(game.Actions.Single(a=>a.Kind=="keep"));
            var play=game.Actions.FirstOrDefault(a=>a.Kind=="play" && a.Label.Contains(Orochi,StringComparison.Ordinal));
            if(play==null)continue;
            Do(play);Do(game.Actions.Single(a=>a.Kind=="effect"));
            var pick=game.Actions.SingleOrDefault(a=>a.Kind=="deckTake" && a.Amount>0);
            if(pick==null)continue;
            var before=game.Export();
            var sampled=SampledForkTests.Sample(game,48);
            sampled.Step(0,game.Revision,pick.Key).Audit();
            string Probe()=>JsonSerializer.Serialize(game.Estimate(0,game.Revision,48,32,true,keys:[pick.Key]),Wire.Json);
            Check(Probe()==Probe() && Wire.Digest(before)==Wire.Digest(game.Export()),"rollout isolation in whole deck search");
            Do(pick);
            var replay=Game.Load(Wire.Copy(game.Export()));
            Check(replay.Observe(0).GetRawText()==game.Observe(0).GetRawText(),"shuffle and choice reproduce");
            Check(!replay.Observe(-1).GetProperty("me").TryGetProperty("search",out _) &&
                replay.Observe(-1).GetProperty("me").GetProperty("shownHand")[0].GetString()==Smile,"search reveals only selected event");
            return;
        }
        throw new InvalidOperationException("no OP01-098 opening");
    }

    static void BoardAndCosts(){
        var t=new Table(King);
        var ally=t.Spawn(t.Us,Small);t.Spawn(t.Them,Small);
        int Power(string side)=>View(t,0).GetProperty(side).GetProperty("board")[0].GetProperty("power").GetInt32();
        Check(Power("other")==2000 && Power("me")==3000 &&
            View(t,0).GetProperty("other").GetProperty("leader").GetProperty("power").GetInt32()==5000,"King affects rival characters only");
        t.Do("attach",m=>m.Target==ally.Uid);
        Check(Power("other")==2000,"attached DON count toward ten");
        Back(t,1);Check(Power("other")==3000,"live threshold");
        t.Us.Don!.Move(t.S,0,"deck","active",t.Us.Don.Ids("deck"));
        t.Do("end");Check(Power("other")==3000,"opposing turn");

        t=new(King);t.Spawn(t.Us,Small);t.Spawn(t.Them,Small);
        t.Spawn(t.Them,Guard);t.Spawn(t.Them,Orochi);
        t.Play(Kaido);t.Do("returnDon",don:[2,4,5,7,9,10]);
        Check(t.Moves is [{Targets.Length:4}],"Kaido must choose all except its own instance");
        t.Do("select");Check(t.Us.Board.Single().Id==Kaido && t.Them.Board.Count==0 && t.Us.Total==4,"simultaneous KO");
        t=new();t.Spawn(t.Them,Small);t.Play(Kaido);t.Do("returnDon");t.Do("unmet");
        Check(t.Them.Board.Count==1 && t.Us.Total==4,"leader checked after cost");

        t=new();var a=t.Spawn(t.Them,Three);var b=t.Spawn(t.Them,Three);
        var c=t.Spawn(t.Them,Speed);t.Spawn(t.Them,Maria);
        t.Play(King7);t.Do("returnDon");
        Check(t.Moves.Count(m=>m.Kind=="select")==6 && t.Moves.All(m=>m.Targets is not {Length:2} || m.Targets.Contains(c.Uid)),
            "one of two targets must cost two or less");
        t.Do("select",m=>m.Targets is {Length:2} && m.Targets.Contains(a.Uid));
        Check(t.Them.Board.Count==2 && t.Them.Board.Contains(b),"King targets resolve together");
        t=new();t.Spawn(t.Them,Three);t.Play(King7);t.Do("returnDon");t.Do("select",m=>m.Targets is []);
        Check(t.Them.Board.Count==1,"both targets optional");

        t=new();var victim=t.Spawn(t.Them,Queen);t.Play(Queen);t.Do("returnDon");t.Do("effect");Pick(t,victim);
        Check(t.Us.Board.Single().Rush && victim.TurnPower==-2000,"Queen");
        Attack(t,t.Us.Board.Single(),t.Them.Leader);
        t=new();var page=t.Spawn(t.Us,Page);victim=t.Spawn(t.Them,Queen);
        Check(!t.Moves.Any(m=>m.Kind=="attack" && m.Source==page.Uid && m.Target==victim.Uid),"ordinary attacks exclude active characters");
        t.Do("activate",m=>m.Source==page.Uid);t.Do("returnDon");t.Do("effect");
        Check(!t.Moves.Any(m=>m.Kind=="activate" && m.Source==page.Uid),"Page One once");
        Attack(t,page,victim);
        t=new();victim=t.Spawn(t.Them,Queen);t.Spawn(t.Them,King7);
        t.Play(Horn);t.Do("returnDon");Check(t.Moves.Count(m=>m.Target>=0)==1,"rest cost cap");
        Pick(t,victim);Check(victim.Rested,"rest creature");
    }

    static void Protection(){
        foreach(var target in new[]{Orochi,Guard,Small}){
            var t=new Table();t.Spawn(t.Them,Guard);
            var u=t.Spawn(t.Them,target,true);
            Attack(t,t.Us.Leader,u);t.Do("pass");t.Do("resolve");
            Check(t.Them.Board.Contains(u)==(target==Orochi),"battle protection excludes its own name and other traits");
        }
        var effect=new Table();effect.Spawn(effect.Them,Guard);
        var foe=effect.Spawn(effect.Them,Orochi);Back(effect,1);
        effect.Play(March);Pick(effect,foe);effect.Do("addDon",m=>m.Amount==1);
        Check(!effect.Them.Board.Contains(foe) && effect.Us.Total==10 && effect.Us.Active==6,"effect KO unaffected and active DON added");

        var k=new Table();var kamazo=k.Spawn(k.Them,Kamazo,true);var enemy=k.Spawn(k.Us,Page);
        k.Spawn(k.Us,Queen);Attack(k,k.Us.Leader,kamazo);k.Do("pass");k.Do("resolve");
        Check(k.S.Actor==1,"KO owner pays");
        k.Do("returnDon");Check(k.Moves.Count(m=>m.Target>=0)==1,"Kamazo cap");Pick(k,enemy);
        Check(k.Us.Board.Single().Id==Queen && k.Them.Total==9,"Kamazo retaliation");

        var block=new Table();var maria=block.Spawn(block.Them,Maria);
        Attack(block,block.Us.Leader,block.Them.Leader);block.Do("block");block.Do("returnDon");block.Do("effect");
        block.Do("resolve");Check(block.Them.Board.Contains(maria) && maria.TurnPower==1000,"block bonus lasts beyond combat");
        block.Do("end");Check(maria.TurnPower==0,"block bonus expires");
    }

    static void Reveal(){
        string? legal=null;
        foreach(var hand in new[]{new[]{Page,Orochi,Hawkins},new[]{Bao,Queen,Smile}}){
            var t=new Table();t.Them.Hand=[..hand];t.Play(Bao);
            var visible=View(t,0).GetRawText();
            Check(!hand.Where(id=>id!=Bao).Any(id=>visible.Contains(id,StringComparison.Ordinal)),"no card faces before selection");
            var choices=JsonSerializer.Serialize(t.Moves,Wire.Json);
            Check(t.Moves.Length==3 && (legal==null || choices==legal),"action set independent of hidden contents");
            legal=choices;
            t.Do("revealEnemy",m=>m.Targets is [1,3]);
            Check(t.Them.ShownHand?.Count==2 && t.Them.Hand.SequenceEqual(hand) && t.S.Phase=="main","joint reveal, original hand unchanged");
            var shown=View(t,-1).GetProperty("other").GetProperty("shownHand");
            Check(shown.GetArrayLength()==2 && t.S.Events.Count(e=>e.Type=="show")==2,"public pair in one step");
        }
        foreach(int n in new[]{0,1,2}){
            var t=new Table();t.Them.Hand=Enumerable.Repeat(Queen,n).ToList();
            t.Play(Bao);t.Do("revealEnemy");
            Check((t.Them.ShownHand?.Count??0)==n && t.S.Phase=="main","short hand and duplicate cards");
        }
    }

    static void SearchAndDeploy(){
        foreach(bool choose in new[]{false,true}){
            var t=new Table();t.Us.Draw=[Smile,Small,Queen,Smile,Page,Bao];
            t.Us.KnownTop=1;t.Us.PublicTop=true;t.Us.KnownBottom=1;
            t.Play(Orochi);t.Do("effect");
            var search=View(t,0).GetProperty("me").GetProperty("search").EnumerateArray().Select(x=>x.GetString()).ToArray();
            Check(search.SequenceEqual(t.Us.Draw.Order(StringComparer.Ordinal)) && t.Moves.Length==2,"whole deck shown without order or duplicate options");
            Check(!View(t,1).GetProperty("other").TryGetProperty("search",out _),"opponent cannot see search");
            t.Do("deckTake",m=>m.Amount==(choose?1:0));
            Check(!t.Us.PublicTop && t.Us.KnownBottom==0 && t.Us.KnownTop==0 && t.S.Events.Any(e=>e.Type=="shuffle"),"shuffle including skip");
            Check(t.Us.Draw.Count==(choose?5:6) && (!choose || t.Us.ShownHand!.Single()==Smile),"reveal only chosen card");
        }
        foreach(bool trigger in new[]{false,true}){
            var t=new Table();t.Us.Draw=[Bao,Small,Speed,Kamazo,Smile,Orochi];
            if(trigger)Trigger(t,Smile);else t.Play(Smile);
            t.Do("effect");
            Check(t.Moves.Length==2 && t.Moves.Single(a=>a.Amount>0).Amount==4,"top five, SMILE character only, maximum three");
            t.Do("playSeen",a=>a.Amount==4);
            t.Do("bottom",a=>a.Amount==3);t.Do("bottom",a=>a.Amount==1);t.Do("bottom",a=>a.Amount==2);
            Check(t.Us.Board.Single().Id==Speed && t.Us.Draw.AsEnumerable().Reverse().SequenceEqual([Bao,Kamazo,Orochi,Small,Smile])
                && t.Us.KnownBottom==4 && t.S.Phase=="main","remaining cards in chosen draw order");
        }
        var full=new Table();for(int i=0;i<5;i++)full.Spawn(full.Us,Small);
        full.Us.Draw=[Orochi,Speed];full.Play(Smile);full.Do("effect");
        Check(full.Moves.Count(m=>m.Target>=0)==5,"all replacement choices");
        full.Do("playSeen",m=>m.Target==full.Us.Board[1].Uid);
        Check(full.Us.Board.Count==5 && full.Us.Trash.Contains(Small) && full.Us.Draw.Single()==Orochi,"replace, then final card to bottom");
    }

    static void CounterAndTrigger(){
        foreach(string id in new[]{Speed,Hawkins}){
            var t=new Table();Back(t,1);Trigger(t,id);
            if(id==Hawkins)t.Do("addDon",m=>m.Amount==1);
            Check(t.Us.Board.Single().Id==id && t.Us.Rested==(id==Hawkins?1:0),"trigger deploy and on-play");
        }
        foreach(string id in new[]{March,Mortar,Thunder}){
            var t=new Table();Back(t,1);Trigger(t,id);
            if(id==March)t.Do("select");
            t.Do("addDon",m=>m.Amount==1);
            Check(t.Us.Active==10 && t.Us.Trash.Single()==id,"event trigger adds active DON");
        }
        foreach(string id in new[]{Mortar,Thunder})foreach(int life in new[]{2,3}){
            var t=new Table();t.Them.Hand=[id];t.Them.Life=Enumerable.Repeat(Small,life).ToList();
            t.Them.Don!.Move(t.S,1,"active","deck",[11]);
            Attack(t,t.Us.Leader,t.Them.Leader);t.Do("pass");t.Do("counterEvent");
            if(id==Mortar)t.Do("returnDon");
            Pick(t,t.Them.Leader);
            if(id==Mortar)t.Do("effect");
            else if(life==2)t.Do("addDon",m=>m.Amount==1);else t.Do("unmet");
            Check(t.S.Phase=="counter" && t.S.Fight!.Boost==(id==Mortar?2000:4000),"combat bonus");
            if(id==Mortar)Check(t.Them.Total==7 && t.Them.Hand.Count==1,"return two, draw one");
            else Check(t.Them.Active==7 && t.Them.Rested==(life==2?3:2),"rested DON only at low life");
        }
    }
}
