using System.Text.Json;

namespace CardLab;

// Incoming decks contain IDs only. Always use the authoritative definitions.
internal static class Workshop
{
    static Deck Read(JsonElement msg,string name) =>
        msg.GetProperty(name).Deserialize<Deck>(Wire.Json) ?? throw new RuleException("deck","缺少牌组");
    internal static object Request(string op,JsonElement msg)
    {
        var lib=CardLibrary.Current.Value;
        if(op=="cardRules"){
            if(!msg.TryGetProperty("ids",out var ids) || ids.ValueKind!=JsonValueKind.Array || ids.GetArrayLength() is <1 or >128)
                throw new RuleException("cardRules","每次指定 1 至 128 个卡号");
            var definitions=new List<Card>(ids.GetArrayLength());
            foreach(var id in ids.EnumerateArray()){
                if(id.ValueKind!=JsonValueKind.String || !lib.Ready.TryGetValue(id.GetString()!,out var card))
                    throw new RuleException("cardRules","卡库中没有该卡号");
                definitions.Add(card);
            }
            return new{cards=definitions};
        }
        if(op=="deckSetup")return lib.Build(Read(msg,"left"),Read(msg,"right"));
        if(op=="deckCheck"){
            var issues=Rulebook.DeckIssues(Read(msg,"deck"),lib.Ready).Select(x=>x.Message).ToArray();
            return new{valid=issues.Length==0,issues};
        }
        var cards=lib.Ready.Values.OrderBy(c=>c.Id,StringComparer.Ordinal).ToDictionary(c=>c.Id,c=>new{
            c.Id,c.Name,c.Kind,c.Colors,c.Traits,c.Attribute,c.Life,c.Counter,c.Power,c.Cost,c.Keywords,c.Aliases,
            c.CopyLimit,c.DeckTrait,c.MaxDeckCost,c.MaxDeckEventCost,c.DonDeckSize,
            description=CardLibrary.Description(c)
        });
        return new{cards,excluded=CardLibrary.Excluded.Keys};
    }
}
