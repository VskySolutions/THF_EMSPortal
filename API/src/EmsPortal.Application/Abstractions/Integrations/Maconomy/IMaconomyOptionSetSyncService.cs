using EmsPortal.Domain.Entities;

namespace EmsPortal.Application.Abstractions.Integrations.Maconomy;

/// <summary>
/// Option lists fed from Maconomy: where a list is read from, what a sync would do, and the sync itself.
/// One service behind the list's Test and Sync now buttons and the nightly job.
/// </summary>
public interface IMaconomyOptionSetSyncService
{
    /// <summary>
    /// Saves where the list is read from and whether it is fed. Switching it on reads Maconomy with the
    /// source first and is refused unless values come back. Null when the tenant cannot see the list.
    /// </summary>
    Task<OptionSet?> SaveSourceAsync(Guid tenantId, Guid setId, MaconomyOptionSourceInput input, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads Maconomy with <paramref name="source"/> (the saved source when null) and says what a sync
    /// would do. Changes nothing. Throws <see cref="MaconomyException"/> when Maconomy gives no answer.
    /// </summary>
    Task<MaconomyOptionPreview?> PreviewAsync(Guid tenantId, Guid setId, MaconomyOptionSourceInput? source, CancellationToken cancellationToken = default);

    /// <summary>
    /// Brings the list in step with Maconomy. A failure changes no value and is recorded on the list, so
    /// this never throws for one. Null when the tenant cannot see the list.
    /// </summary>
    Task<MaconomyOptionSyncResult?> SyncAsync(Guid tenantId, Guid setId, bool scheduled, CancellationToken cancellationToken = default);
}

/// <summary>Where a list's values are read from, as an admin enters it.</summary>
public sealed record MaconomyOptionSourceInput(
    bool IsMaconomyOption,
    string? Container,
    string? ValueField,
    string? TextField,
    string? Restriction);

/// <summary>One value Maconomy returned and what a sync would do with it (<see cref="MaconomyOptionRowStatus"/>).</summary>
public sealed record MaconomyOptionPreviewRow(string Value, string Text, string Status, string? CurrentLabel);

/// <summary>
/// What Maconomy returned, and the portal values a sync would deactivate because Maconomy no longer has
/// them. <see cref="Problem"/> is why a sync would refuse the reply and change nothing; null when it would run.
/// </summary>
public sealed record MaconomyOptionPreview(
    IReadOnlyList<MaconomyOptionPreviewRow> Rows, IReadOnlyList<string> ToDeactivate, string? Problem);

/// <summary>What a sync did (<see cref="Summary"/> and each change by name), or why it changed nothing.</summary>
public sealed record MaconomyOptionSyncResult(
    Guid SetId,
    string SetName,
    bool Succeeded,
    bool Changed,
    string Summary,
    IReadOnlyList<string> Changes,
    OptionSet Set);

public static class MaconomyOptionRowStatus
{
    public const string New = "New";
    public const string Renamed = "Renamed";
    /// <summary>A portal value with the same name and no matching number: it takes Maconomy's number.</summary>
    public const string Linked = "Linked";
    public const string InStep = "InStep";
    /// <summary>In step, and hidden in the portal. A sync never switches a value back on.</summary>
    public const string Hidden = "Hidden";
}
