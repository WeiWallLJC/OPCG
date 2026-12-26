using System.Globalization;
using System.Text.Json.Serialization;
namespace CardLab;

public sealed record Choice(string Key,string Kind,string Label,int Source=-1,int Hand=-1,
    int Target=-1,int Amount=0,int Cost=0,int[]? Targets=null,DonRequest? Don=null,int[]? DonIds=null);
public sealed record Fact(string Type,int Seat,string Text,string? Card=null,int Source=-1,
    int Target=-1,int Amount=0,int Audience=-1,int Turn=0,int[]? DonIds=null,string? From=null,string? To=null);
public sealed record Status(int Actor,int Revision,int Turn,string Phase,int Winner,int TurnOwner,string Reason);

internal sealed class Piece(int uid,string id,int born)
{
    public int Uid {get;}=uid;
    public string Id {get;}=id;
    public int Born {get;}=born;
    public bool Rested {get;set;}
    public bool Used {get;set;}
    int legacyAttached;
    [JsonIgnore] internal DonPool? Pool {get;set;}
    public int Attached {get=>Pool?.On(Uid)??legacyAttached;set{
        if(Pool!=null)throw new InvalidOperationException("Move an individual DON instead");
        legacyAttached=value;
    }}
    public int TurnPower {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool Frozen {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool Rush {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int CombatPower {get;set;}
    public int? TurnBase {get;set;}
    public int? ThroughBase {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int ThroughPower {get;set;}
    // Subtotal of ThroughPower that ends on our next start, not their next end.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int PowerUntilStart {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool BaseUntilStart {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int NoRestThrough {get;set;}
    [JsonPropertyName("noAttackThrough"),JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int NoAttackUntilEnd {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int NoAttackUntilRivalStart {get;set;}
    [JsonIgnore] public int NoAttackThrough=>Math.Max(NoAttackUntilEnd,NoAttackUntilRivalStart);
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool NoBlock {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool AttackActive {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool BattledCharacter {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int? BlockAttackThroughCost {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int? CombatBase {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int GivenThisTurn {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool BottomAfterBattle {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool BattleBlocker {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool CombatDouble {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int UntilOwnEnd {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool Blocker {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int BlockerThrough {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int EffectShieldThrough {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int AllEffectsShieldEnd {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public string? DiscardShield {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool SavedOnce {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int RivalEffectsShieldEnd {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int GroupBattleShield {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int BattleShieldThrough {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool BattleShieldUntilStart {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool Reacted {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool DamagedOnce {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int TurnCost {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int ThroughCost {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int AttackTax {get;set;}
    [JsonPropertyName("silenced"),JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool TemporarySilence {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool AuraMuted {get;set;}
    [JsonIgnore] public bool Silenced {get=>TemporarySilence || AuraMuted;set=>TemporarySilence=value;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int SilenceThrough {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool PreventedRivalKO {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public Keyword TimedKeywords {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool Unblockable {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool CharacterRush {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public string? ExtraAttribute {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool DoubleAttack {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool KOShield {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool Banish {get;set;}
    public Piece Copy()=>(Piece)MemberwiseClone();
}
internal sealed class Side
{
    // Derived from the submitted list, never from a shuffled or partially drawn pile.
    // Share the immutable counts across steps without changing replay hashes.
    [JsonIgnore] internal IReadOnlyDictionary<string,int>? StartingDeck {get;set;}
    internal static IReadOnlyDictionary<string,int> MainDeckCounts(Deck deck)
    {
        var counts=new SortedDictionary<string,int>(StringComparer.Ordinal);
        foreach(var id in deck.Cards)counts[id]=counts.GetValueOrDefault(id)+1;
        return new System.Collections.ObjectModel.ReadOnlyDictionary<string,int>(counts);
    }
    public List<string> Draw {get;set;}=[];
    public List<string> Hand {get;set;}=[];
    public List<string> Life {get;set;}=[];
    public int[]? FaceUp {get;set;}
    public int[]? KnownLife {get;set;}
    public int[]? KnownToSelf {get;set;}
    public int[]? KnownToRival {get;set;}
    public List<string> Trash {get;set;}=[];
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int KnownBottom {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int KnownTop {get;set;}
    bool publicTop;
    // Moving, hiding or freshly revealing the top invalidates a prior private peek.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool PublicTop {get=>publicTop;set{publicTop=value;RivalTop=false;}}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool RivalTop {get;set;}
    public List<string>? PrivatelySeen {get;set;}
    [JsonIgnore] internal List<string>? SeenByRival=>PrivatelySeen==null?ShownHand:[..ShownHand??[],..PrivatelySeen];
    public List<string>? ShownHand {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool HandDeployLocked {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool NoOwnLifeToHand {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool CharacterReadyDonLocked {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int? BlockPlayFromCost {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool PaidPlayLocked {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool DeckOutPending {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int HighestEvent {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool LeaderTargetLocked {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool BlockersLocked {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public CostReduction? NextPlayDiscount {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool OnPlayLocked {get;set;}
    // Derived from the discard events of the current turn, copied on forks.
    // Keeping it out of the v1 digest preserves older recorded matches.
    [JsonIgnore] public bool HandTrashed {get;set;}
    [JsonIgnore] public bool LostLife {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool CharacterKO {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool OwnEffectDrawLocked {get;set;}
    public List<Piece> Board {get;set;}=[];
    public Piece Leader {get;set;}=null!;
    public Piece? Stage {get;set;}
    int legacyActive,legacyRested;
    public int Active {get=>Don?.Count("active")??legacyActive;set{
        if(Don!=null)throw new InvalidOperationException("Move an individual DON instead");
        legacyActive=value;
    }}
    public int Rested {get=>Don?.Count("rested")??legacyRested;set{
        if(Don!=null)throw new InvalidOperationException("Move an individual DON instead");
        legacyRested=value;
    }}
    public DonPool? Don {get;private set;}
    public void Bind(DonPool pool){Don=pool;foreach(var u in Field())u.Pool=pool;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int RestAtMain {get;set;}
    [JsonIgnore] public int DonCapacity=>Don?.Cards.Length??10;
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int TurnsTaken {get;set;}
    public int Total => Active+Rested+Leader.Attached+Board.Sum(u=>u.Attached);
    public IEnumerable<Piece> Units()=>Board.Prepend(Leader);
    public IEnumerable<Piece> Field()=>Stage==null?Units():Units().Append(Stage);
    // One-step rule queries only need zone sizes outside of the acting hand.
    // This copy cannot be used for play: it has neither hidden identities nor
    // a DON deck. Projecting a public cost never chooses a particular DON.
    internal Side ForRules(bool actor)
    {
        static Piece FieldCopy(Piece u){
            var copy=u.Copy();copy.Pool=null;copy.Attached=u.Attached;
            return copy;
        }
        var p=(Side)MemberwiseClone();
        p.StartingDeck=null;
        p.Draw=new(new string[Draw.Count]);p.Life=new(new string[Life.Count]);
        p.Hand=actor?[..Hand]:new(new string[Hand.Count]);
        p.ShownHand=null;p.PrivatelySeen=null;p.KnownToRival=null;p.KnownToSelf=null;
        p.KnownTop=p.KnownBottom=0;
        p.Don=null;p.Active=Active;p.Rested=Rested;
        if(actor){
            p.Trash=[..Trash];p.Leader=FieldCopy(Leader);
            p.Stage=Stage==null?null:FieldCopy(Stage);
            p.Board=Board.ConvertAll(FieldCopy);
        }
        return p;
    }
    public Side Copy(){
        var p=new Side{StartingDeck=StartingDeck,Draw=[..Draw],Hand=[..Hand],Life=[..Life],Trash=[..Trash],
            Board=Board.ConvertAll(u=>u.Copy()),Leader=Leader.Copy(),Stage=Stage?.Copy(),Active=Active,Rested=Rested};
        p.RestAtMain=RestAtMain;
        p.KnownBottom=KnownBottom;p.ShownHand=ShownHand?.ToList();p.HandDeployLocked=HandDeployLocked;p.NoOwnLifeToHand=NoOwnLifeToHand;p.CharacterReadyDonLocked=CharacterReadyDonLocked;p.BlockPlayFromCost=BlockPlayFromCost;p.PaidPlayLocked=PaidPlayLocked;p.DeckOutPending=DeckOutPending;p.HighestEvent=HighestEvent;p.LeaderTargetLocked=LeaderTargetLocked;p.BlockersLocked=BlockersLocked;p.FaceUp=FaceUp?.ToArray();p.KnownLife=KnownLife?.ToArray();
        p.KnownTop=KnownTop;p.TurnsTaken=TurnsTaken;
        p.PublicTop=PublicTop;p.RivalTop=RivalTop;p.PrivatelySeen=PrivatelySeen?.ToList();
        p.KnownToSelf=KnownToSelf?.ToArray();p.KnownToRival=KnownToRival?.ToArray();
        p.OwnEffectDrawLocked=OwnEffectDrawLocked;p.HandTrashed=HandTrashed;p.LostLife=LostLife;p.CharacterKO=CharacterKO;p.NextPlayDiscount=NextPlayDiscount;
        p.OnPlayLocked=OnPlayLocked;
        if(Don!=null)p.Bind(Don.Copy());
        return p;
    }
}
internal sealed record Combat(int From,int To,int Boost=0,Filter? CannotBlock=null,int[]? Shielded=null,bool? Banish=null);
internal sealed record DamageWindow(int Receiver,string Resume,Progress? Flow,int PendingDamage,bool Banish,int? DrawFor,DamageWindow? Parent);
internal sealed record Pending(int Owner,int Uid,string Id,Ability Ability,int? Rival=null);
internal sealed record LifeLook(int Viewer,int Seat);
internal sealed record LifeSort(int Seat,bool MoveToDeck,int[] Indices,bool Rival=false);
// A single selection predates grouped discard. Keep the old serialized form
// so a saved replay waiting for a life decision has the same state digest.
internal sealed record RestWindow(int Seat,int Uid,string? Source);
internal sealed record OppDecision(int Seat,Operation Op,int? Count=null,int[]? Chosen=null,Filter? Where=null,bool? CanDecline=null);
internal sealed record Progress(Pending Effect,int Index,int? Paid=null,string[]? PlayedIds=null,int[]? Chosen=null,int? RevealedHand=null,string? ReturnedId=null,int? TrashLimit=null,int? PreviousTarget=null);
internal sealed record TopLook(Pending Effect,Instruction Step,int Count,bool Ordering=false,string[]? Plays=null);
internal sealed record Removal(int Seat,int[] Targets,bool? Bounce=null,bool? Bottom=null,bool? Battle=null,int? Trade=null,
    bool? Trash=null,bool? LifeBottom=null,bool? OwnEffect=null, Removal? Next=null,bool? Ordering=null,int? Attacker=null,int? Defense=null,int[]? Ordered=null,int? CostTarget=null,int? SavingSource=null,int[]? SaveTrash=null,bool? FaceDownLife=null,Pending? AfterRemoval=null);
internal sealed class State
{
    public Side[] Sides {get;set;}=[new(),new()];
    public int Next {get;set;}=3;
    public int Turn {get;set;}
    public int Owner {get;set;}
    public int Actor {get;set;}
    public int Winner {get;set;}=-1;
    public string Reason {get;set;}="";
    public string Phase {get;set;}="mulligan";
    public Combat? Fight {get;set;}
    public Combat? Declaring {get;set;}
    public int? AttackPayment {get;set;}
    public int? EventUser {get;set;}
    public List<Pending> Queue {get;set;}=[];
    public Progress? Flow {get;set;}
    public TopLook? Look {get;set;}
    public LifeLook? LifeLook {get;set;}
    public LifeSort? LifeSort {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public RestWindow[]? RestWindows {get;set;}
    public OppDecision? OtherDecision {get;set;}
    public Removal? Loss {get;set;}
    public List<Pending>? AtEnd {get;set;}
    public int? DamageDraw {get;set;}
    public DamageWindow? Direct {get;set;}
    [JsonIgnore] public int DamagedSeat=>Direct?.Receiver??(1-Owner);
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool ZeroLifeAfterDamage {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int ExtraTurns {get;set;}
    public string Resume {get;set;}="main";
    public int Damage {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public int? DamageAttacker {get;set;}
    public bool Banish {get;set;}
    public string? RevealedToOwner {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool RevealedPublic {get;set;}
    public List<Fact> Events {get;set;}=[];
    [JsonIgnore] public ulong Random {get;set;}
    public string RandomState=>Random.ToString("X16",CultureInfo.InvariantCulture);
    public State Copy()
    {
        var s=(State)MemberwiseClone();
        s.Sides=[Sides[0].Copy(), Sides[1].Copy()];
        s.Queue=[..Queue]; s.Events=[];s.AtEnd=AtEnd?.ToList();
        return s;
    }
    // Stable, versioned simulation randomness. Never serialize into a seat view.
    public int RandomIndex(int count)
    {
        if(count<=0)throw new ArgumentOutOfRangeException(nameof(count));
        uint n=(uint)count,v;
        do{
            ulong z=Random+=0x9E3779B97F4A7C15UL;
            z=(z^(z>>30))*0xBF58476D1CE4E5B9UL;
            z=(z^(z>>27))*0x94D049BB133111EBUL;
            v=(uint)(z^(z>>31));
        }while(v<unchecked(0u-n)%n);
        return (int)(v%n);
    }
    public void Shuffle(List<string> deck)
    {
        for(int i=deck.Count-1;i>0;i--){
            int j=RandomIndex(i+1);
            (deck[i],deck[j])=(deck[j],deck[i]);
        }
    }
    public void Emit(string kind,int seat,string text,string? card=null,int source=-1,int target=-1,int amount=0,int audience=-1)
        =>Events.Add(new(kind,seat,text,card,source,target,amount,audience,Turn));
}
