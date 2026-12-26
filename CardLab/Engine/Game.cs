using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CardLab;

public static class Wire
{
    public static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web){
        PropertyNameCaseInsensitive=false, NumberHandling=JsonNumberHandling.Strict,
        DefaultIgnoreCondition=JsonIgnoreCondition.WhenWritingNull,
        Converters={new JsonStringEnumConverter(JsonNamingPolicy.CamelCase,allowIntegerValues:false)},
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    public static string Digest<T>(T x)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(x,Json)));
    // v1–v3 did not record these derived, per-turn counters in the state.
    // Recreate the previous wire format before checking every original digest.
    static readonly JsonSerializerOptions Previous=PreviousFormat();
    static JsonSerializerOptions PreviousFormat()
    {
        var resolver=new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(info=>{
            if(info.Type==typeof(State)){
                // Earlier logs kept only the pending continuation at this position.
                var direct=info.Properties.Single(p=>p.Name=="direct");
                var continuation=info.CreateJsonPropertyInfo(typeof(Progress),"afterDirectDamage");
                continuation.Get=state=>((State)state).Direct?.Flow;
                info.Properties[info.Properties.IndexOf(direct)]=continuation;
                return;
            }
            if(info.Type!=typeof(Piece) && info.Type!=typeof(Side) && info.Type!=typeof(LifeSort))return;
            foreach(var p in info.Properties)
                if(info.Type==typeof(Piece) && p.Name is "givenThisTurn" or "battledCharacter" ||
                   info.Type==typeof(Side) && p.Name is "characterKO" or "highestEvent" ||
                   info.Type==typeof(LifeSort) && p.Name=="rival")
                    p.ShouldSerialize=(_,_)=>false;
        });
        return new(Json){TypeInfoResolver=resolver};
    }
    internal static string ReplayDigest<T>(T value,string rules)=>rules==Rulebook.Version?Digest(value):
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value,Previous)));
    internal static T Copy<T>(T x)=>JsonSerializer.Deserialize<T>(JsonSerializer.SerializeToUtf8Bytes(x,Json),Json)!;
}

public sealed record Entry(int Revision,int Seat,string Key,string Check,JsonElement? Analysis=null,int[]? DonIds=null);
public sealed record Record(string Schema,string Rules,Setup Setup,int First,int Seed,string Source,
    string Initial,Entry[] Steps);

/// A Game is a persistent cursor. Advancing never modifies a previously returned game.
public sealed partial class Game
{
    public const string ReplaySchema="cardlab.replay.v1", JournalSchema="cardlab.journal.v1";
    public const int Limit=5000;
    readonly Setup setup;
    readonly Dictionary<string,Card> cards;
    readonly State state;
    readonly Referee referee;
    readonly Game? parent;
    // A sampled search branch has its own root, even when sampled at revision 0.
    readonly int? sampledAt;
    readonly Choice? last;
    readonly JsonElement? analysis;
    readonly int first,seed;
    readonly string source;
    readonly string rules;
    readonly Lazy<Choice[]> choices;
    public int Revision {get;}
    public Status Status=>new(state.Actor,Revision,state.Turn,state.Phase,state.Winner,state.Owner,state.Reason);
    public IReadOnlyList<Choice> Actions=>choices.Value.Select(c=>c with{
        Targets=c.Targets?.ToArray(),Don=c.Don==null?null:c.Don with{Eligible=c.Don.Eligible.ToArray()}}).ToArray();
    public Game(Setup input,int first,int seed,string source="custom"):this(input,first,seed,source,Rulebook.Version){}
    Game(Setup input,int first,int seed,string source,string rules)
    {
        if(first is not (0 or 1))throw new RuleException("first","先手必须是座位 0 或 1");
        if(source is not ("demo" or "blue" or "custom" or "duel" or "reverse" or "ace" or "shanks" or "newgate" or "baji" or "mihawk" or "luffy" or "yamato" or "rbace" or "sabo" or "st01" or "st02" or "st03" or "st04" or "st05" or "st06" or "st07" or "st08" or "st09"))throw new RuleException("source","未知环境");
        this.rules=rules;
        this.first=first;this.seed=seed;this.source=source;
        setup=Wire.Copy(input);
        Rulebook.Validate(setup);
        if(rules==Rulebook.Legacy && setup.Cards.Any(Effects.Extended))throw new RuleException("version","旧规则不支持效果组合");
        cards=setup.Cards.ToDictionary(c=>c.Id);
        state=new(){Random=unchecked((ulong)seed)};
        referee=new(cards,state);
        referee.Start(setup.Decks,first,rules is Rulebook.Version or Rulebook.PhysicalDon);
        choices=new(referee.Legal);
    }
    Game(Game prev,Choice action,JsonElement? notes)
    {
        setup=prev.setup;cards=prev.cards;first=prev.first;seed=prev.seed;source=prev.source;rules=prev.rules;
        Revision=prev.Revision+1;parent=prev;sampledAt=prev.sampledAt;last=action;analysis=notes?.Clone();
        state=prev.state.Copy();
        referee=new(cards,state);referee.Apply(action);
        choices=new(referee.Legal);
    }
    public Game Step(int seat,int revision,string key,JsonElement? notes=null,int[]? donIds=null)=>
        Advance(seat,revision,key,notes,donIds,null);
    Game Advance(int seat,int revision,string key,JsonElement? notes,int[]? donIds,Choice? legacyActivation)
    {
        if(revision!=Revision)throw new RuleException("stale","操作序号过期");
        if(state.Winner>=0||seat!=state.Actor)throw new RuleException("actor","当前不能由此座位决策");
        if(Revision>=Limit)throw new RuleException("limit","达到步骤上限，本局未完成，不得标记为胜负");
        var move=legacyActivation??choices.Value.FirstOrDefault(x=>x.Key==key)??throw new RuleException("illegal","当前没有此操作");
        if(notes!=null && (notes.Value.ValueKind!=JsonValueKind.Object || notes.Value.GetRawText().Length>65536))
            throw new RuleException("analysis","决策附注应为不超过 64 Ki 字符的 JSON 对象");
        return new Game(this,Referee.Specify(move,donIds),notes);
    }
    public Game Undo(int count=1)
    {
        if(count<0||count>Revision-(sampledAt??0))throw new RuleException("range","无法回到指定步骤");
        var p=this;for(int i=0;i<count;i++)p=p.parent!;return p;
    }
    internal Game[] Path()
    {
        if(sampledAt!=null)throw new RuleException("sampled","采样分支不能导出为真实对局或复盘");
        var history=new Game[Revision+1];
        for(Game? x=this;x!=null;x=x.parent)history[x.Revision]=x;
        return history;
    }
    // Only serialized projections cross the policy boundary. Never expose the internal pool arrays.
    public JsonElement Observe(int seat)
    {
        if(seat is not (-1 or 0 or 1))throw new RuleException("seat","观察座位错误");
        return JsonSerializer.SerializeToElement(View(seat),Wire.Json);
    }
    internal object View(int seat,bool judge=false,bool includeStartingDeck=true)=>
        referee.Project(seat,Revision,judge,choices.Value,includeStartingDeck:includeStartingDeck);
    // Used only by the local protocol. Serialize once at the outer batch boundary.
    internal object Decision(bool compact)=>state.Winner>=0
        ? new{state.Actor,Revision,state.Winner,state.Turn,state.Phase,state.Reason}
        : referee.Project(state.Actor,Revision,false,choices.Value,includeCards:!compact);
    string Check()=>Revision==0?Wire.ReplayDigest(new{setup,first,seed,source,state},rules):
        Wire.ReplayDigest(new{Revision,state,last},rules);
    public Record Export()
    {
        var path=Path();
        return new(ReplaySchema,rules,Wire.Copy(setup),first,seed,source,path[0].Check(),
            path.Skip(1).Select(g=>new Entry(g.Revision-1,g.parent!.state.Actor,g.last!.Key,g.Check(),g.analysis,g.last.DonIds?.ToArray())).ToArray());
    }
    public static Game Load(Record log)
    {
        if(log is not {Schema:ReplaySchema,Rules:Rulebook.Version or Rulebook.PhysicalDon or Rulebook.Sequences or Rulebook.Legacy,Steps.Length:<=Limit} || log.Setup==null)
            throw new RuleException("version","不兼容的重放版本或长度");
        Game g=new(log.Setup,log.First,log.Seed,log.Source,log.Rules);
        if(g.Check()!=log.Initial)throw new RuleException("initial","初始状态不匹配");
        void ReadStep(Entry entry,Choice? legacyActivation=null){
            if(entry==null)throw new RuleException("entry","缺失决策");
            g=g.Advance(entry.Seat,entry.Revision,entry.Key,entry.Analysis,entry.DonIds,legacyActivation);
            if((entry.DonIds==null)!=(g.last!.DonIds==null))throw new RuleException("don","咚支付记录不完整");
            if(g.Check()!=entry.Check)throw new RuleException("diverged",$"第 {g.Revision} 步与原记录不符");
        }
        for(int i=0;i<log.Steps.Length;i++){
            var entry=log.Steps[i]??throw new RuleException("entry","缺失决策");
            if(i+1<log.Steps.Length && entry.Key?.StartsWith("activate:",StringComparison.Ordinal)==true &&
               g.choices.Value.All(m=>m.Key!=entry.Key) && g.referee.UnpaidActivationForReplay(entry.Key) is {} old){
                // Retain both original frames and checksums. The only permitted
                // transition must restore the entire state except per-step events.
                var before=g.state;
                ReadStep(entry,old);
                if(g.choices.Value is not [{Kind:"decline"} only] || only.Source!=old.Source ||
                   log.Steps[i+1]?.Key!=only.Key)throw new RuleException("illegal","原记录缺少强制取消操作");
                ReadStep(log.Steps[++i]);
                if(Wire.Digest(before.Copy())!=Wire.Digest(g.state.Copy()))
                    throw new RuleException("diverged","原记录取消后场面不一致");
            }else ReadStep(entry);
        }
        return g;
    }
    internal object Journal(string audience)
    {
        int seat=audience switch{"p0"=>0,"p1"=>1,"public" or "judge"=>-1,_=>throw new RuleException("audience","未知视角")};
        bool judge=audience=="judge";
        object Frame(Game x){
            bool include=x.last!=null && (judge || seat>=0 && x.parent!.state.Actor==seat);
            return new{view=x.View(seat,judge),
                decision=!include?null:new{x.last!.Key,x.last.Label,x.last.DonIds,seat=x.parent!.state.Actor,
                    revision=x.Revision-1,analysis=judge?x.analysis:null},
                privateState=judge?x.state:null,
                views=judge?new{p0=x.View(0,includeStartingDeck:false),p1=x.View(1,includeStartingDeck:false),@public=x.View(-1)}:null};
        }
        return new{schema=JournalSchema,rules,audience,format=setup.Format,frames=Path().Select(Frame),
            replay=judge?Export():null};
    }
    public void Audit()
    {
        for(int i=0;i<2;i++){
            var p=state.Sides[i];
            p.Don?.Audit(i,p);
            if(p.KnownBottom<0 || p.KnownBottom>p.Draw.Count || p.KnownTop<0 || p.KnownTop>p.Draw.Count ||
                p.FaceUp?.Any(n=>n<0||n>=p.Life.Count)==true || p.KnownLife?.Any(n=>n<0||n>=p.Life.Count)==true ||
                p.KnownToSelf?.Any(n=>n<0||n>=p.Life.Count)==true || p.KnownToRival?.Any(n=>n<0||n>=p.Life.Count)==true ||
                state.Look is {} look && look.Effect.Owner==i && (look.Count<1 || look.Count>p.Draw.Count) ||
                p.ShownHand?.GroupBy(x=>x).Any(g=>g.Count()>p.Hand.Count(x=>x==g.Key))==true)
                throw new InvalidOperationException($"Card knowledge invariant failed: {i} / {Revision}");
            var ids=p.Draw.Concat(p.Hand).Concat(p.Life).Concat(p.Trash).Concat(p.Board.Select(u=>u.Id)).ToList();
            if(p.Stage!=null)ids.Add(p.Stage.Id);
            if(state.DamagedSeat==i && state.RevealedToOwner!=null)ids.Add(state.RevealedToOwner);
            if(p.Board.Count>5 || p.Active<0 || p.Rested<0 || p.Total>p.DonCapacity ||
               p.Don!=null && p.DonCapacity!=(cards[p.Leader.Id].DonDeckSize??10) ||
               !ids.Order(StringComparer.Ordinal).SequenceEqual(setup.Decks[i].Cards.Order(StringComparer.Ordinal)))
                throw new InvalidOperationException($"Card or DON conservation failed: {i} / {Revision}");
        }
        if(choices.Value.DistinctBy(m=>m.Key).Count()!=choices.Value.Length || (state.Winner>=0)!=(choices.Value.Length==0))
            throw new InvalidOperationException("Legal action invariant");
    }
}
