using System.Text;
using EmsPortal.Application.Abstractions.Integrations.Maconomy;
using EmsPortal.Domain.Entities;

namespace EmsPortal.Application.Integrations.Maconomy;

/// <summary>
/// What a sync of a Maconomy-fed list does, worked out without touching Maconomy or the database:
/// matched by Maconomy number, renamed, added, and deactivated when Maconomy no longer has the value.
/// </summary>
public static class MaconomyOptionSetSyncRules
{
    // Every Maconomy dimension list carries a blank "-" / "Default" entry; it is not a value to offer.
    public const string DefaultRowValue = "-";

    public const int NumberMaxLength = 64;
    public const int LabelMaxLength = 200;

    /// <summary>A value as Maconomy holds it.</summary>
    public sealed record Row(string Value, string Text);

    /// <summary>An existing item brought in step: its number and label as they should read afterwards.</summary>
    public sealed record Change(OptionSetItem Item, Row Row, bool Renamed, bool Linked);

    public sealed record Plan(
        IReadOnlyList<Row> Rows,
        IReadOnlyList<Row> ToAdd,
        IReadOnlyList<Change> Matched,
        IReadOnlyList<OptionSetItem> ToDeactivate)
    {
        public int Renamed => Matched.Count(c => c.Renamed);
        public int Linked => Matched.Count(c => c.Linked);
        public bool HasChanges => ToAdd.Count > 0 || ToDeactivate.Count > 0 || Matched.Any(c => c.Renamed || c.Linked);
    }

    /// <summary>The usable rows of a reply: trimmed, the default entry and blanks dropped, one per value.</summary>
    public static IReadOnlyList<Row> Clean(IEnumerable<(string? Value, string? Text)> raw)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rows = new List<Row>();
        foreach (var (rawValue, rawText) in raw)
        {
            var value = (rawValue ?? string.Empty).Trim();
            if (value.Length == 0 || value == DefaultRowValue || !seen.Add(value))
            {
                continue;
            }
            var text = (rawText ?? string.Empty).Trim();
            text = text.Length == 0 ? value : text;
            rows.Add(new Row(value, text.Length <= LabelMaxLength ? text : text[..LabelMaxLength]));
        }
        return rows;
    }

    public static Plan PlanFor(ICollection<OptionSetItem> items, IReadOnlyList<Row> rows)
    {
        var byNumber = items
            .Where(i => !string.IsNullOrWhiteSpace(i.MaconomyNumber))
            .GroupBy(i => i.MaconomyNumber!.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(i => i.IsActive).First(), StringComparer.OrdinalIgnoreCase);

        var matched = new List<Change>();
        var claimed = new HashSet<Guid>();
        var unmatched = new List<Row>();
        foreach (var row in rows)
        {
            if (byNumber.TryGetValue(row.Value, out var item))
            {
                claimed.Add(item.Id);
                matched.Add(new Change(item, row, Renamed: !SameText(item.Label, row.Text), Linked: false));
            }
            else
            {
                unmatched.Add(row);
            }
        }

        // A value known here by name only, or under a number Maconomy no longer uses, is the same value:
        // it takes the number rather than being hidden beside a new twin.
        var toAdd = new List<Row>();
        foreach (var row in unmatched)
        {
            var twin = items.FirstOrDefault(i => !claimed.Contains(i.Id)
                && string.Equals(i.Label.Trim(), row.Text, StringComparison.OrdinalIgnoreCase));
            if (twin is null)
            {
                toAdd.Add(row);
                continue;
            }
            claimed.Add(twin.Id);
            matched.Add(new Change(twin, row, Renamed: !SameText(twin.Label, row.Text), Linked: true));
        }

        var toDeactivate = items.Where(i => i.IsActive && !claimed.Contains(i.Id)).OrderBy(i => i.Label).ToList();
        return new Plan(rows, toAdd, matched, toDeactivate);
    }

    public static string StatusOf(Plan plan, Row row)
    {
        var change = plan.Matched.FirstOrDefault(c => ReferenceEquals(c.Row, row));
        return change switch
        {
            null => MaconomyOptionRowStatus.New,
            { Linked: true } => MaconomyOptionRowStatus.Linked,
            { Renamed: true } => MaconomyOptionRowStatus.Renamed,
            { Item.IsActive: false } => MaconomyOptionRowStatus.Hidden,
            _ => MaconomyOptionRowStatus.InStep,
        };
    }

    public static string Summary(Plan plan)
    {
        if (!plan.HasChanges)
        {
            return "Nothing to change.";
        }
        var text = $"{plan.ToAdd.Count} added, {plan.Renamed} renamed, {plan.ToDeactivate.Count} deactivated";
        return plan.Linked > 0 ? $"{text}, {plan.Linked} matched by name" : text;
    }

    /// <summary>Each change by name, for the audit trail and the developers' email.</summary>
    public static IReadOnlyList<string> Describe(Plan plan)
    {
        var lines = new List<string>();
        lines.AddRange(plan.ToAdd.Select(r => $"Added {r.Text} ({r.Value})"));
        lines.AddRange(plan.Matched.Where(c => c.Renamed).Select(c => $"Renamed {c.Item.Label} to {c.Row.Text} ({c.Row.Value})"));
        lines.AddRange(plan.Matched.Where(c => c.Linked && !c.Renamed).Select(c => $"Matched {c.Item.Label} to number {c.Row.Value}"));
        lines.AddRange(plan.ToDeactivate.Select(i => $"Deactivated {i.Label}"));
        return lines;
    }

    /// <summary>The internal code for a new value: its text as a code ("Governmental Consulting" → "governmental_consulting"), made unique in the list.</summary>
    public static string CodeFor(Row row, ISet<string> taken)
    {
        var stem = Slug(row.Text);
        stem = stem.Length == 0 ? "maconomy" : stem.Length <= 80 ? stem : stem[..80].TrimEnd('_');
        var code = stem;
        if (taken.Contains(code))
        {
            code = $"{stem}_{Slug(row.Value)}".TrimEnd('_');
        }
        for (var n = 2; taken.Contains(code); n++)
        {
            code = $"{stem}_{n}";
        }
        taken.Add(code);
        return code;
    }

    private static string Slug(string text)
    {
        var slug = new StringBuilder();
        foreach (var c in text.Trim().ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                slug.Append(c);
            }
            else if (slug.Length > 0 && slug[^1] != '_')
            {
                slug.Append('_');
            }
        }
        return slug.ToString().Trim('_');
    }

    private static bool SameText(string label, string text) => string.Equals(label.Trim(), text, StringComparison.Ordinal);
}
