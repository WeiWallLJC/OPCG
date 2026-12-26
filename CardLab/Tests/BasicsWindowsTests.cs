using System.Text.Json;
using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class BasicsWindowsTests
{
    static JsonElement Json(object obj)=>JsonSerializer.SerializeToElement(obj,Wire.Json);
    static void Check(bool condition,string reason){
        if(!condition)throw new InvalidOperationException("Basic decisions: "+reason);
    }

    static void EmptyActivations()
    {
        Game Open(Setup setup){
            var g=new Game(setup,1,100);
            for(int i=0;i<2;i++)
                g=g.Step(g.Status.Actor,g.Revision,g.Actions.Single(a=>a.Kind=="keep").Key);
            return g;
        }
        var setup=Program.Sample("ace");
        var g=Open(setup);
        var saved=Wire.Digest(g.Export());
        var facts=g.Observe(1).GetProperty("choiceFacts");
        var exposed=Json(g.Decision(true)).GetProperty("choiceFacts");
        Check(exposed.GetRawText()==facts.GetRawText() && !g.Observe(0).TryGetProperty("choiceFacts",out _) &&
            !g.Observe(-1).TryGetProperty("choiceFacts",out _),"private offer visible outside actor");
        var activations=g.Actions.Where(a=>a.Kind=="activate").ToArray();
        Check(activations.Any(a=>a.Hand>=0) && activations.Any(a=>a.Cost>0),"test payment types");
        foreach(var action in activations){
            var after=g.Step(1,g.Revision,action.Key);
            Check(facts.GetProperty(action.Key).GetProperty("emptyTargets").GetBoolean() &&
                after.Actions is [{Kind:"select",Targets:[]}],"post-payment targets");
            Check(Wire.Digest(Game.Load(after.Export()).Export())==Wire.Digest(after.Export()),"replay altered");
        }
        var other=Wire.Copy(setup);
        Array.Reverse(other.Decks[0].Cards);
        var permuted=Open(other);
        Check(Wire.Digest(g.Observe(0))!=Wire.Digest(permuted.Observe(0)) &&
            Wire.Digest(g.Decision(true))==Wire.Digest(permuted.Decision(true)),"hidden hand leak");
        Check(saved==Wire.Digest(g.Export()),"fact projection mutated source");
        var active=g.DrillReplay(405,0,166);
        Check(active.Actions.Any(x=>x.Kind=="activate") &&
            !active.Observe(active.Status.Actor).TryGetProperty("choiceFacts",out _),"valid freeze marked empty");
    }

    // Every action remains legal. Check both projections and then play out
    // each alternative on a copy, including the nonlethal choices.
    static void CheckTerminal(Table t,string kind,string? reason,bool forcedPass=false)
    {
        var state=t.S;
        var rules=new Referee(CardLibrary.Current.Value.Ready,state);
        var legal=t.Moves;
        Check(legal.Any(m=>m.Kind==kind) && legal.Any(m=>m.Kind!=kind),"missing alternative");
        string digest=Wire.Digest(state);
        foreach(bool full in new[]{true,false}){
            var actor=Json(rules.Project(state.Actor,0,false,legal,includeCards:full));
            Check(actor.GetProperty("actions").GetArrayLength()==legal.Length,"projection removed legal action");
            bool present=actor.TryGetProperty("choiceFacts",out var facts);
            Check(present==(reason!=null || forcedPass),"unexpected terminal fact");
            if(present){
                var immediate=legal.Where(m=>m.Kind==kind && reason!=null).ToArray();
                Check(facts.EnumerateObject().Count()==immediate.Length+(forcedPass?1:0),"wrong number of results");
                if(forcedPass){
                    var pass=facts.GetProperty(legal.Single(m=>m.Kind=="pass").Key);
                    Check(pass.GetProperty("forcedOutcome").GetInt32()==-1 &&
                          pass.GetProperty("forcedReason").GetString()=="damage" &&
                          !pass.TryGetProperty("terminalOutcome",out _),"passing is not immediate damage");
                }
                foreach(var move in immediate){
                    var f=facts.GetProperty(move.Key);
                    Check(f.GetProperty("terminalOutcome").GetInt32()==-1 &&
                        f.GetProperty("terminalReason").GetString()==reason,"incorrect result for actor");
                }
            }
        }
        foreach(int seat in new[]{-1,1-state.Actor})
            Check(!Json(rules.Project(seat,0,false,legal)).TryGetProperty("choiceFacts",out _),"actor facts leaked");
        Check(digest==Wire.Digest(state),"choice preview mutated game");
        foreach(var move in legal){
            var branch=state.Copy();
            new Referee(CardLibrary.Current.Value.Ready,branch).Apply(move);
            if(reason!=null && move.Kind==kind)
                Check(branch.Winner==1-state.Actor && branch.Reason==reason,"terminal preview disagrees with play");
            else Check(branch.Winner<0,"unexpected immediate loss");
        }
    }

    static void TerminalActions()
    {
        foreach(var (ours,theirs,silenced) in new[]{(0,5,false),(5,0,false),(0,0,false),(1,1,false),(0,5,true)}){
            var t=new Table("OP14-001");
            t.Them.Leader=new(2,"OP09-081",0){Pool=t.Them.Don};
            t.Us.Life=Enumerable.Repeat("OP14-010",ours).ToList();
            t.Them.Life=Enumerable.Repeat("OP09-085",theirs).ToList();
            t.Spawn(t.Us,"OP09-118").Silenced=silenced;
            t.Spawn(t.Them,"OP09-093");
            t.Spawn(t.Them,"ST27-003");
            t.Do("attack",a=>a.Source==1 && a.Target==2);
            Check(t.Moves.Count(m=>m.Kind=="block")==2,"both blockers still available");
            CheckTerminal(t,"block",!silenced && (ours==0 || theirs==0)?"blockWin":null,theirs==0);
            if(ours==0 && theirs==5){
                t.Do("pass");t.Do("resolve");t.Do("take");
                Check(t.S.Winner<0 && t.Them.Life.Count==4,"passing Roger allows the defender to take the hit");
            }
        }
        foreach(int life in new[]{0,1}){
            var t=new Table();
            t.Them.Life=t.Them.Life.Take(life).ToList();
            t.Spawn(t.Them,"EB05-052");
            t.Them.Hand.Add("ST01-003");
            t.Do("attack",a=>a.Source==1 && a.Target==2);t.Do("pass");
            CheckTerminal(t,"resolve",null);
            t.Do("resolve");
            CheckTerminal(t,"acceptDamage",life==0?"damage":null);
        }
    }

    static void CounterWindows()
    {
        foreach(int life in new[]{0,1})
        foreach(int bonus in new[]{-1000,0,1000,2000}){
            var t=new Table();
            t.Them.Hand=["ST01-003","ST01-003","ST01-003"];
            t.Them.Life=t.Them.Life.Take(life).ToList();
            t.Us.Leader.TurnPower=bonus;
            t.Do("attack",a=>a.Target==2);t.Do("pass");
            while(true){
                int gap=new Referee(CardLibrary.Current.Value.Ready,t.S).DrillGap();
                CheckTerminal(t,"resolve",life==0 && gap>=0?"damage":null);
                if(gap<0)break;
                t.Do("counter",a=>a.Hand==0);
                if(!t.Moves.Any(a=>a.Kind=="counter"))break;
            }
            t.Do("resolve");
            Check(t.S.Winner<0 && t.Them.Life.Count==life,"guard did not complete");
        }
        var game=new Table();
        game.Them.Life.Clear();
        game.Spawn(game.Them,"OP09-093");
        game.Do("attack",a=>a.Target==2);
        CheckTerminal(game,"block",null,true);
        game.Do("pass");game.Do("resolve");
        Check(game.S.Winner==0,"forced pass disagrees with result");
        game=new();
        game.Them.Life.Clear();game.Them.Hand=["ST01-003"];
        var ally=game.Spawn(game.Them,"ST01-003",true);
        game.Do("attack",a=>a.Target==ally.Uid);game.Do("pass");
        CheckTerminal(game,"resolve",null);
        game=new();
        game.Them.Life.Clear();game.Them.Hand=["ST01-003"];
        game.Spawn(game.Them,"EB05-052").Silenced=true;
        game.Do("attack",a=>a.Target==2);game.Do("pass");
        CheckTerminal(game,"resolve","damage");
    }

    static void CounterEvents()
    {
        static JsonElement Facts(Table t){
            var s=t.S;
            var rules=new Referee(CardLibrary.Current.Value.Ready,s);
            var view=Json(rules.Project(s.Actor,0,false,t.Moves,includeCards:false));
            return view.TryGetProperty("choiceFacts",out var f)?f:Json(new{});
        }
        static bool Forced(Table t,Choice move)=>Facts(t).TryGetProperty(move.Key,out var f) &&
            f.TryGetProperty("forcedOutcome",out var n) && n.GetInt32()==-1;
        Table Begin(int gap,params string[] hand){
            var t=new Table();
            t.Them.Hand=[..hand];t.Them.Life.Clear();
            t.Us.Leader.TurnPower=gap;
            t.Spawn(t.Them,"OP09-093");
            t.Do("attack",a=>a.Target==2);
            return t;
        }
        var t=Begin(4000,"OP15-078","OP08-074");
        Check(Forced(t,t.Moves.Single(m=>m.Kind=="pass")),"unaffordable defense should block");
        t.Do("pass");
        Check(t.Moves.Where(m=>m.Kind!="resolve").All(m=>Forced(t,m)),"unmet draw cannot save defense");
        t=Begin(0,"OP15-078");
        Check(!Forced(t,t.Moves.Single(m=>m.Kind=="pass")),"event protects against a tie");
        t.Do("pass");t.Do("counterEvent");
        var guard=t.Moves.Single(m=>m.Targets?.Contains(2)==true);
        Check(!Forced(t,guard) && t.Moves.Where(m=>m.Key!=guard.Key).All(m=>Forced(t,m)),
            "the event must target the actual defender");
        t.Do("select",m=>m.Targets?.Contains(2)==true);
        t.Do("unmet");t.Do("resolve");
        Check(t.S.Winner<0,"event guard lost");
        t=Begin(0,"OP16-020","ST01-003");
        t.Do("pass");t.Do("counterEvent");
        Check(!Forced(t,t.Moves.Single(m=>m.Kind=="discardCost")),"paying discard should still save");
        t.Do("discardCost");
        Check(t.Moves.Any(m=>Forced(t,m)) && t.Moves.Any(m=>!Forced(t,m)),"target after cost");
        foreach(var move in t.Moves)
            Check(Facts(t).GetProperty(move.Key).GetProperty("guardNow").GetBoolean()==
                (move.Targets?.Contains(2)==true),"incorrect paid boost target");
        // Under the draw condition the future card is unknown, so both
        // shuffles must leave passing and trying the event available.
        t=Begin(4000,"OP15-078");
        var don=t.Them.Don!;
        don.Move(t.S,1,"active","deck",don.Ids("active").Take(4).ToArray());
        var pass=t.Moves.Single(m=>m.Kind=="pass");
        Check(!Forced(t,pass),"future draw treated as known");
        var before=Facts(t).GetRawText();
        t.Them.Draw.Reverse();
        Check(before==Facts(t).GetRawText(),"counter prediction exposed deck order");
        t=Begin(3000,"OP09-078","OP17-109");
        t.Them.Leader=new(2,"OP09-062",0){Pool=t.Them.Don};
        t.Do("pass");t.Do("counterEvent");t.Do("returnDon");t.Do("discard");
        string projected=Facts(t).GetRawText();
        foreach(var move in t.Moves)
            Check(Facts(t).GetProperty(move.Key).GetProperty("guardNow").GetBoolean()==
                (move.Targets?.Contains(2)==true),"boost followed by draw");
        t.Them.Draw.Reverse();
        Check(projected==Facts(t).GetRawText(),"boost relied on future draws");
        t.Do("select",m=>m.Targets?.Contains(2)==true);
        t.Do("effect");t.Do("resolve");
        Check(t.S.Winner<0,"boost before draw failed to defend");
    }

    static void OtherOutcomes()
    {
        void Verify(Table t,string kind,int outcome,string reason,Func<Choice,bool>? where=null){
            var state=t.S;
            var legal=t.Moves;
            var a=legal.Single(m=>m.Kind==kind && (where==null || where(m)));
            string digest=Wire.Digest(state);
            var rules=new Referee(CardLibrary.Current.Value.Ready,state);
            var v=Json(rules.Project(state.Actor,0,false,legal,includeCards:false));
            Check(digest==Wire.Digest(state),"probe mutated live state");
            var fact=default(JsonElement);
            bool marked=v.TryGetProperty("choiceFacts",out var all) && all.TryGetProperty(a.Key,out fact)
                && fact.TryGetProperty("terminalOutcome",out _);
            Check(marked==(outcome!=0),kind+" terminal presence "+outcome);
            if(marked)Check(fact.GetProperty("terminalOutcome").GetInt32()==outcome &&
                fact.GetProperty("terminalReason").GetString()==reason,kind+" terminal reason");
            var branch=state.Copy();
            new Referee(CardLibrary.Current.Value.Ready,branch).Apply(a);
            Check((branch.Winner<0?0:branch.Winner==state.Actor?1:-1)==outcome &&
                branch.Reason==reason,kind+" preview differs from settlement");
        }
        Table Pending(Instruction step,string leader="ST01-001"){
            var t=new Table(leader);
            t.S.Phase="effect";
            t.S.Queue.Add(new(0,-1,"EB03-055",new(Timing.KnockedOut,Operation.Sequence,1,Plan:new([step]))));
            return t;
        }
        var t=Pending(new(Operation.DirectDamage,OptionalTarget:true));
        t.Them.Life.Clear();
        Verify(t,"effect",1,"damage");Verify(t,"decline",0,"");
        t.Spawn(t.Them,"EB05-052");
        Verify(t,"effect",0,"");
        t=Pending(new(Operation.DirectDamage,SelfDamage:true));
        t.Us.Life.Clear();
        Verify(t,t.Moves.Single().Kind,-1,"damage");
        t=Pending(new(Operation.SearchHidden));
        t.Us.Draw=["ST01-003"];
        t.S.Look=new(t.S.Queue.Single(),new(Operation.SearchHidden),1);
        t.S.Queue.Clear();
        Verify(t,"search",-1,"deckOut",m=>m.Amount==1);
        Verify(t,"search",0,"",m=>m.Amount==0);
        var search=t.Moves.Single(m=>m.Amount==1);
        var rules=new Referee(CardLibrary.Current.Value.Ready,t.S);
        var projected=Json(rules.Project(0,0,false,t.Moves));
        Check(projected.GetProperty("choiceFacts").GetProperty(search.Key).GetProperty("handGain").GetInt32()==1,
            "terminal fact replaced search facts");
        t=new();t.Us.Hand=["OP02-096"];t.Us.Draw=["ST01-003"];
        var play=t.Moves.Single(a=>a.Kind=="play");
        var preview=Json(new Referee(CardLibrary.Current.Value.Ready,t.S).Project(0,0,false,t.Moves));
        Check(preview.GetProperty("choiceFacts").GetProperty(play.Key).GetProperty("forcedOutcome").GetInt32()==-1,
            "mandatory draw after play");
        t.Do("play");t.Do("effect");
        Check(t.S.Reason=="deckOut" && t.S.Winner==1,"mandatory draw result");
        foreach(var (leader,result,reason) in new[]{("ST01-001",-1,"deckOut"),
            ("OP03-040",1,"deckOutWin"),("OP15-022",0,"")}){
            t=Pending(new(Operation.Draw,2,OptionalTarget:true),leader);
            t.Us.Draw=["ST01-003","ST01-004"];
            Verify(t,"effect",0,"",m=>m.Amount==1);
            Verify(t,"effect",result,reason,m=>m.Amount==2);
            Verify(t,"decline",0,"");
            t.Us.OwnEffectDrawLocked=true;
            Verify(t,"effect",0,"",m=>m.Amount==2);
            t.Us.OwnEffectDrawLocked=false;
            if(result==0){
                t.Do("effect",m=>m.Amount==2);
                Check(t.Us.DeckOutPending,"missing delayed loss");
                Verify(t,"end",-1,"deckOut");
            }
        }
        t=new();t.Them.Draw=["ST01-003"];
        Verify(t,"end",1,"deckOut");
        t.Them.Draw=["ST01-005"];
        Verify(t,"end",1,"deckOut");
        t.Them.Leader=new(2,"OP03-040",0){Pool=t.Them.Don};
        Verify(t,"end",-1,"deckOutWin");
        t.S.ExtraTurns=1;
        Verify(t,"end",0,"");
        t.Us.Draw=["ST01-003"];
        Verify(t,"end",-1,"deckOut");
    }

    public static void Run()
    {
        EmptyActivations();
        TerminalActions();
        CounterWindows();
        CounterEvents();
        OtherOutcomes();
        var server=new Server();
        JsonElement Call(object message){
            var reply=Json(server.Handle(Json(message)));
            Check(reply.GetProperty("ok").GetBoolean(),"request rejected");
            return reply.GetProperty("result");
        }
        const string game="basics";
        const string op="basicsWindows";
        var setup=Program.Sample("ace");
        Call(new{op="new",game,seed=3,first=0,sample="ace"});
        var truth=Call(new{op,game,seed=405,count=2,first=0,samples=1,salt=4}).GetProperty("rows");
        var blind=Call(new{op,game,seed=405,count=2,first=0,samples=2,salt=6,score=false}).GetProperty("rows");
        Check(blind.GetArrayLength()==truth.GetArrayLength(),"blind rows");
        Dictionary<string,int> counts=[];
        for(int i=0;i<blind.GetArrayLength();i++){
            var row=blind[i];
            var task=row.GetProperty("task").GetString()!;
            counts[task]=counts.GetValueOrDefault(task)+1;
            var v=row.GetProperty("view");
            StartingDeckTests.Player(v,setup);
            Check(!row.TryGetProperty("score",out _) && !row.TryGetProperty("scoreSeed",out _) &&
                row.EnumerateObject().All(p=>p.Value.GetRawText()==truth[i].GetProperty(p.Name).GetRawText()),
                "blind selection changed or contains outcomes");
            var moves=v.GetProperty("actions");
            Check(moves.GetArrayLength()>=2,"forced move");
            bool hasScore=truth[i].TryGetProperty("score",out var score);
            if(task=="counter"){
                Check(!hasScore && moves.EnumerateArray().Any(a=>a.GetProperty("kind").GetString()=="counter"),
                    "ordinary counter missing or scored");
                continue;
            }
            Check(hasScore && score.GetProperty("wins").GetArrayLength()==moves.GetArrayLength() &&
                score.GetProperty("cuts").GetArrayLength()==moves.GetArrayLength(),"misaligned labels");
            if(task=="main")continue;
            foreach(var move in moves.EnumerateArray()){
                var fact=v.GetProperty("choiceFacts").GetProperty(move.GetProperty("key").GetString()!);
                int n=move.GetProperty("amount").GetInt32();
                Check(task switch{
                    "target"=>fact.GetProperty("operation").GetString() is "rest" or "freeze",
                    "search"=>fact.GetProperty("handGain").GetInt32()==
                        (move.TryGetProperty("targets",out var ids)?ids.GetArrayLength():(n>0?1:0)),
                    "ready"=>fact.GetProperty("donGain").GetInt32()==n,
                    _=>false
                },"unrecognized actor choice fact");
            }
        }
        foreach(string task in new[]{"main","counter","search","ready","target"})
            Check(counts.GetValueOrDefault(task)>0 && counts[task]<=(task is "main" or "counter"?6:4),"task diversity or cap");
    }
}
