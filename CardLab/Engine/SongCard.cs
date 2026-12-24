namespace CardLab;

internal static class SongCard
{
    public static readonly string[] Ids=["ST16-002"];

    public static Card Define(Card c)=>c.Id=="ST16-002"
        ? c with {
            Keywords=Keyword.Blocker,
            Abilities=[new(Timing.OpponentAttack,Operation.Sequence,1,Plan:new([
                new(Operation.DiscardAny,Where:new(AnyTraits:["Song"])),
                new(Operation.CombatPerCard,Aim:Aim.OwnField,Value:1000)
            ]))]
        }
        : c;
}
