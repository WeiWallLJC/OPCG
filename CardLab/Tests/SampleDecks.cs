namespace CardLab;

// Fixed input order for IntegrationTests.DuelReplays and the legacy sample command.
// Keep these independent of the user's editable library and the market rotation.
internal static class SampleDecks
{
    internal static Setup Build(string name)
    {
        string opponent=name switch {
            "ace" or "newgate" or "yamato" or "rbace" or "sabo"=>"shanks",
            "shanks" or "baji"=>"ace",
            "mihawk"=>"luffy", "luffy"=>"mihawk",
            "st01" or "st05"=>"st02", "st02"=>"st01",
            "st03"=>"st04", "st04"=>"st03",
            "st06"=>"st07", "st07"=>"st06",
            "st08"=>"st09", "st09"=>"st08",
            _=>throw new RuleException("sample","未知示例牌组")};
        return CardLibrary.Current.Value.Build(Fixture(name),Fixture(opponent));
    }

    // The leader is 001. Each digit counts copies of the next numbered card.
    static Deck Starter(string set,string counts)=>LocalCatalog.ParseDeck(
        counts.Select((copies,i)=>$"{copies}x{set}-{i+2:000}").Prepend($"1x{set}-001"));

    static Deck Fixture(string name)=>name switch {
        "st01"=>Starter("ST01","4444444442222222"),
        "st02"=>Starter("ST02","4242444224424242"),
        "st03"=>Starter("ST03","4222424244442442"),
        "st04"=>Starter("ST04","4222442424442244"),
        "st05"=>Starter("ST05","4422242422444424"),
        "st06"=>Starter("ST06","2424442444242242"),
        "st07"=>Starter("ST07","4242424224444422"),
        "st08"=>Starter("ST08","24424444444442"),
        "st09"=>Starter("ST09","44424444244424"),
        "ace"=>LocalCatalog.ParseDeck("1xOP16-001 4xOP13-016 2xOP17-016 2xOP16-015 4xOP16-017 4xOP16-118 4xOP16-011 4xOP16-014 4xOP16-004 4xOP17-006 4xOP16-003 2xOP16-005 4xOP17-005 2xOP16-020 2xOP17-018 4xOP16-021".Split(' ')),
        "baji"=>LocalCatalog.ParseDeck("1xOP16-041 4xOP16-044 4xOP16-054 4xOP16-045 4xOP16-056 4xOP16-048 4xOP16-050 22xOP16-042 4xOP16-058".Split(' ')),
        "luffy"=>LocalCatalog.ParseDeck("1xOP13-001 4xOP13-016 2xOP14-013 4xST30-004 4xEB05-001 4xOP07-022 4xOP06-033 4xEB01-013 4xOP14-031 2xEB01-012 4xOP12-023 4xST32-002 4xOP13-031 3xOP01-055 3xOP13-040".Split(' ')),
        "mihawk"=>LocalCatalog.ParseDeck("1xOP14-020 4xOP07-022 4xOP12-034 4xST32-001 4xOP06-033 2xOP07-026 4xOP12-023 4xOP17-031 4xST32-002 4xOP13-031 4xOP17-022 2xOP01-055 2xOP06-038 4xOP14-038 2xOP08-036 2xOP14-039".Split(' ')),
        "newgate"=>LocalCatalog.ParseDeck("1xOP17-001 4xOP17-014 2xOP17-004 4xOP17-016 3xOP17-003 3xOP17-009 4xOP16-118 4xOP17-008 4xOP17-007 2xOP09-118 4xOP17-005 4xOP17-018 4xOP17-019 4xOP16-019 4xOP16-021".Split(' ')),
        "rbace"=>LocalCatalog.ParseDeck("1xOP13-002 4xOP13-016 2xOP17-016 4xST23-001 4xEB04-007 1xOP09-118 4xOP13-043 4xOP16-056 4xPRB02-008 4xOP13-054 4xOP08-047 1xOP08-043 4xOP13-042 2xOP17-017 4xST22-015 4xOP16-021".Split(' ')),
        "sabo"=>LocalCatalog.ParseDeck("1xST13-001 4xOP01-016 4xOP12-006 4xOP12-015 4xST31-001 4xST13-014 4xEB03-053 4xOP15-119 4xPRB02-018 2xOP04-016 4xOP12-018 2xST30-016 4xST13-019 4xST31-005 2xOP04-016".Split(' ')),
        "shanks"=>LocalCatalog.ParseDeck("1xOP17-020 4xOP17-021 4xOP17-032 4xST32-001 2xOP17-028 4xOP17-029 4xOP17-033 4xOP17-031 4xST32-002 4xOP17-027 2xST16-004 4xOP17-022 2xST24-004 4xOP17-036 4xOP17-037".Split(' ')),
        "yamato"=>LocalCatalog.ParseDeck("1xOP16-079 4xOP16-091 4xOP16-092 2xOP16-081 4xOP16-087 1xOP16-088 1xOP16-095 4xOP16-082 2xOP16-083 4xOP16-084 4xOP16-098 4xOP16-096 4xOP16-097 4xOP16-085 4xOP14-096 4xOP16-099".Split(' ')),
        _=>throw new RuleException("sample","未知示例牌组")};
}
