using System.Globalization;
using System.Text.RegularExpressions;

namespace CardLab;

// Translator for the local feature export. No fallback "vanilla" interpretation:
// every action must have a timing, every step must be consumed in order, and
// every field in a step must be accounted for. The TSV is a lossy index, so
// even successful translations are candidates, subordinate to reviewed cards.
public static class AutoCatalog
{
    // Unordered fields WITHIN one step. Unknown tokens and duplicate scalar
    // fields remain unconsumed. Repeated categories are a disjunction.
    private sealed class Fields(IEnumerable<string> tokens)
    {
        readonly List<string> values = [..tokens];
        public bool Done => values.Count == 0;
        public bool Take(string token) => values.Remove(token);
        public bool Has(string token) => values.Contains(token);
        public string? Text(string key)
        {
            int i = values.FindIndex(x => x.StartsWith(key + "=", StringComparison.Ordinal));
            if (i < 0 || values[i].Length == key.Length + 1) return null;
            var result = values[i][(key.Length + 1)..];
            values.RemoveAt(i);
            return result;
        }
        public string[]? Labels(string key)
        {
            List<string> labels = [];
            while (Text(key) is { } s) labels.Add(s);
            return labels.Count == 0 ? null : [..labels];
        }
        public int? Number(string key)
        {
            int index = values.FindIndex(x => x.StartsWith(key + "=", StringComparison.Ordinal));
            if (index < 0 || !int.TryParse(values[index].AsSpan(key.Length + 1),
                NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n) ||
                n is < -100000 or > 100000) return null;
            values.RemoveAt(index);
            return n;
        }
    }

    public static Card? Parse(string rawLine)
    {
        if (string.IsNullOrEmpty(rawLine) || rawLine.Length > 32768) return null;
        var fields = rawLine.Split('\t');
        int format = Array.FindIndex(fields, s => s is "format=3" or "format=old");
        if (format < 6 || format + 1 >= fields.Length || fields[format + 1] != "@action" ||
            !Regex.IsMatch(fields[0], @"\A[A-Z][A-Z0-9]{0,27}-[0-9]{3}\z") ||
            fields.Skip(1).Any(x => !Regex.IsMatch(x, @"\A(?:@(?:action|step)|[A-Za-z]+(?:\.[A-Za-z0-9]+)?(?:=-?[A-Za-z0-9]+)?)\z")))
            return null;
        bool old = fields[format] == "format=old";
        var meta = new Fields(fields[1..format]);
        var kind = meta.Text("type");
        if (kind is not ("Character" or "Event" or "Stage") ||
            meta.Number("baseCost") is not int cost || cost is < 0 or > 10 ||
            meta.Number("basePower") is not int power || power < 0 ||
            meta.Number("baseCounter") is not int counter || counter is < 0 or > 10000 ||
            kind != "Character" && (power != 0 || counter != 0) ||
            meta.Labels("color") is not { } colors || colors.Distinct().Count() != colors.Length ||
            colors.Any(x => x is not ("Red" or "Green" or "Blue" or "Black" or "Purple" or "Yellow"))) return null;
        Card card = new(fields[0], Enum.Parse<CardKind>(kind), colors, cost, power, counter, Traits: meta.Labels("tag"));
        if (!meta.Done) return null;
        List<Ability> abilities = [];
        for (int i = format + 1; i < fields.Length;)
        {
            if (fields[i++] != "@action") return null;
            Fields Group()
            {
                int first = i;
                while (i < fields.Length && fields[i] is not ("@action" or "@step")) i++;
                return new(fields[first..i]);
            }
            var when = Group();
            List<Fields> steps = [];
            while (i < fields.Length && fields[i] == "@step") { i++; steps.Add(Group()); }
            if (steps.Count is 0 or > 16 || steps.Any(x => x.Done)) return null;
            if (when.Take("when.Passive"))
            {
                if (steps.Count != 1 || !Passive(ref card, old, when, steps[0])) return null;
            }
            else
            {
                var ability = Translate(card, old, when, steps);
                if (ability == null || abilities.Any(a => a.When == ability.When)) return null;
                abilities.Add(ability);
            }
            if (!when.Done || steps.Any(x => !x.Done)) return null;
        }
        if (abilities.Count > 12 || card.Kind == CardKind.Event &&
            !abilities.Any(a => a.When is Timing.Counter or Timing.Main)) return null;
        if (abilities.Count > 0) card = card with { Abilities = [..abilities] };
        try
        {
            Effects.CheckCard(card);
            foreach (var a in abilities) Effects.Validate(card, a);
        }
        catch (RuleException) { return null; }
        return card;
    }

    static bool Passive(ref Card card, bool old, Fields when, Fields step)
    {
        if (card.Kind != CardKind.Character) return false;
        // Never infer an unconditional power change from PassivePowerChange:
        // e.g. the export of OP16-017 has lost its board predicate.
        var modifiers = card.Modifiers ?? new Continuous();
        if (step.Number(old ? "do.BuffSelf" : "do.PassivePowerChange") is int delta)
        {
            if (modifiers.OwnTurnPower == null && when.Take("when.YourTurn"))
                modifiers = modifiers with { OwnTurnPower = delta, MinAttached = when.Number("when.DonX"),
                    MinHand = when.Number("when.HandXOrMore") };
            else if (modifiers.EnemyTurnPower == null && when.Take("when.OpponentTurn"))
                modifiers = modifiers with { EnemyTurnPower = delta };
            else return false;
            card = card with { Modifiers = modifiers };
            return true;
        }
        if (step.Number("do.HandCostChange") is int amount)
        {
            if (card.Modifiers?.Discount != null || amount is < -10 or >= 0) return false;
            var mine = when.Number("when.CharacterPowerXOrMore");
            var enemy = when.Number("when.OppCharPowerXOrMore");
            var original = when.Number("when.OppCharBaseXOrMore");
            if (mine == null && enemy == null && original == null) return false;
            Discount discount = new(-amount, mine != null ? new(MinPower: mine) : null,
                enemy != null || original != null ? new(MinPower: enemy, MinBasePower: original) : null);
            card = card with { Modifiers = modifiers with { Discount = discount } };
            return true;
        }
        if (!when.Done) return false;
        Keyword flag = step.Take("do.Blocker") ? Keyword.Blocker :
            step.Take("do.Rush") ? Keyword.Rush : step.Take("do.RushCharacters") ? Keyword.RushCharacter :
            step.Take("do.Banish") ? Keyword.Banish : step.Take("do.DoubleAttack") ? Keyword.DoubleAttack : Keyword.None;
        if (flag == Keyword.None || card.Keywords.HasFlag(flag)) return false;
        card = card with { Keywords = card.Keywords | flag };
        return true;
    }

    static Ability? Translate(Card card, bool old, Fields when, List<Fields> steps)
    {
        Timing? timing = when.Take("when.OnPlay") ? Timing.Played :
            when.Take("when.OnAttack") ? Timing.Attack : when.Take("when.OnKO") ? Timing.KnockedOut :
            when.Take("when.EndOfTurn") ? Timing.End : when.Take("when.ActivateMain") ? Timing.Main :
            when.Take("when.Counter") ? Timing.Counter : when.Take("when.Trigger") ? Timing.Trigger :
            when.Take(old ? "when.OpponentAttack" : "when.OnOpponentAttack") ? Timing.OpponentAttack : null;
        if (timing == null || card.Kind == CardKind.Event && timing is not (Timing.Main or Timing.Counter or Timing.Trigger) ||
            timing == Timing.Counter && card.Kind != CardKind.Event ||
            timing is Timing.Attack or Timing.KnockedOut or Timing.OpponentAttack && card.Kind != CardKind.Character)
            return null;
        bool once = when.Take("when.OncePerTurn");
        if (once && (timing is not (Timing.Main or Timing.End or Timing.OpponentAttack) ||
            card.Kind == CardKind.Event)) return null;
        if (timing == Timing.Attack) when.Take("when.YourTurn");
        int don = when.Number("when.DonX") ?? 0;
        if (don is < 0 or > 10 || don != 0 &&
            (timing is not (Timing.Main or Timing.Attack) || card.Kind != CardKind.Character)) return null;
        var traits = when.Labels(old ? "when.RequiresLeaderType" : "when.LeaderCategoryRequired");
        var colors = when.Number("when.LeaderColorCountOrLess");
        var minDon = when.Number(old ? "when.DonCount" : "when.DonXOrMore");
        int cost = 0;
        List<Instruction> plan = [];
        int first = 0;
        if (old)
        {
            if (timing == Timing.Main && card.Kind != CardKind.Event) cost = when.Number("when.DonTap") ?? 0;
            if (when.Take("when.TrashSelf")) plan.Add(new(Operation.TrashSelf));
            if (when.Take("when.TrashX=1"))
                plan.Add(new(Operation.DiscardCost, Where: new(AnyTraits: when.Labels("when.TrashCategories"))));
        }
        else if (card.Kind == CardKind.Event || timing == Timing.Trigger)
        {
            // Event disposal and the printed price are already handled by the referee.
            if (!steps[0].Take("do.TrashSelf")) return null;
            if (timing != Timing.Trigger && (steps[0].Number("do.DonTap") ?? 0) != card.Cost) return null;
            if (steps[0].Done) first++;
        }
        else if (timing == Timing.Main && when.Number("when.AvailableDon") is int price)
        {
            if (price < 1 || steps[0].Number("do.DonTap") != price) return null;
            cost = price;
            if (steps[0].Done) first++;
        }
        if (!when.Done || first >= steps.Count || cost is < 0 or > 10) return null;
        if (!old && minDon == null && steps[first].Number("cost.DonXOrMore") is int threshold)
        {
            minDon = threshold;
            steps[first].Take("cost.Required");
            if (steps[first].Done && ++first == steps.Count) return null;
        }
        if (!old && steps.Count == 1 && traits == null && colors == null && minDon == null &&
            timing is Timing.Played or Timing.KnockedOut or Timing.Attack &&
            steps[0].Has("target.FriendlyOnly") && steps[0].Has("target.Leader") &&
            steps[0].Has("target.DeployedCharacter") && steps[0].Has("target.TargetCount=1") &&
            steps[0].Number("do.BuffPower") is int buff)
        {
            if (buff <= 0) return null;
            steps[0].Take("target.FriendlyOnly"); steps[0].Take("target.Leader");
            steps[0].Take("target.DeployedCharacter"); steps[0].Take("target.TargetCount=1");
            steps[0].Take("cost.NoCancel");
            return new(timing.Value, Operation.TurnBoost, buff, Aim.Ally, MinAttached: don, Optional: true);
        }
        for (int i = first; i < steps.Count; i++)
        {
            var step = steps[i];
            if (old)
            {
                if (!LegacyStep(card, step, plan, timing.Value)) return null;
                continue;
            }
            if (step.Number("do.StartTopDeck") is int count)
            {
                if (i + 2 >= steps.Count || plan.Any(e => e.Op is Operation.Search or Operation.SearchHidden)) return null;
                var find = Search(card, count, steps[++i], steps[++i]);
                if (find == null) return null;
                plan.Add(find);
                continue;
            }
            var instruction = ModernStep(card, step, i == first, timing.Value, colors);
            if (instruction == null) return null;
            plan.Add(instruction);
        }
        if (plan.Count is 0 or > 12 || timing == Timing.Main && card.Kind != CardKind.Event &&
            !once && plan[0].Op != Operation.TrashSelf) return null;
        if (plan[^1].Op is Operation.TrashSelf or Operation.DiscardCost or Operation.PayDon or Operation.Reveal) return null;
        return new(timing.Value, Operation.Sequence, 1, MinAttached: don, DonCost: cost,
            Plan: new([..plan], RequiresLeaderTrait: traits is [var trait] ? trait : null, MaxLeaderColors: colors,
                LeaderMatches: traits is { Length: > 1 } ? new(AnyTraits: traits) : null,
                MinDon: minDon, Once: timing == Timing.OpponentAttack && once ? true : null));
    }

    static Filter FilterOf(Fields s, bool inDeck = false, bool old = false)
    {
        string prefix = old ? "do." : "target.";
        bool? rested = s.Take(old ? "do.OnlyRested" : "target.RestedOnly") ? true :
            s.Take("target.ActiveOnly") ? false : null;
        CardKind? kind = s.Take(prefix + "OnlyTypes=Character") ? CardKind.Character :
            s.Take(prefix + "OnlyTypes=Event") ? CardKind.Event : s.Take(prefix + "OnlyTypes=Stage") ? CardKind.Stage : null;
        return new(Rested: rested, MinCost: s.Number(prefix + "CostOrMore"),
            MaxCost: s.Number(prefix + "CostOrLess") ?? s.Number(prefix + "OriginalCostOrLess"),
            MinPower: s.Number(prefix + "PowerXOrMore"),
            MaxBasePower: s.Number(prefix + (inDeck ? "PowerXOrLess" : "OriginalPowerXOrLess")),
            MinBasePower: s.Number(prefix + "OriginalPowerXOrMore"), Kind: kind,
            AnyTraits: s.Labels(prefix + "OnlyCategories"));
    }

    // Some local exports omit proper-name exclusions, especially on cards that
    // search their own trait (e.g. OP01-016, OP06-050). Such a search cannot be
    // safely reconstructed as a wider one. Identify only unambiguous subsets.
    static Instruction? Search(Card card, int n, Fields pick, Fields bottom)
    {
        pick.Take("cost.NoCancel");
        pick.Take("target.FriendlyOnly");
        bottom.Take("cost.NoCancel");
        if (!pick.Take("do.SendToHand") || !pick.Take("target.TargetCount=1") ||
            !pick.Take("target.TopDeckCard") || !bottom.Take("do.TopDeckToDeckBottom")) return null;
        var hidden = pick.Take("do.DrawIsHidden");
        var filter = FilterOf(pick, inDeck: true);
        if (!hidden && filter.AnyTraits == null && filter.Kind == null) return null;
        if (card.Kind != CardKind.Stage && Effects.Matches(card, null, filter, card.Power)) return null;
        return new(hidden ? Operation.SearchHidden : Operation.Search, n, Where: filter);
    }

    static Instruction? ModernStep(Card card, Fields s, bool first, Timing when, int? colors)
    {
        bool required = s.Take("cost.Required"), noCancel = s.Take("cost.NoCancel");
        if (s.Take("do.TrashCard"))
        {
            if (!required || !s.Take("target.TargetCount=1") || !s.Take("target.HandCard") ||
                !s.Take("target.FriendlyOnly")) return null;
            return new(noCancel ? Operation.Discard : Operation.DiscardCost, Where: FilterOf(s, inDeck: true));
        }
        if (when == Timing.Main && first && card.Kind != CardKind.Event && !noCancel && s.Take("do.TrashSelf"))
            return new(Operation.TrashSelf);
        if (required)
        {
            if (!first || noCancel) return null;
            if (s.Take("do.TrashSelf")) return new(Operation.TrashSelf);
            if (s.Take("do.RevealCard"))
            {
                if (!s.Take("target.HandCard") || !s.Take("target.FriendlyOnly") ||
                    s.Number("target.TargetCount") is not int n) return null;
                var match = FilterOf(s, inDeck: true);
                if (match.AnyTraits == null && match.Kind == null) return null;
                return new(Operation.Reveal, n, Where: match, Pay: s.Number("do.DonTap"));
            }
            if (s.Take("cost.ConfirmAction") && s.Number("cost.AvailableDon") is int extra &&
                s.Number("do.DonTap") == extra) return new(Operation.PayDon, extra);
            return null;
        }
        if (s.Number("do.DrawCards") is int draws) return new(Operation.Draw, draws);
        bool all = s.Take("target.AutoAllMatchingTargets");
        int count = all ? 1 : s.Number("target.TargetCount") ?? 0;
        if (count <= 0) return null;
        bool friendly = s.Take("target.FriendlyOnly");
        if (!friendly && !s.Take("target.EnemyOnly")) return null;
        bool unit = s.Take("target.DeployedCharacter"), leader = s.Take("target.Leader");
        if (friendly && leader && !unit && all)
        {
            // Without a predicate the export can be missing a named leader.
            if (colors != null && s.Number("do.SetBasePowerToOppEnd") is int power)
                return new(Operation.SetBase, Aim: Aim.Leader, Value: power);
            if (s.Number("do.BuffPowerToOppEnd") is int boost)
                return new(Operation.LeaderBonus, Aim: Aim.Leader, Value: boost);
        }
        if (!unit && !leader)
        {
            if (all) return null;
            if (friendly && count == 1 && s.Take("do.DeployCharacter"))
            {
                if (!s.Take("target.HandCard")) return null;
                var match = FilterOf(s, inDeck: true);
                if (match is not { Kind: CardKind.Character, AnyTraits: not null, MaxCost: not null } ||
                    Effects.Matches(card, null, match, card.Power)) return null;
                return new(Operation.Deploy, Where: match);
            }
            if (friendly && s.Take("do.Activate") && s.Take("target.DonAreaCard") && s.Take("target.RestedOnly"))
                return new(Operation.ReadyDon, count);
            if (!friendly && count == 1 && s.Take("do.KOCard") && s.Take("target.StageCard"))
                return new(Operation.StageKO);
            return null;
        }
        if (!unit) return null;
        if (friendly && leader && !all && count == 1 && s.Take("do.AttachRestedDon"))
            return new(Operation.AttachRested);
        Filter f = FilterOf(s);
        if (friendly)
        {
            if (!leader && s.Take("do.Activate")) return new(Operation.Ready, count, Aim.Ally, f, all);
            if (!leader && s.Take("do.GainRush")) return new(Operation.GrantRush, count, Aim.Ally, f, all);
            if (leader && when is Timing.Counter or Timing.OpponentAttack && s.Number("do.BuffCombatPower") is int boost)
            {
                // Cheap +4000 counters in this table omit required names
                // (e.g. OP11-115 leader and OP17-036 target).
                if (when == Timing.Counter && card.Cost <= 1 && boost >= 4000 && f.AnyTraits == null) return null;
                return new(Operation.CombatBoost, count, Aim.OwnField, f, all, Value: boost);
            }
            return null;
        }
        if (s.Take("do.Rest"))
        {
            if (!leader && s.Take("do.Freeze")) return new(Operation.RestFreeze, count, Aim.EnemyUnit, f, all);
            return new(Operation.Rest, count, leader ? Aim.EnemyField : Aim.EnemyUnit, f, all);
        }
        if (leader) return null;
        if (s.Take("do.KOCard")) return new(Operation.KnockOut, count, Aim.EnemyUnit, f, all);
        if (s.Take("do.Freeze")) return new(Operation.Freeze, count, Aim.EnemyUnit, f, all);
        if (s.Take("do.CantRest")) return new(Operation.NoRest, count, Aim.EnemyUnit, f, all);
        if (s.Take("do.CantAttack")) return new(Operation.NoAttack, count, Aim.EnemyUnit, f, all);
        if (s.Number("do.BuffPower") is int negative && negative < 0)
            return new(Operation.ReducePower, count, Aim.EnemyUnit, f, all, Value: -negative);
        return null;
    }

    static bool LegacyStep(Card card, Fields s, List<Instruction> plan, Timing when)
    {
        if (s.Number("do.DrawCards") is int draws)
        {
            plan.Add(new(Operation.Draw, draws));
            if (s.Take("do.TrashCards=1")) plan.Add(new(Operation.Discard));
        }
        else if (s.Number("do.ActivateDon") is int don) plan.Add(new(Operation.ReadyDon, don));
        else if (s.Take("do.HandTopDeck=1"))
        {
            if (when is not (Timing.Main or Timing.Trigger) || s.Number("do.TopDeck") is not int n) return false;
            var f = FilterOf(s, inDeck: true, old: true);
            if (f.AnyTraits == null || plan.Any(x => x.Op == Operation.Search) ||
                Effects.Matches(card, null, f, card.Power)) return false;
            plan.Add(new(Operation.Search, n, Where: f));
        }
        else if (s.Take("do.DeployCharacter"))
        {
            var f = FilterOf(s, inDeck: true, old: true);
            if (f.AnyTraits == null || f.MaxCost == null || Effects.Matches(card, null, f, card.Power)) return false;
            plan.Add(new(Operation.Deploy, Where: f));
        }
        else if (s.Number("do.RestOpponentCharacter") is int count)
            plan.Add(new(Operation.Rest, count, Aim.EnemyUnit, FilterOf(s, old: true)));
        else if (s.Number("do.KOCostOrLess") is int max)
        {
            int extra = s.Number("do.ExtraTargets") ?? 0;
            var match = FilterOf(s, old: true);
            if (match.MaxCost != null || extra < 0) return false;
            plan.Add(new(Operation.KnockOut, 1 + extra, Aim.EnemyUnit, match with { MaxCost = max }));
        }
        else if (s.Number("do.BuffOpponentCharacter") is int power)
        {
            int extra = s.Number("do.ExtraTargets") ?? 0;
            if (extra < 0 || power >= 0) return false;
            plan.Add(new(Operation.ReducePower, 1 + extra, Aim.EnemyUnit, FilterOf(s, old: true), Value: -power));
        }
        else if (when == Timing.Counter && s.Number("do.BuffCombat") is int boost)
            plan.Add(new(Operation.CombatBoost, Aim: Aim.OwnField, Value: boost));
        else return false;
        return true;
    }
}
