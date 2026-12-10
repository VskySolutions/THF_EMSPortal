using System.Text.RegularExpressions;
using EmsPortal.Application.Abstractions.Auditing;
using EmsPortal.Application.Abstractions.Integrations.Maconomy;
using EmsPortal.Application.Abstractions.OptionSets;
using EmsPortal.Application.Abstractions.Persistence;
using EmsPortal.Domain.Entities;
using Microsoft.Extensions.Logging;
using Rules = EmsPortal.Application.Integrations.Maconomy.MaconomyOptionSetSyncRules;

namespace EmsPortal.Application.Integrations.Maconomy;

/// <summary>
/// Default <see cref="IMaconomyOptionSetSyncService"/>. One filter of the list's container through the
/// tenant's connection, then <see cref="MaconomyOptionSetSyncRules"/> decides what changes. A value is
/// never deleted and never switched back on: requests point at the items, and hiding one is the admin's call.
/// </summary>
public sealed partial class MaconomyOptionSetSyncService : IMaconomyOptionSetSyncService
{
    // A reply this long may have been cut short, and a cut reply would hide values Maconomy still has.
    private const int RowsMax = 1000;
    private const int NameMaxLength = 100;
    private const int RestrictionMaxLength = 500;
    private const int ResultMaxLength = 1000;
    private const string ScheduledActor = "Maconomy nightly sync";

    private readonly IOptionSetRepository _sets;
    private readonly IMaconomyConnectionRepository _connections;
    private readonly IMaconomySessionManager _session;
    private readonly IMaconomyGateway _gateway;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IAuditTrailService _audit;
    private readonly IOptionCodeResolver _codes;
    private readonly IMaconomyNumberMaps _numbers;
    private readonly ILogger<MaconomyOptionSetSyncService> _logger;

    public MaconomyOptionSetSyncService(
        IOptionSetRepository sets,
        IMaconomyConnectionRepository connections,
        IMaconomySessionManager session,
        IMaconomyGateway gateway,
        IUnitOfWork unitOfWork,
        IAuditTrailService audit,
        IOptionCodeResolver codes,
        IMaconomyNumberMaps numbers,
        ILogger<MaconomyOptionSetSyncService> logger)
    {
        _sets = sets;
        _connections = connections;
        _session = session;
        _gateway = gateway;
        _unitOfWork = unitOfWork;
        _audit = audit;
        _codes = codes;
        _numbers = numbers;
        _logger = logger;
    }

    public async Task<OptionSet?> SaveSourceAsync(
        Guid tenantId, Guid setId, MaconomyOptionSourceInput input, CancellationToken cancellationToken = default)
    {
        var set = await _sets.GetSetWithItemsAsync(setId, tenantId, cancellationToken);
        if (set is null)
        {
            return null;
        }
        EnsureOwnSource(set, tenantId);

        if (input.IsMaconomyOption && set.IsClosed)
        {
            throw new OptionSetException(
                OptionSetErrorCodes.MaconomySource,
                $"'{set.Name}' is a list the application depends on, so its values cannot come from Maconomy.");
        }

        var source = Normalize(input, required: input.IsMaconomyOption);

        // The screen saves only after a Test that returned values; the same read is the rule here, so a
        // source Maconomy does not answer for is never switched on.
        if (input.IsMaconomyOption && (await ReadAsync(tenantId, source, cancellationToken)).Problem is { } problem)
        {
            throw new OptionSetException(OptionSetErrorCodes.MaconomySource, problem);
        }

        set.IsMaconomyOption = input.IsMaconomyOption;
        set.MaconomyContainer = source.Container;
        set.MaconomyValueField = source.ValueField;
        set.MaconomyTextField = source.TextField;
        set.MaconomyRestriction = source.Restriction;
        set.MaconomySourceTenantId = tenantId;

        await _audit.AddAsync(nameof(OptionSet), set.Id.ToString(), "OptionSetMaconomySourceChanged",
            details: $"fed={set.IsMaconomyOption}; container={source.Container}; value={source.ValueField}; text={source.TextField}; restriction={source.Restriction}",
            cancellationToken: cancellationToken);
        // The set is tracked: saving writes the changed columns without re-marking every value.
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return set;
    }

    public async Task<MaconomyOptionPreview?> PreviewAsync(
        Guid tenantId, Guid setId, MaconomyOptionSourceInput? source, CancellationToken cancellationToken = default)
    {
        var set = await _sets.GetSetWithItemsAsync(setId, tenantId, cancellationToken);
        if (set is null)
        {
            return null;
        }
        EnsureOwnSource(set, tenantId);

        var reply = await ReadAsync(tenantId, source is null ? SavedSource(set) : Normalize(source, required: true), cancellationToken);
        var plan = Rules.PlanFor(set.Items, reply.Rows);
        var rows = plan.Rows
            .Select(row => new MaconomyOptionPreviewRow(
                row.Value, row.Text, Rules.StatusOf(plan, row),
                plan.Matched.FirstOrDefault(c => ReferenceEquals(c.Row, row))?.Item.Label))
            .ToList();
        return reply.Problem is null
            ? new MaconomyOptionPreview(rows, plan.ToDeactivate.Select(i => i.Label).ToList(), null)
            : new MaconomyOptionPreview(rows, Array.Empty<string>(), reply.Problem);
    }

    public async Task<MaconomyOptionSyncResult?> SyncAsync(
        Guid tenantId, Guid setId, bool scheduled, CancellationToken cancellationToken = default)
    {
        var set = await _sets.GetSetWithItemsAsync(setId, tenantId, cancellationToken);
        if (set is null)
        {
            return null;
        }
        EnsureOwnSource(set, tenantId);
        if (!set.IsMaconomyOption)
        {
            throw new OptionSetException(OptionSetErrorCodes.MaconomySource, $"'{set.Name}' is not fetched from Maconomy.");
        }

        Reply reply;
        try
        {
            reply = await ReadAsync(tenantId, SavedSource(set), cancellationToken);
        }
        catch (Exception ex) when (ex is MaconomyException or OptionSetException)
        {
            return await FailedAsync(set, ex.Message, cancellationToken);
        }
        if (reply.Problem is not null)
        {
            return await FailedAsync(set, reply.Problem, cancellationToken);
        }

        var plan = Rules.PlanFor(set.Items, reply.Rows);
        var changes = Rules.Describe(plan);
        var summary = Rules.Summary(plan);
        await ApplyAsync(set, plan, cancellationToken);

        set.MaconomyLastSyncedOnUtc = DateTime.UtcNow;
        set.MaconomyLastSyncResult = summary;
        if (plan.HasChanges)
        {
            await _audit.AddAsync(nameof(OptionSet), set.Id.ToString(), "OptionSetSyncedFromMaconomy",
                details: string.Join("; ", changes), performedBy: scheduled ? ScheduledActor : null,
                cancellationToken: cancellationToken);
        }
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        if (plan.HasChanges)
        {
            // Labels and numbers moved: the cached code and number maps are stale from here.
            _codes.Invalidate();
            _numbers.Forget(tenantId);
            _logger.LogInformation("Option list {Key} synced from Maconomy for tenant {TenantId}: {Summary}.", set.Key, tenantId, summary);
        }
        return new MaconomyOptionSyncResult(set.Id, set.Name, true, plan.HasChanges, summary, changes, set);
    }

    private async Task ApplyAsync(OptionSet set, Rules.Plan plan, CancellationToken cancellationToken)
    {
        foreach (var change in plan.Matched)
        {
            change.Item.MaconomyNumber = change.Row.Value;
            change.Item.Label = change.Row.Text;
        }
        foreach (var item in plan.ToDeactivate)
        {
            item.IsActive = false;
        }

        var taken = new HashSet<string>(set.Items.Select(i => i.Value), StringComparer.OrdinalIgnoreCase);
        var order = set.Items.Count == 0 ? 0 : set.Items.Max(i => i.SortOrder) + 1;
        foreach (var row in plan.ToAdd)
        {
            await _sets.AddItemAsync(new OptionSetItem
            {
                Id = Guid.NewGuid(),
                OptionSetId = set.Id,
                TenantId = set.TenantId,
                Value = Rules.CodeFor(row, taken),
                Label = row.Text,
                MaconomyNumber = row.Value,
                SortOrder = order++,
                IsActive = true,
            }, cancellationToken);
        }
    }

    /// <summary>The safety stop: what went wrong is recorded on the list and no value is touched.</summary>
    private async Task<MaconomyOptionSyncResult> FailedAsync(OptionSet set, string reason, CancellationToken cancellationToken)
    {
        var summary = $"Failed: {reason}";
        set.MaconomyLastSyncedOnUtc = DateTime.UtcNow;
        set.MaconomyLastSyncResult = summary.Length <= ResultMaxLength ? summary : summary[..ResultMaxLength];
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        _logger.LogWarning("Option list {Key} was not synced from Maconomy: {Reason}", set.Key, reason);
        return new MaconomyOptionSyncResult(set.Id, set.Name, false, false, reason, Array.Empty<string>(), set);
    }

    private async Task<Reply> ReadAsync(Guid tenantId, Source source, CancellationToken cancellationToken)
    {
        var connection = await _connections.GetByTenantAsync(tenantId, cancellationToken);
        if (connection is null || !connection.IsEnabled)
        {
            throw new MaconomyException(MaconomyFailure.NotConfigured, "Maconomy is not connected for this tenant, or the connection is switched off.");
        }

        var fields = new[] { source.ValueField, source.TextField }.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var result = await _session.InvokeAsync(
            connection,
            (token, ct) => _gateway.FilterAsync(
                new MaconomyEndpoint(connection.BaseUrl, connection.InstanceCode), token, source.Container,
                new MaconomyFilterRequest(source.Restriction ?? string.Empty, fields, RowsMax), ct),
            cancellationToken);

        var rows = Rules.Clean(result.Records.Select(r => (Field(r, source.ValueField), Field(r, source.TextField))));
        if (rows.FirstOrDefault(r => r.Value.Length > Rules.NumberMaxLength) is { } tooLong)
        {
            throw new OptionSetException(
                OptionSetErrorCodes.MaconomySource,
                $"A value starting '{tooLong.Value[..20]}' is longer than {Rules.NumberMaxLength} characters. Check the value field.");
        }

        var problem = result.Records.Count >= RowsMax
            ? $"Maconomy returned {RowsMax} rows or more, which may not be all of them. Narrow the restriction."
            : rows.Count == 0
                ? "Maconomy returned no values."
                : null;
        return new Reply(rows, problem);
    }

    private static string? Field(IReadOnlyDictionary<string, string?> record, string name)
        => record.FirstOrDefault(pair => string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase)).Value;

    /// <summary>A standard list is shared by every tenant, so only the tenant whose Maconomy feeds it may touch the feed.</summary>
    private static void EnsureOwnSource(OptionSet set, Guid tenantId)
    {
        if (set.IsMaconomyOption && (set.TenantId ?? set.MaconomySourceTenantId) is { } source && source != tenantId)
        {
            throw new OptionSetException(
                OptionSetErrorCodes.MaconomySource, $"'{set.Name}' is fetched from another tenant's Maconomy.");
        }
    }

    private static Source SavedSource(OptionSet set)
        => Normalize(
            new MaconomyOptionSourceInput(true, set.MaconomyContainer, set.MaconomyValueField, set.MaconomyTextField, set.MaconomyRestriction),
            required: true);

    /// <summary>The names trimmed and lower-cased, as Maconomy spells them, and checked when the list is to be fed.</summary>
    private static Source Normalize(MaconomyOptionSourceInput input, bool required)
    {
        var container = Name(input.Container);
        var valueField = Name(input.ValueField);
        var textField = Name(input.TextField);
        var restriction = string.IsNullOrWhiteSpace(input.Restriction) ? null : input.Restriction.Trim();

        if (required && (container.Length == 0 || valueField.Length == 0 || textField.Length == 0))
        {
            throw Invalid("Enter the container, the value field and the text field.");
        }
        if (container.Length > NameMaxLength || (container.Length > 0 && !ContainerName().IsMatch(container)))
        {
            throw Invalid("The container is a single Maconomy name, such as locations or specification2.");
        }
        foreach (var field in new[] { valueField, textField })
        {
            if (field.Length > NameMaxLength || (field.Length > 0 && !FieldName().IsMatch(field)))
            {
                throw Invalid("A field is a single Maconomy field name, such as locationname or description.");
            }
        }
        if (restriction is { Length: > RestrictionMaxLength })
        {
            throw Invalid($"The restriction can be {RestrictionMaxLength} characters at most.");
        }
        return new Source(container, valueField, textField, restriction);
    }

    private static string Name(string? value) => (value ?? string.Empty).Trim().ToLowerInvariant();

    private static OptionSetException Invalid(string message) => new(OptionSetErrorCodes.MaconomySource, message);

    [GeneratedRegex("^[a-z0-9_:.-]+$")]
    private static partial Regex ContainerName();

    [GeneratedRegex("^[a-z0-9_]+$")]
    private static partial Regex FieldName();

    private sealed record Source(string Container, string ValueField, string TextField, string? Restriction);

    private sealed record Reply(IReadOnlyList<Rules.Row> Rows, string? Problem);
}
