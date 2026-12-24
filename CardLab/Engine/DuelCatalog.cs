using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace CardLab;

// Training-only pair. This manifest identifies reviewed definitions, not card scripts.
// The simulator's raw numbers and trait tokens are checked against the exact reviewed rows.
internal static class DuelCatalog
{
    private sealed record Printing(string Id, string Name, int Copies = 4, int Life = 0);

    private static readonly Printing[] Red =
    [
        new("OP16-001", "Portgas.D.Ace", Copies: 1, Life: 5),
        new("OP16-004", "Curiel"),
        new("OP16-017", "LittleOars Jr."),
        new("OP17-016", "Rakuyo"),
        new("OP17-006", "Kingdew"),
        new("EB01-005", "Doma"),
        new("OP01-012", "Sai"),
        new("OP01-023", "Marco"),
        new("OP02-003", "Atmos"),
        new("OP02-007", "Thatch"),
        new("OP03-006", "Speed Jil", Copies: 2),
        new("OP03-007", "Namule"),
        new("OP16-016", "Ramba"),
        new("P-123", "Edward.Newgate")
    ];

    private static readonly Printing[] Green =
    [
        new("OP17-020", "Shanks", Copies: 1, Life: 5),
        new("OP17-022", "Shanks"),
        new("OP17-027", "Benn.Beckman"),
        new("OP17-028", "Bonk Punch & Monster"),
        new("OP17-029", "Hongo"),
        new("OP17-031", "Yasopp"),
        new("OP17-036", "Withdraw Now and Allow Me to Save Face"),
        new("ST16-004", "Shanks"),
        new("OP01-036", "Otsuru"),
        new("OP01-043", "Shinobu"),
        new("OP01-045", "Jean Bart"),
        new("OP01-053", "Wire"),
        new("OP02-039", "Franky"),
        new("OP02-028", "Usopp", Copies: 2)
    ];

    private const string Fingerprint = "BEC86EB8E6DFF68994E81971B87AEDC20FC2408E00159EE65427ACDB7E627D01";
    private const string OriginalData = "E0792522E9357C2A21ECD5C45BDFA51A8C048C1BE46B9C98E2768E3BE1EB32ED";

    private static readonly Printing[] OriginalOnly =
    [
        new("OP13-016","Monkey.D.Garp"), new("OP16-003","Edward.Newgate"), new("OP16-005","Thatch"),
        new("OP16-011","Vista"), new("OP16-014","Marco"), new("OP16-015","Monkey.D.Luffy"),
        new("OP16-020","If You're Coming with Me... Kiss Your Lives Goodbye!!"),new("OP16-021","Moby Dick"),
        new("OP16-118","Portgas.D.Ace"),new("OP17-005","Edward.Newgate"),
        new("OP17-018","The Power to Destroy the World"),new("OP17-021","Crone Oli"),
        new("OP17-032","Limejuice"),new("OP17-033","Lucky.Roux"),new("OP17-037","Are You That Afraid of the New Era?!!"),
        new("ST24-004","Law & Bepo"),new("ST32-001","Kin'emon"),new("ST32-002","Kouzuki Oden"),
        new("OP17-001","Edward.Newgate",1,5),new("OP17-003","Izo"),new("OP17-004","Inuarashi & Nekomamushi"),
        new("OP17-007","Kouzuki Oden"),new("OP17-008","Jozu"),new("OP17-009","Haruta"),
        new("OP17-014","Whitey Bay"),new("OP09-118","Gol.D.Roger"),new("OP16-019","Let's Show 'Em What We're Made Of!!"),
        new("OP17-019","I Don't Have Time to Chat with Snot-Nosed Brats"),
        new("OP16-041","Buggy",1,5),new("OP16-042","Prisoner of Impel Down"),new("OP16-044","Emporio.Ivankov"),
        new("OP16-045","Crocodile"),new("OP16-048","Buggy"),new("OP16-050","Miss Olive"),
        new("OP16-054","Mr.1(Daz.Bonez)"),new("OP16-056","Mr.3(Galdino)"),new("OP16-058","The Prisoners Are Rioting!!")
    ];
    public static Setup Original(string tsvPath,bool reverse)=>Pair(tsvPath,reverse?"shanks":"ace",reverse?"ace":"shanks");
    internal static Setup Pair(string tsvPath,string first,string second)
    {
        var directory=Path.Combine(Path.GetDirectoryName(tsvPath)!,"decks");
        var left=LocalCatalog.ReadDeck(Path.Combine(directory,first+".deck"));
        var right=LocalCatalog.ReadDeck(Path.Combine(directory,second+".deck"));
        return LocalCatalog.Build(tsvPath,left,right,Reviewed(tsvPath));
    }
    internal static Card[] Reviewed(string tsvPath)
    {
        var manifest=Red.Concat(Green).Concat(OriginalOnly).ToDictionary(p=>p.Id);
        var rows=File.ReadLines(tsvPath).Where(x=>manifest.ContainsKey(x.Split('\t',2)[0])).Order(StringComparer.Ordinal).ToArray();
        var digest=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n",rows))));
        if(rows.Length!=manifest.Count || digest!=OriginalData)
            throw new RuleException("review_changed","原构筑卡号或字段有变动，请核对后再开局");
        return rows.Select(row=>DuelEffects.Define(Printed(manifest[row.Split('\t',2)[0]],row))).ToArray();
    }

    private static Deck Pack(Printing[] list) =>
        new(list[0].Id, list.Skip(1).SelectMany(p => Enumerable.Repeat(p.Id, p.Copies)).ToArray());

    private static Card Printed(Printing info, string row)
    {
        var fields = row.Split('\t');
        string Field(string key) => fields.Single(s => s.StartsWith(key + "=", StringComparison.Ordinal))[(key.Length + 1)..];
        int Number(string key) => int.Parse(Field(key), CultureInfo.InvariantCulture);
        var traits = fields.Where(s => s.StartsWith("tag=", StringComparison.Ordinal)).Select(s => s[4..]).ToArray();
        // Ramba is an ally on the local printed card. The legacy export lost this distinction.
        if (info.Id == "OP16-016") traits = ["WhitebeardPiratesSubordinates"];
        return new Card(info.Id, Enum.Parse<CardKind>(Field("type")), [Field("color")],
            Number("baseCost"), Number("basePower"), Number("baseCounter"), Life: info.Life,
            Traits: traits, Name: info.Name);
    }

    public static Setup Build(string tsvPath, bool reverse)
    {
        var manifest = Red.Concat(Green).ToDictionary(p => p.Id, StringComparer.Ordinal);
        var rows = File.ReadLines(tsvPath).Where(s => manifest.ContainsKey(s.Split('\t', 2)[0]))
            .Order(StringComparer.Ordinal).ToArray();
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", rows))));
        if (rows.Length != manifest.Count || digest != Fingerprint)
            throw new RuleException("review_changed", "红绿研究卡组的原始卡表已变动，需重新核对卡片定义");
        var reviewed = rows.Select(row => DuelEffects.Define(Printed(manifest[row.Split('\t', 2)[0]], row))).ToArray();
        var red = Pack(Red);
        var green = Pack(Green);
        return LocalCatalog.Build(tsvPath, reverse ? green : red, reverse ? red : green, reviewed);
    }
}
