namespace CardLab;

// Revealed single-card searches with player-ordered bottom placement. The SIM
// action tags omit some name exclusions, alternatives and leader conditions.
internal static class MoreSearch
{
    static Filter Traits(params string[] traits)=>new(AnyTraits:traits);
    static Filter Named(string name)=>new(Names:[name]);
    static Instruction Search(int depth,Filter where)=>new(Operation.Search,depth,Where:where);
    static Ability At(Timing timing,Instruction search,Instruction? cost=null,Filter? leader=null)
    {
        Instruction[] steps=cost is null ? [search] : [cost,search];
        return new(timing,Operation.Sequence,1,Plan:new(steps,LeaderMatches:leader));
    }
    static Ability[] Played(int depth,Filter where,Filter? leader=null)=>
        [At(Timing.Played,Search(depth,where),leader:leader)];
    static Ability[] Other(int depth,string except,params string[] traits)=>
        Played(depth,Traits(traits) with {ExcludedName=except});
    static Ability[] RestAndPay(string trait)=>
        [At(Timing.Main,Search(5,Traits(trait)),new(Operation.RestSelf,Pay:1))];
    static Ability[] RestAndDiscard(string trait)=>
        [At(Timing.Main,Search(3,Traits(trait)),new(Operation.DiscardCost,RestSource:true))];
    static Ability[] Both(Timing first,Timing second,Instruction search,Instruction? cost=null)=>
        [At(first,search,cost),At(second,search,cost)];
    // For events the printed cost is paid by playing the card. Check the
    // leader when resolving the effect, including its free trigger.
    static Ability[] MainAndTrigger(int depth,Filter where,Filter? leader=null)=>
        Both(Timing.Main,Timing.Trigger,Search(depth,where) with {LeaderMatches=leader});
    static Ability[] Song()=>MainAndTrigger(4,new(MinCost:4));

    static readonly Filter Emperors=Traits("AnimalKingdomPirates","BigMomPirates");
    static readonly Filter Germa=Traits("Germa66","GermaKingdom");
    static readonly Dictionary<string,Ability[]> Book=new(StringComparer.Ordinal)
    {
        ["EB02-008"]=Song(),
        ["EB02-017"]=Other(5,"Nami","StrawHatCrew"),
        ["EB02-020"]=Song(),
        ["EB02-031"]=Song(),
        ["EB02-040"]=Song(),
        ["EB02-050"]=Song(),
        ["EB02-058"]=Song(),
        ["EB03-060"]=MainAndTrigger(4,new(MinCost:2,MaxCost:8),Named("Nami")),
        ["EB04-002"]=Other(4,"Jewelry Bonney","Egghead","StrawHatCrew"),
        // EB04-010 is spelled Lulucia in the reviewed table and Lulusia on the SIM print.
        ["EB04-006"]=Played(7,new(Names:["Lulucia Kingdom","Lulusia Kingdom"])),
        ["EB04-037"]=Played(5,Traits("FoxyPirates"),Traits("FoxyPirates")),
        ["EB05-037"]=Played(3,Traits("AnimalKingdomPirates")),
        ["OP01-041"]=RestAndPay("LandOfWano"),
        ["OP01-090"]=[At(Timing.Main,Search(5,new(AnyTraits:["BaroqueWorks"],ExcludedName:"Baroque Works")))],
        ["OP02-036"]=Both(Timing.Played,Timing.Attack,
            Search(3,new(AnyTraits:["FILM"],ExcludedName:"Nami")),new(Operation.PayDon)),
        ["OP02-092"]=RestAndDiscard("ImpelDown"),
        ["OP03-003"]=Other(5,"Izo","WhitebeardPirates","FormerWhiteBeardPirates","WhitebeardPiratesSubordinates"),
        ["OP03-062"]=Other(5,"Kokoro","WaterSeven"),
        ["OP03-112"]=Played(4,new(AnyTraits:["BigMomPirates"],Names:["Sanji"],ExcludedName:"Charlotte Pudding")),
        ["OP04-036"]=Both(Timing.Counter,Timing.Trigger,Search(5,Traits("DonquixotePirates"))),
        ["OP04-051"]=Other(5,"Who's.Who","AnimalKingdomPirates"),
        ["OP05-015"]=Other(5,"Belo Betty","RevolutionaryArmy"),
        ["OP05-021"]=RestAndDiscard("RevolutionaryArmy"),
        ["OP05-034"]=RestAndPay("DonquixotePirates"),
        ["OP05-064"]=Other(5,"Killer","KidPirates"),
        ["OP05-069"]=[At(Timing.Attack,Search(5,Traits("HeartPirates")) with {BehindDon=true})],
        ["OP06-025"]=Other(4,"Camie","FishMan","Merfolk"),
        ["OP06-050"]=Other(5,"Tashigi","Navy"),
        ["OP07-013"]=Played(5,new(Names:["Portgas.D.Ace"],OrEventColor:"Red"),Named("Portgas.D.Ace")),
        ["OP07-041"]=Other(5,"Gloriosa (Grandma Nyon)","KujaPirates","AmazonLily"),
        ["OP07-077"]=MainAndTrigger(5,Emperors,Emperors),
        ["OP08-015"]=Played(4,new(AnyTraits:["DrumKingdom"],Names:["Tony Tony.Chopper"],ExcludedName:"Dr.Kureha")),
        ["OP08-034"]=Other(5,"Wanda","MinkTribe"),
        ["OP08-080"]=Other(5,"Queen","AnimalKingdomPirates"),
        ["OP09-050"]=[At(Timing.Attack,Search(5,new(Kind:CardKind.Event,Color:"Blue")))],
        ["OP09-056"]=Other(4,"Mr.3(Galdino)","CrossGuild","FormerBaroqueWorks","BaroqueWorks"),
        ["OP09-057"]=MainAndTrigger(4,Traits("CrossGuild")),
        ["OP10-004"]=Other(5,"Vergo","PunkHazard"),
        ["OP10-051"]=[At(Timing.Attack,Search(3,new(AnyTraits:["RevolutionaryArmy"],Kind:CardKind.Character)))
            with {MinAttached=1}],
        ["OP10-063"]=Played(5,Germa,Germa),
        ["OP10-078"]=Both(Timing.Main,Timing.Counter,Search(3,new(AnyTraits:["DonquixotePirates"],
            ExcludedName:"I Do Not Forgive Those Who Laugh at My Family!!!"))),
        ["OP10-106"]=[At(Timing.KnockedOut,Search(3,Traits("Supernovas","KidPirates")),leader:Traits("Supernovas"))],
        ["OP10-111"]=Other(5,"Monkey.D.Luffy","Supernovas"),
        ["OP11-036"]=Played(5,new(AnyTraits:["Neptunian"],Names:["Shirahoshi"]),Named("Shirahoshi")),
        ["OP12-108"]=Played(5,Named("Trafalgar Law")),
        ["OP13-065"]=Other(5,"Shanks","RogerPirates","FormerRogerPirates"),
        ["OP14-042"]=Played(4,new(MinCost:2),Traits("FishMan")),
        ["OP15-040"]=Played(3,Traits("Dressrosa")),
        ["OP15-108"]=Played(3,Traits("SkyIsland")),
        ["OP16-064"]=Other(5,"Koby","Navy"),
        ["OP16-072"]=Played(5,Traits("ImpelDown")),
        ["OP17-113"]=Played(3,Traits("BigMomPirates")),
        ["OP18-095"]=MainAndTrigger(5,new(AnyTraits:["HolyKnightsOfGod"],Names:["Sleeptids"]),Traits("CelestialDragon")),
        ["ST13-013"]=Played(5,new(MaxCost:5,Names:["Sabo","Portgas.D.Ace","Monkey.D.Luffy"])),
        ["ST18-004"]=Played(5,new(Color:"Purple",AnyTraits:["StrawHatCrew"])),
        ["ST34-003"]=Played(3,Traits("BigMomPirates"))
    };

    public static string[] Ids=>[..Book.Keys];
    public static Card Define(Card c)=>Book.TryGetValue(c.Id,out var abilities)?c with {Abilities=abilities}:c;
}
