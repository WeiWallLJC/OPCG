namespace CardLab;

public static class CatalogTests
{
    public static void Run()
    {
        var scratch = Path.GetTempFileName();
        try { CheckLocalInput(scratch); }
        finally { File.Delete(scratch); }
    }

    private static void CheckLocalInput(string path)
    {
        static void Require(bool valid, string message)
        {
            if (!valid) throw new Exception(message);
        }
        static void Rejected(string code, Action read)
        {
            try { read(); }
            catch (RuleException error) when (error.Code == code) { return; }
            throw new Exception($"Expected {code}");
        }
        const string lead = "Z-001";
        var ids = Enumerable.Range(2, 13).Select(i => $"Z-{i:D3}").ToArray();
        var lines = new[] { "1x" + lead }.Concat(ids.Select((id, i) => (i == 12 ? "2x" : "4x") + id)).ToArray();
        File.WriteAllLines(path, lines);
        var deck = LocalCatalog.ReadDeck(path);
        Require(deck.Leader == lead && deck.Cards.Length == 50 && deck.Cards[^1] == ids[^1], "Deck parse");
        File.WriteAllLines(path, lines.SkipLast(1));
        Rejected("deck_count", () => LocalCatalog.ReadDeck(path));
        File.WriteAllLines(path, lines.Append("1xZ-001"));
        Rejected("deck_count", () => LocalCatalog.ReadDeck(path));
        File.WriteAllLines(path, lines.Append("unparsed"));
        Rejected("deck_line", () => LocalCatalog.ReadDeck(path));
        File.WriteAllText(path, "2xZ-001");
        Rejected("deck_leader", () => LocalCatalog.ReadDeck(path));

        const string meta = "\ttype=Character\tbaseCost=2\tbasePower=2000\tbaseCounter=1000\tcolor=Green\t";
        const string block = "format=3\t@action\twhen.Passive\t@step\tdo.Blocker";
        var rows = new List<string>
        {
            lead + "\ttype=Leader\tbaseCost=0\tbasePower=5000\tbaseCounter=0\tcolor=Green\tformat=old",
            "Z-015" + meta + "format=old",
            "Z-016" + meta + block + "\t@action\twhen.Trigger\t@step\tdo.DrawCards=1",
            "Z-017" + meta + block.Replace("when.Passive", "when.Passive\twhen.ZeroLife"),
            "Z-018" + meta + "baseCost=1\t" + block,
            "Z-019" + meta + "format=3\t@action",
        };
        rows.AddRange(ids.Select(id => id + meta + block));
        File.WriteAllLines(path, rows);
        var scan = LocalCatalog.Scan(path);
        Require(scan.Total == 19 && scan.KeywordCandidates == 13 && scan.Rejected == 6, "Coverage totals");
        Require(scan.ByKeyword["Blocker"] == 13 && scan.ByReason["unknown_effect"] == 3
                && scan.Samples["Blocker"].Length == 3, "Match exact keywords only");
        Rejected("catalog_unsupported", () => LocalCatalog.Build(path, deck, deck));
        var reviewed = new Card(lead, CardKind.Leader, ["Green"], Power: 5000, Life: 5);
        var setup = LocalCatalog.Build(path, deck, deck, [reviewed]);
        Require(setup.Cards.Length == 14 && setup.Cards.Count(c => c.Keywords == Keyword.Blocker) == 13,
                "Catalog includes only requested IDs");
        Rejected("catalog_mismatch", () => LocalCatalog.Build(path, deck, deck, [reviewed with { Power = 4000 }]));
        var blank = new Card("Z-016", CardKind.Character, ["Green"], Cost: 2, Power: 2000, Counter: 1000);
        Rejected("catalog_mismatch", () => LocalCatalog.Build(path, deck, deck, [reviewed, blank]));
        foreach (var id in new[] { "Z-015", "Z-016", "Z-017", "Z-018", "Z-019", "Z-999" })
        {
            var partial = new Deck(lead, [id, .. deck.Cards.Skip(1)]);
            Rejected("catalog_unsupported", () => LocalCatalog.Build(path, partial, deck, [reviewed]));
        }
        File.WriteAllLines(path, rows.Append(rows[^1]));
        Rejected("catalog_id", () => LocalCatalog.Scan(path));
    }
}
