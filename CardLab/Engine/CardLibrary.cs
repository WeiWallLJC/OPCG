using System.Text;

namespace CardLab;

// The simulation only receives cards from the selected decks. The catalogue
// keeps unverified translations separate from the normal play and training pool.
internal sealed class CardLibrary
{
    internal static readonly IReadOnlyDictionary<string,string> Excluded=new Dictionary<string,string>(StringComparer.Ordinal){
        ["P-998"]="SIM 彩蛋咚，不加入主牌组",
        ["P-999"]="限定活动领袖，不加入常规卡池"
    };
    internal readonly Dictionary<string,Card> Ready=new(StringComparer.Ordinal);
    internal readonly Dictionary<string,Card> Candidates=new(StringComparer.Ordinal);
    internal readonly Dictionary<string,string> Sources=new(StringComparer.Ordinal);
    readonly Dictionary<string,string> checkedBy=new(StringComparer.Ordinal);
    readonly string table;
    readonly string directory;
    readonly Dictionary<string,string> raw;
    readonly Dictionary<string,string[]> facts;
    internal static readonly Lazy<CardLibrary> Current=new(()=>new(Program.Table));
    internal CardLibrary(string path)
    {
        table=path;
        directory=Path.GetDirectoryName(path)!;
        string FileAt(string name)=>Path.Combine(directory,name);
        var fixes=File.ReadLines(FileAt("trait-fixes.tsv")).Select(x=>x.Split('\t'))
            .ToDictionary(v=>v[0],v=>v[1].Split(','));
        facts=File.ReadLines(FileAt("review.tsv")).Select(x=>x.Split('\t')).ToDictionary(v=>v[0]);
        raw=File.ReadLines(table).ToDictionary(x=>x.Split('\t',2)[0]);
        var hand=DuelCatalog.Reviewed(table).Concat(Samples.Blue(table).Cards).ToDictionary(x=>x.Id);
        var plain=LocalCatalog.Plain(table).ToDictionary(x=>x.Id);
        var packs=new Dictionary<string,Func<Card,Card>>();
        void Register(IEnumerable<string> ids,Func<Card,Card> define){
            foreach(string id in ids)packs.Add(id,define);
        }
        Register(SlashPack.Ids,SlashPack.Define);
        Register(WanoPack.Ids,WanoPack.Define);
        Register(TwinPack.Ids,TwinPack.Define);
        Register(LifePack.Ids,LifePack.Define);
        Register(EarlyPack.Ids,EarlyPack.Define);
        Register(LatePack.Ids,LatePack.Define);
        Register(ExtraPack.Ids,ExtraPack.Define);
        Register(StarterPack.Ids,StarterPack.Define);
        Register(StarterNextPack.Ids,StarterNextPack.Define);
        Register(MoreStarters.Ids,MoreStarters.Define);
        Register(MoreActions.Ids,MoreActions.Define);
        Register(MoreSearch.Ids,MoreSearch.Define);
        Register(MorePassive.Ids,MorePassive.Define);
        Register(LifeStarterPack.Ids,LifeStarterPack.Define);
        Register(StarterTen.Ids,StarterTen.Define);
        Register(StarterTwenty.Ids,StarterTwenty.Define);
        Register(StarterThirty.Ids,StarterThirty.Define);
        Register(HandChecks.Ids,HandChecks.Define);
        Register(FieldChecks.Ids,FieldChecks.Define);
        Register(RestChecks.Ids,RestChecks.Define);
        Register(OpponentChecks.Ids,OpponentChecks.Define);
        Register(FinalStarters.Ids,FinalStarters.Define);
        Register(RevealChecks.Ids,RevealChecks.Define);
        Register(LifeAndNames.Ids,LifeAndNames.Define);
        Register(DeckWindows.Ids,DeckWindows.Define);
        Register(Brothers.Ids,Brothers.Define);
        Register(CostWindow.Ids,CostWindow.Define);
        Register(WhiteStarter.Ids,WhiteStarter.Define);
        Register(SongCard.Ids,SongCard.Define);
        Register(NextStarters.Ids,NextStarters.Define);
        Register(Pack22.Ids,Pack22.Define);
        Register(Pack27.Ids,Pack27.Define);
        Register(Pack31.Ids,Pack31.Define);
        Register(Pack37.Ids,Pack37.Define);
        Register(FirstRed.Ids,FirstRed.Define);
        Register(FirstGreen.Ids,FirstGreen.Define);
        Register(FirstBlue.Ids,FirstBlue.Define);
        Register(FirstPurple.Ids,FirstPurple.Define);
        Register(SharedSeries.Ids,SharedSeries.Define);
        Register(EarlyRedGreen.Ids,EarlyRedGreen.Define);
        Register(EarlyBluePurple.Ids,EarlyBluePurple.Define);
        Register(EarlyDark.Ids,EarlyDark.Define);
        Register(FifthSeries.Ids,FifthSeries.Define);
        Register(SixthSeries.Ids,SixthSeries.Define);
        Register(SeventhGreen.Ids,SeventhGreen.Define);
        Register(SeventhBlue.Ids,SeventhBlue.Define);
        Register(SeventhDark.Ids,SeventhDark.Define);
        Register(EighthGreen.Ids,EighthGreen.Define);
        Register(EighthDark.Ids,EighthDark.Define);
        Register(EighthBlue.Ids,EighthBlue.Define);
        Register(NinthGreen.Ids,NinthGreen.Define);
        Register(NinthBlue.Ids,NinthBlue.Define);
        Register(NinthDark.Ids,NinthDark.Define);
        Register(TenthGreen.Ids,TenthGreen.Define);
        Register(TenthBlue.Ids,TenthBlue.Define);
        Register(TenthDark.Ids,TenthDark.Define);
        Register(EleventhGreen.Ids,EleventhGreen.Define);
        Register(EleventhBlue.Ids,EleventhBlue.Define);
        Register(EleventhDark.Ids,EleventhDark.Define);
        Register(TwelfthGreen.Ids,TwelfthGreen.Define);
        Register(TwelfthBlue.Ids,TwelfthBlue.Define);
        Register(TwelfthDark.Ids,TwelfthDark.Define);
        Register(ThirteenthGreen.Ids,ThirteenthGreen.Define);
        Register(ThirteenthBlue.Ids,ThirteenthBlue.Define);
        Register(ThirteenthDark.Ids,ThirteenthDark.Define);
        Register(FourteenthGreen.Ids,FourteenthGreen.Define);
        Register(FourteenthBlue.Ids,FourteenthBlue.Define);
        Register(FourteenthDark.Ids,FourteenthDark.Define);
        Register(FifteenthGreen.Ids,FifteenthGreen.Define);
        Register(FifteenthBlue.Ids,FifteenthBlue.Define);
        Register(FifteenthDark.Ids,FifteenthDark.Define);
        Register(SixteenthGreen.Ids,SixteenthGreen.Define);
        Register(SixteenthBlue.Ids,SixteenthBlue.Define);
        Register(SixteenthDark.Ids,SixteenthDark.Define);
        Register(SeventeenthGreen.Ids,SeventeenthGreen.Define);
        Register(SeventeenthBlue.Ids,SeventeenthBlue.Define);
        Register(SeventeenthDark.Ids,SeventeenthDark.Define);
        Register(EighteenthGreen.Ids,EighteenthGreen.Define);
        Register(EighteenthBlue.Ids,EighteenthBlue.Define);
        Register(EighteenthDark.Ids,EighteenthDark.Define);
        Register(LifeWindowCards.Ids,LifeWindowCards.Define);
        var keywords=File.ReadLines(FileAt("keywords.tsv")).Select(x=>x.Split('\t')).ToDictionary(r=>r[0],r=>Enum.Parse<Keyword>(r[1]));
        var reviewed=new[]{"early","late","extra"}.SelectMany(group=>File.ReadLines(FileAt("reviewed-"+group+".tsv")))
            .Select(x=>x.Split('\t')).ToDictionary(r=>r[0]);
        foreach(var (id,line) in raw){
            if(Excluded.ContainsKey(id) || !facts.TryGetValue(id,out var row))continue;
            var traits=fixes.GetValueOrDefault(id)??line.Split('\t').Where(x=>x.StartsWith("tag=")).Select(x=>x[4..]).ToArray();
            var basis=new Card(id,Enum.Parse<CardKind>(row[2]),row[7].Split(','),int.Parse(row[3]),int.Parse(row[4]),
                int.Parse(row[5]),int.Parse(row[6]),Traits:traits.Length==0?null:traits,Name:row[1],Attribute:row[8]==""?null:row[8]);
            Card Merge(Card card){
                if(card.Kind!=basis.Kind || card.Cost!=basis.Cost || card.Power!=basis.Power ||
                   card.Counter!=basis.Counter || !card.Colors.Order().SequenceEqual(basis.Colors.Order()) ||
                   card.Life!=basis.Life)throw new RuleException("review_changed","卡面数据不匹配 "+id);
                return card with {Name=basis.Name,Attribute=basis.Attribute,Traits=basis.Traits};
            }
            if(hand.TryGetValue(id,out var c))Ready[id]=Merge(c);
            else if(packs.TryGetValue(id,out var define))Ready[id]=Merge(define(basis));
            else if(keywords.TryGetValue(id,out var keyword))Ready[id]=basis with {Keywords=keyword};
            else if(plain.ContainsKey(id) && row[9]=="1")Ready[id]=Merge(plain[id]);
            else if(AutoCatalog.Parse(line) is {} candidate && !row[10].Contains("cost")){
                var translated=Merge(candidate);
                if(reviewed.TryGetValue(id,out var expected) && expected.Length==3 &&
                   Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(line)))==expected[2] &&
                   Description(translated)==expected[1])Ready[id]=translated;
                else Candidates[id]=translated;
            }
            Sources[id]=row[11];
            if(Ready.TryGetValue(id,out var actual)){
                if(row[9]!="1" && Description(actual).Length==0)
                    throw new RuleException("empty_rule","卡面有效果却没有结算规则 "+id);
                checkedBy[id]=row[9]=="1"?"无效果卡表核对":hand.ContainsKey(id)?"原构筑专门定义":
                    packs.TryGetValue(id,out var mapping)?mapping.Method.DeclaringType!.Name:
                    keywords.ContainsKey(id)?"关键词核对":"译码与卡面逐张核对";
            }
        }
        foreach(var pair in keywords)if(!Ready.TryGetValue(pair.Key,out var card) || card.Keywords!=pair.Value)
            throw new RuleException("review_changed","关键词不匹配 "+pair.Key);
        foreach(var id in reviewed.Keys.Concat(packs.Keys))if(!Ready.ContainsKey(id) || reviewed.ContainsKey(id)&&checkedBy[id]!="译码与卡面逐张核对")
            throw new RuleException("review_changed","缺少登记效果 "+id);
        var validation=Pair("ace","shanks");
        Rulebook.Validate(validation with {Cards=Ready.Values.ToArray()});
    }

    public Setup Build(Deck left,Deck right,bool experimental=false)
    {
        string[] ids=left.Cards.Concat(right.Cards).Append(left.Leader).Append(right.Leader).Distinct().ToArray();
        var definitions=new List<Card>();
        var missing=new List<string>();
        foreach(string id in ids){
            if(Excluded.TryGetValue(id,out var reason))throw new RuleException("catalog_excluded",id+" "+reason);
            if(Ready.TryGetValue(id,out var known))definitions.Add(known);
            else if(experimental && Candidates.TryGetValue(id,out var candidate))definitions.Add(candidate);
            else missing.Add(id+(Candidates.ContainsKey(id)?"（自动译码待核对）":""));
        }
        if(missing.Count>0)throw new RuleException("catalog_unsupported","以下卡号尚未通过核对，未开局："+string.Join("、",missing));
        var setup=new Setup([..definitions],[left,right]);
        Rulebook.Validate(setup);
        return setup;
    }
    public Setup Pair(string player,string opponent)
    {
        Deck Read(string name)=>LocalCatalog.ReadDeck(Path.Combine(directory,name.StartsWith("st")?"starters":"decks",name+".deck"));
        return Build(Read(player),Read(opponent));
    }

    public Setup SaboTrial()
    {
        var original=LocalCatalog.ReadDeck(Path.Combine(directory,"decks","sabo.deck"),48);
        return Build(new(original.Leader,[..original.Cards,"OP04-016","OP04-016"]),
            LocalCatalog.ReadDeck(Path.Combine(directory,"decks","shanks.deck")));
    }

    static string Description(Card card)=>System.Text.Json.JsonSerializer.SerializeToElement(
        Referee.Describe(card),Wire.Json).GetProperty("description").GetString()!;

    public object Report(string? output)
    {
        var belongs=new Dictionary<string,List<string>>();
        var lists=new[]{"decks","starters"}.SelectMany(d=>Directory.GetFiles(Path.Combine(directory,d),"*.deck")).Order().Select(path=>{
            var name=Path.GetFileNameWithoutExtension(path);
            string[] ids=File.ReadLines(path).Where(x=>x.Contains('x')).Select(x=>x.Split('x')[1]).Distinct().ToArray();
            foreach(var id in ids){
                if(!belongs.ContainsKey(id))belongs[id]=[];
                belongs[id].Add(name);
            }
            var missing=ids.Where(id=>!Ready.ContainsKey(id)).ToArray();
            string? reason=null;
            try{var d=LocalCatalog.ReadDeck(path);Build(d,d);}
            catch(RuleException e){reason=e.Message;}
            return new{name,total=ids.Length,implemented=ids.Length-missing.Length,missing,reason};
        }).ToArray();
        if(output!=null){
            using var file=new StreamWriter(output,false,new UTF8Encoding(true));
            file.WriteLine("卡号\t卡名\t可用状态\t卡种\t所属构筑\t已实现效果或待核对的动作\t资料\t规则来源\t检查范围");
            foreach(var (id,line) in raw.OrderBy(k=>k.Key)){
                var row=facts.GetValueOrDefault(id);
                var card=Ready.GetValueOrDefault(id)??Candidates.GetValueOrDefault(id);
                string state=Excluded.ContainsKey(id)?"已排除":Ready.ContainsKey(id)?row?[9]=="1"?"已核对无效果":"已实现":
                    card!=null?"自动转换待核对":row==null?"特殊编号待核对":"待实现";
                string description=Excluded.TryGetValue(id,out var excluded)?excluded:card==null?string.Join("、",line.Split('\t').Where(x=>x.StartsWith("do."))
                    .Select(x=>x.Split('=')[0][3..]).Distinct()):Description(card);
                string decks=string.Join("、",belongs.GetValueOrDefault(id)??[]);
                string name=row?[1]??(id=="P-998"?"彩蛋咚":id=="P-999"?"Monkey.D.Luffy":"");
                if(name.Length>0 && "=+-@".Contains(name[0]))name="'"+name;
                string verification=Ready.ContainsKey(id)?(decks.Length==0?"规则结构":"规则结构和整副构筑校验"):"未纳入正式对局";
                file.WriteLine(string.Join("\t",id,name,state,row?[2]??"",decks,description,row?[11]??"",
                    checkedBy.GetValueOrDefault(id)??"",verification));
            }
        }
        return new{total=raw.Count,ready=Ready.Count,plain=Ready.Keys.Count(id=>facts[id][9]=="1"),candidates=Candidates.Count,
            excluded=raw.Keys.Count(Excluded.ContainsKey),pending=raw.Keys.Count(id=>!Ready.ContainsKey(id) && !Candidates.ContainsKey(id) && !Excluded.ContainsKey(id)),decks=lists};
    }
}
