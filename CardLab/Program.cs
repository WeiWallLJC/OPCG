using System.Text;
using System.Text.Json;
namespace CardLab;

internal static class Program
{
    internal static string Table=>Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../inputs/features.tsv"));
    internal static Setup Sample(string name)=>name switch{
        "demo"=>Samples.Demo(),"blue"=>Samples.Blue(Table),
        "duel" or "reverse"=>DuelCatalog.Build(Table,name=="reverse"),
        _=>SampleDecks.Build(name)};
    static void CheckPool(int rounds)
    {
        TurnWindowsTests.Run();BasicsWindowsTests.Run();
        RuleFactsTests.Run();
        DeckWindowTests.Run();BrothersTests.Run();CostWindowTests.Run();
        WhiteStarterTests.Run();SongTests.Run();NextStartersTests.Run();
        Pack22Tests.Run();Pack27Tests.Run();Pack31Tests.Run();Pack37Tests.Run();
        FirstPurpleTests.Run();FirstRedTests.Run();FirstGreenTests.Run();FirstBlueTests.Run();
        SharedSeriesTests.Run();ExtraPackTests.Run();SixthSeriesTests.Run();FifthSeriesTests.Run();
        SeventhGreenTests.Run();SeventhBlueTests.Run();SeventhDarkTests.Run();
        EighthGreenTests.Run();EighthDarkTests.Run();EighthBlueTests.Run();
        NinthGreenTests.Run();NinthBlueTests.Run();NinthDarkTests.Run();
        TenthGreenTests.Run();TenthBlueTests.Run();TenthDarkTests.Run();
        EleventhGreenTests.Run();EleventhBlueTests.Run();EleventhDarkTests.Run();
        TwelfthGreenTests.Run();TwelfthBlueTests.Run();TwelfthDarkTests.Run();
        ThirteenthGreenTests.Run();ThirteenthBlueTests.Run();ThirteenthDarkTests.Run();
        FourteenthGreenTests.Run();FourteenthBlueTests.Run();FourteenthDarkTests.Run();
        FifteenthGreenTests.Run();FifteenthBlueTests.Run();FifteenthDarkTests.Run();
        SixteenthGreenTests.Run();SixteenthBlueTests.Run();SixteenthDarkTests.Run();
        SeventeenthGreenTests.Run();SeventeenthBlueTests.Run();SeventeenthDarkTests.Run();
        EighteenthGreenTests.Run();EighteenthBlueTests.Run();EighteenthDarkTests.Run();
        EarlyRedGreenTests.Run();EarlyDarkTests.Run();EarlyBluePurpleTests.Run();
        Console.WriteLine("PASS all standard sets and cross-series effect scenarios, private choices and replay");
        FaceLifeTests.Run();LifeOrderTests.Run();FinalStarterTests.Run();
        FieldChecksTests.Run();HandChecksTests.Run();PoolTests.PaymentsAndLife();
        PoolTests.Run(rounds);
    }
    static int Main(string[] args)
    {
        Console.InputEncoding=Console.OutputEncoding=new UTF8Encoding(false);
        try{
            switch(args.FirstOrDefault()){
                case "serve":new Server().Run();break;
                case "audit-pool":EffectEntryTests.Run();CheckPool(12);break;
                case "test":SampledForkTests.Run();CatalogTests.Run();AutoCatalogTests.Run();ScenarioTests.Run();DuelTests.Run();DonTests.Run();Console.WriteLine("PASS catalog, scenarios & duel");IntegrationTests.Run();
                    ExpandedGreenTests.Run(Sample("shanks"));ExpandedRedTests.Run(Sample("ace"));NewgateTests.Run(Sample("newgate"));
                    BuggyTests.Run(Sample("baji"));SlashTests.Run(Sample("mihawk"));WanoTests.Run(Sample("yamato"));
                    TwinTests.Run(Sample("rbace"));LifeTests.Run(Sample("sabo"));StarterTests.Run(Sample("st01"));
                    StarterNextTests.Run();LookLifeTests.Run();StarterTenTests.Run();StarterTwentyTests.Run();
                    CheckPool(2);break;
                case "scan":Print(LocalCatalog.Scan(Table));break;
                case "coverage":Print(CardLibrary.Current.Value.Report(args.ElementAtOrDefault(1)));break;
                case "decks":
                    if(args.Length!=3 && !(args.Length==4 && args[3]=="--experimental"))throw new RuleException("usage","decks 需要两份 .deck 文件路径");
                    Print(CardLibrary.Current.Value.Build(LocalCatalog.ReadDeck(args[1]),LocalCatalog.ReadDeck(args[2]),args.Length==4));
                    break;
                case "sample":Print(Sample(args.ElementAtOrDefault(1)??"demo"));break;
                case "check":Rulebook.Validate(JsonSerializer.Deserialize<Setup>(File.ReadAllText(args[1]),Wire.Json)!);Print(new{valid=true});break;
                case "bench":Bench(args.Length>1?int.Parse(args[1]):100,args.ElementAtOrDefault(2)??"demo");break;
                default:Console.WriteLine("CardLab | serve | test | scan | coverage [FILE.tsv] | sample NAME | check FILE | decks LEFT RIGHT [--experimental] | bench [n] [NAME]");break;
            }
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e is RuleException ? e.Message:e);return 1;}
    }
    static void Print(object? v)=>Console.WriteLine(JsonSerializer.Serialize(v,Wire.Json));
    static void Bench(int n,string name){
        if(n<1)throw new ArgumentOutOfRangeException(nameof(n));
        var sample=Sample(name);
        int[] won=new int[2];long steps=0;
        var timer=System.Diagnostics.Stopwatch.StartNew();
        for(int i=0;i<n;i++){
            var game=new Game(sample,i%2,i,name);
            var rng=new Random(i*31+29);
            while(game.Status.Actor!=-1){
                var moves=game.Actions;
                game=game.Step(game.Status.Actor,game.Revision,moves[rng.Next(moves.Count)].Key);
            }
            won[game.Status.Winner]++;steps+=game.Revision;
        }
        Print(new{sample=name,policy="uniform-test",games=n,won,steps,seconds=timer.Elapsed.TotalSeconds});
    }
}

internal sealed class Server
{
    readonly Dictionary<string,Game> games=[];
    readonly Dictionary<string,Setup> samples=[];
    static string Text(JsonElement obj,string key)=>obj.GetProperty(key).GetString()??throw new RuleException("field",key);
    static int Number(JsonElement obj,string key)=>obj.GetProperty(key).GetInt32();
    static bool Compact(JsonElement obj)=>obj.TryGetProperty("compact",out var option) && option.GetBoolean();
    Status Put(string key,Game game){
        if(key.Length is 0 or >64 || key.Any(ch=>!char.IsAsciiLetterOrDigit(ch)&&ch!='-'&&ch!='_'))
            throw new RuleException("handle","对局名格式无效");
        if(games.Count>=128||!games.TryAdd(key,game))throw new RuleException("duplicate","对局已存在或已达上限");
        return game.Status;
    }
    object Request(JsonElement msg,bool child)
    {
        var op=Text(msg,"op");
        if(op=="batch"){
            var requests=msg.GetProperty("requests");
            if(child || requests.GetArrayLength()>512)throw new RuleException("batch","单批最多 512 条，不支持嵌套");
            return requests.EnumerateArray().Select(m=>Handle(m,true)).ToArray();
        }
        if(op is "cardCatalog" or "cardRules" or "deckCheck" or "deckSetup")return Workshop.Request(op,msg);
        if(op=="validate"){
            var candidate=msg.GetProperty("setup").Deserialize<Setup>(Wire.Json)!;
            Rulebook.Validate(candidate);return new{valid=true,version=Rulebook.Version};
        }
        if(op=="info")return new{rules=Rulebook.Version,replay=Game.ReplaySchema,journal=Game.JournalSchema};
        var id=Text(msg,"game");
        if(op=="new"){
            bool custom=msg.TryGetProperty("setup",out var cfg);
            string sample=msg.TryGetProperty("sample",out _)?Text(msg,"sample"):custom?"custom":"demo";
            if(custom!=(sample=="custom"))throw new RuleException("sample","示例和自定义构筑冲突或样本名无效");
            Setup setup;
            if(custom)setup=cfg.Deserialize<Setup>(Wire.Json)!;
            else if(!samples.TryGetValue(sample,out setup!))samples[sample]=setup=Program.Sample(sample);
            return Put(id,new Game(setup,Number(msg,"first"),Number(msg,"seed"),sample));
        }
        if(op=="load")return Put(id,Game.Load(msg.GetProperty("replay").Deserialize<Record>(Wire.Json)!));
        if(!games.TryGetValue(id,out var game))throw new RuleException("gameNotFound","对局不存在");
        switch(op){
        case "observe":return game.Observe(Number(msg,"seat"));
        case "decision":return game.Decision(Compact(msg));
        case "drillWindows":
            return game.DrillWindows(Number(msg,"seed"),Number(msg,"count"),Number(msg,"first"),
                Number(msg,"samples"),Number(msg,"salt"),!msg.TryGetProperty("score",out var grade) || grade.GetBoolean());
        case "turnWindows":
            return game.TurnWindows(Number(msg,"seed"),Number(msg,"count"),Number(msg,"first"),
                Number(msg,"samples"),Number(msg,"salt"),!msg.TryGetProperty("score",out var score) || score.GetBoolean());
        case "basicsWindows":
            return game.BasicsWindows(Number(msg,"seed"),Number(msg,"count"),Number(msg,"first"),
                Number(msg,"samples"),Number(msg,"salt"),!msg.TryGetProperty("score",out var basicGrade) || basicGrade.GetBoolean());
        case "drillReplay":
            var cursor=game.DrillReplay(Number(msg,"seed"),Number(msg,"first"),Number(msg,"revision"));
            if(!msg.TryGetProperty("to",out _))return cursor.Export();
            var snapshot=cursor.DrillCursor();
            Put(Text(msg,"to"),cursor);
            return snapshot;
        case "playout":return game.Playout(Number(msg,"seed"));
        case "status":return game.Status;
        case "estimate":case "sampledFork":
            if(msg.TryGetProperty("rivalDeck",out var rival)){
                if(op!="sampledFork" || msg.TryGetProperty("assumeDecks",out _) ||
                    msg.TryGetProperty("hypothesis",out _) || rival.ValueKind!=JsonValueKind.Array ||
                    rival.GetArrayLength()!=50 || rival.EnumerateArray().Any(x=>x.ValueKind!=JsonValueKind.String))
                    throw new RuleException("knowledge","闭牌表推演仅接受对方的 50 张主牌假设，不可混用其他构筑来源");
                return Put(Text(msg,"to"),game.ClosedFork(Number(msg,"seat"),Number(msg,"revision"),
                    Number(msg,"seed"),rival.EnumerateArray().Select(x=>x.GetString()!).ToArray()));
            }
            bool open=msg.TryGetProperty("assumeDecks",out var assumed) && assumed.GetString()=="open";
            var hypothesis=msg.TryGetProperty("hypothesis",out var h)?h.Deserialize<Setup>(Wire.Json):null;
            if(op=="sampledFork"){
                if(!open && assumed.ValueKind!=JsonValueKind.Undefined)
                    throw new RuleException("knowledge","采样须明确使用公开构筑，或仅提供构筑假设");
                return Put(Text(msg,"to"),game.SampledFork(Number(msg,"seat"),Number(msg,"revision"),Number(msg,"seed"),open,hypothesis));
            }
            return game.Estimate(Number(msg,"seat"),Number(msg,"revision"),Number(msg,"seed"),
                Number(msg,"samples"),open,hypothesis,msg.TryGetProperty("keys",out var keys)?keys.Deserialize<string[]>(Wire.Json):null);
        case "step":case "act":
            var next=game.Step(Number(msg,"seat"),Number(msg,"revision"),Text(msg,"key"),
                msg.TryGetProperty("analysis",out var a)?a:null,
                msg.TryGetProperty("donIds",out var ids)?ids.Deserialize<int[]>(Wire.Json):null);
            var result=op=="act"?next.Decision(Compact(msg)):next.Status;
            games[id]=next;return result;
        case "fork":return Put(Text(msg,"to"),game);
        case "undo":
            var prev=game.Undo(Number(msg,"count"));games[id]=prev;return prev.Status;
        case "drop":games.Remove(id);return new{dropped=true};
        case "replay":return game.Export();
        case "journal":return game.Journal(Text(msg,"audience"));
        default:throw new RuleException("op","未知操作");
        }
    }
    static object Error(Exception e)=>new{ok=false,error=new{code=e is RuleException r?r.Code:"invalidRequest",message=e.Message}};
    internal object Handle(JsonElement msg,bool child=false)
    {
        try{return new{ok=true,result=Request(msg,child)};}
        catch(Exception e)when(e is not OutOfMemoryException){return Error(e);}
    }
    public void Run()
    {
        while(Console.ReadLine() is {} line){
            try{
                using var doc=JsonDocument.Parse(line);
                Console.WriteLine(JsonSerializer.Serialize(Handle(doc.RootElement),Wire.Json));
            }catch(Exception e)when(e is not OutOfMemoryException){Console.WriteLine(JsonSerializer.Serialize(Error(e),Wire.Json));}
        }
    }
}
