using System.Globalization;
using System.Text.RegularExpressions;

namespace CardLab;

// An export is an index of facts, not a complete ruleset. In particular a
// missing action is ambiguous and leaders in the local export have no life.
public sealed record CatalogCoverage(
    int Total, int KeywordCandidates, int Rejected,
    Dictionary<string, int> ByKeyword, Dictionary<string, int> ByReason,
    Dictionary<string, string[]> Samples);

public static class LocalCatalog
{
    private sealed record Row(string Id, Card? Base, string? Reason, bool HasAction = false);

    private static bool IsId(string id) => Regex.IsMatch(id, @"\A[A-Z0-9]+-[0-9]{3}\z");

    // A single exact action is intentional. Matching "contains Blocker" would
    // also pick up conditional blockers, extra triggers and activated costs.
    private static Row Parse(string id, string[] fields)
    {
        Row Invalid() => new(id, null, "invalid_metadata");
        var index = Array.FindIndex(fields, s => s.StartsWith("format=", StringComparison.Ordinal));
        if (index < 5 || fields[index] is not ("format=old" or "format=3")) return Invalid();
        var meta = fields[1..index].ToLookup(s => s.Split('=', 2)[0], StringComparer.Ordinal);
        if (meta.Any(g => g.Key is not ("type" or "baseCost" or "basePower" or "baseCounter" or "tag" or "color")
                          || g.Any(s => !Regex.IsMatch(s, @"\A[a-zA-Z]+=[a-zA-Z0-9]+\z")))) return Invalid();
        string? Single(string key) => meta[key].Count() == 1 ? meta[key].First()[(key.Length + 1)..] : null;
        int Number(string key) => int.TryParse(Single(key), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : -1;
        var colors = meta["color"].Select(s => s[6..]).ToArray();
        if (!Enum.TryParse<CardKind>(Single("type"), out var kind) || kind.ToString() != Single("type")
            || !Enum.IsDefined(kind) || Number("baseCost") < 0 || Number("basePower") < 0 || Number("baseCounter") < 0
            || colors.Length == 0 || colors.Distinct().Count() != colors.Length
            || colors.Any(c => c is not ("Green" or "Red" or "Blue" or "Purple" or "Yellow" or "Black"))) return Invalid();

        var traits=meta["tag"].Select(x=>x[4..]).ToArray();
        var card = new Card(id, kind, colors, Number("baseCost"), Number("basePower"), Number("baseCounter"),
            Traits:traits.Length>0?traits:null);
        // Matched against the supplied SIM print and the official OP18 entry.
        if(id=="OP18-102" && kind==CardKind.Character && card is {Cost:0,Power:6000,Counter:1000} &&
           traits.SequenceEqual(["CP9"]))card=card with {Cost=4, Traits=["CP6"]};
        if (kind == CardKind.Leader) return new(id, card, "leader_needs_review");
        if (fields[index] == "format=old") return new(id, card, "legacy_export");
        if (kind != CardKind.Character) return new(id, card, "event_or_stage");
        var keyword = fields[(index + 1)..] switch
        {
            ["@action", "when.Passive", "@step", "do.Blocker"] => Keyword.Blocker,
            ["@action", "when.Passive", "@step", "do.Rush"] => Keyword.Rush,
            ["@action", "when.Passive", "@step", "do.DoubleAttack"] => Keyword.DoubleAttack,
            ["@action", "when.Passive", "@step", "do.Banish"] => Keyword.Banish,
            _ => Keyword.None
        };
        return keyword == Keyword.None
            ? new(id, card, "unknown_effect")
            : new(id, card with { Keywords = keyword }, null);
    }

    private static Dictionary<string, Row> Load(string tsvPath)
    {
        var rows = new Dictionary<string, Row>(StringComparer.Ordinal);
        int n = 0;
        foreach (var line in File.ReadLines(tsvPath))
        {
            ++n;
            if (string.IsNullOrWhiteSpace(line)) continue;
            var fields = line.Split('\t');
            var id = fields[0];
            if (!IsId(id) || !rows.TryAdd(id, Parse(id, fields) with { HasAction = fields.Contains("@action") }))
                throw new RuleException("catalog_id", $"卡表第 {n} 行卡号无效或重复");
        }
        if (rows.Count == 0) throw new RuleException("empty_catalog", "卡表为空");
        return rows;
    }

    public static CatalogCoverage Scan(string tsvPath)
    {
        var rows = Load(tsvPath).Values;
        var candidates = rows.Where(x => x.Reason == null).ToArray();
        string Group(Row r) => r.Reason ?? r.Base!.Keywords.ToString();
        return new(rows.Count, candidates.Length, rows.Count - candidates.Length,
            candidates.GroupBy(Group).ToDictionary(g => g.Key, g => g.Count()),
            rows.Where(x => x.Reason != null).GroupBy(Group).ToDictionary(g => g.Key, g => g.Count()),
            rows.GroupBy(Group).ToDictionary(g => g.Key, g => g.Select(x => x.Id).Order(StringComparer.Ordinal).Take(3).ToArray()));
    }

    public static Deck ReadDeck(string path,int expected=50)=>ParseDeck(File.ReadLines(path),expected);

    internal static Deck ParseDeck(IEnumerable<string> lines,int expected=50)
    {
        string? leader = null;
        var main = new List<string>(50);
        int n = 0;
        foreach (var raw in lines)
        {
            ++n;
            var line = raw.Trim();
            if (line.Length == 0) continue;
            int x = line.IndexOf('x');
            if (x is < 1 or > 2 || !IsId(line[(x + 1)..]) || line[0] == '0' ||
                !int.TryParse(line[..x], NumberStyles.None, CultureInfo.InvariantCulture, out var amount))
                throw new RuleException("deck_line", $"套牌第 {n} 行格式有误，应为 1xAB01-001");
            var id = line[(x + 1)..];
            if (leader is null)
            {
                if (amount != 1) throw new RuleException("deck_leader", "套牌首行必须是 1 张领袖");
                leader = id;
            }
            else
            {
                if (main.Count + amount > 50) throw new RuleException("deck_count", "主牌超过 50 张");
                main.AddRange(Enumerable.Repeat(id, amount));
            }
        }
        if (leader is null || main.Count != expected) throw new RuleException("deck_count", $"需 1 张领袖和 {expected} 张主牌，实际主牌 {main.Count} 张");
        return new(leader, main.ToArray());
    }

    public static Setup Build(string tsvPath, Deck left, Deck right) => Build(tsvPath, left, right, []);

    internal static Card[] Plain(string tsvPath)
    {
        string path=Path.Combine(Path.GetDirectoryName(tsvPath)!,"plain.tsv");
        var names=File.ReadLines(path).Select(x=>x.Split('\t')).ToDictionary(x=>x[0],x=>x[1]);
        var lines=File.ReadLines(tsvPath).Where(x=>names.ContainsKey(x.Split('\t',2)[0])).Order(StringComparer.Ordinal).ToArray();
        var digest=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(string.Join("\n",lines))));
        if(names.Count!=304 || lines.Length!=names.Count || digest!="BAD508322E5B94A05D52A482947E220C503288C9262547806510044588158503")
            throw new RuleException("review_changed","已核对的无效果人物资料变动");
        return lines.Select(x=>{
            var fields=x.Split('\t');
            if(fields.Contains("@action") || Parse(fields[0],fields).Base is not {Kind:CardKind.Character} card)
                throw new RuleException("review_changed","非无效果人物 "+fields[0]);
            return card with {Name=names[card.Id]};
        }).ToArray();
    }

    // Reviewed definitions are explicit and authoritative for effects only.
    // Never patch up a missing stat, silently change a cost, or infer life from color.
    public static Setup Build(string tsvPath, Deck left, Deck right, IReadOnlyCollection<Card> verified)
    {
        var rows = Load(tsvPath);
        var reviews = new Dictionary<string, Card>(StringComparer.Ordinal);
        foreach (var card in verified)
        {
            if (card is null || string.IsNullOrEmpty(card.Id) || !reviews.TryAdd(card.Id, card)
                || !rows.TryGetValue(card.Id, out var row) || row.Base is not Card b
                || card.Kind != b.Kind || card.Cost != b.Cost || card.Power != b.Power || card.Counter != b.Counter
                || card.Colors is null || !card.Colors.Order(StringComparer.Ordinal).SequenceEqual(b.Colors.Order(StringComparer.Ordinal))
                || (card.Keywords & b.Keywords) != b.Keywords
                || (row.HasAction && card.Keywords == Keyword.None && card.Abilities is not { Length: > 0 } && card.Modifiers==null && card.CopyLimit==null))
                throw new RuleException("catalog_mismatch", $"复核卡与本地卡表不一致或重复提供 {card?.Id}");
        }
        var deckPair = new[] { left, right };
        var used = new List<Card>();
        var missing = new List<string>();
        foreach (var id in deckPair.SelectMany(d => d.Cards.Prepend(d.Leader)).Distinct(StringComparer.Ordinal))
        {
            if (string.IsNullOrEmpty(id)) throw new RuleException("deck_id", "套牌含空卡号");
            if (reviews.TryGetValue(id, out var card)) used.Add(card);
            else if (rows.TryGetValue(id, out var row) && row.Reason is null) used.Add(row.Base!);
            else missing.Add($"{id} ({row?.Reason ?? "missing_id"})");
        }
        if (missing.Count > 0)
            throw new RuleException("catalog_unsupported", $"缺少复核定义，已拒绝开局。{string.Join(", ", missing)}");
        var setup = new Setup(used.ToArray(), deckPair);
        Rulebook.Validate(setup);
        return setup;
    }
}
