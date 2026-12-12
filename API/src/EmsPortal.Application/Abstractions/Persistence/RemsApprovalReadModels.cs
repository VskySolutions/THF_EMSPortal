using EmsPortal.Domain.Entities;
using EmsPortal.Application.Common;
using EmsPortal.Domain.Enums;

namespace EmsPortal.Application.Abstractions.Persistence;

/// <summary>
/// The Approvals list query (WO-117): search over the REMS number and client name, with optional filters.
/// <see cref="ApproverId"/>'s list, or the whole tenant's when <see cref="TenantId"/> is set.
/// </summary>
public sealed record RemsApprovalTaskQuery(
    Guid ApproverId,
    string? Search,
    RemsApproverRole? Role,
    RemsApprovalTaskStatus? Status,
    SortRequest Sort,
    int Page,
    int Limit,
    /// <summary>
    /// Where the whole ROUND stands, as the inbox badge says it: a <see cref="RemsApprovalRoundStatus"/>
    /// name, or <c>partially_approved</c> for a pending round some approvers have already signed.
    /// </summary>
    string? RoundStatus = null,
    /// <summary>The CSE named on the request.</summary>
    Guid? CseUserId = null,
    /// <summary>The clients the request is for — any of them. The Client column's dropdown.</summary>
    IReadOnlyList<Guid>? ClientPersonIds = null,
    DateTime? SentFromUtc = null,
    DateTime? SentToUtc = null,
    DateTime? DecidedFromUtc = null,
    DateTime? DecidedToUtc = null,
    DateTime? CreatedFromUtc = null,
    DateTime? CreatedToUtc = null,
    DateTime? UpdatedFromUtc = null,
    DateTime? UpdatedToUtc = null,
    /// <summary>
    /// Set for a Tenant Admin or Super Admin: the inbox is then every approver's task on the round each of
    /// the tenant's requests is on now, not the caller's own tasks.
    /// </summary>
    Guid? TenantId = null,
    /// <summary>One approver's tasks only — the Approver column's dropdown on the tenant-wide inbox.</summary>
    Guid? ApproverUserId = null,
    /// <summary>Part of the request's number ("COP-12"). The Request ID box at the top of the filters.</summary>
    string? RemsNumber = null,
    /// <summary>A REMS.Department code: the Department column's dropdown.</summary>
    string? Department = null,
    /// <summary>
    /// An admin role's "My Approvals" view: the list they would read without the role, <see cref="TenantId"/>
    /// set aside. Nothing changes for anyone else.
    /// </summary>
    bool MineOnly = false);

/// <summary>
/// How many rows each quick-filter button on Approvals would list. Each group is counted under every
/// filter but its own, so a button's number is the rows clicking it produces.
/// </summary>
public sealed record RemsApprovalTaskQuickCounts(
    IReadOnlyDictionary<string, int> RoundStatus,
    IReadOnlyDictionary<string, int> Status,
    /// <summary>The View pair, <c>all</c> and <c>mine</c>: only for a caller who reads the whole tenant.</summary>
    IReadOnlyDictionary<string, int>? View = null);


/// <summary>
/// Whose approvals the dashboard card reads: the whole tenant's when <see cref="TenantId"/> is set,
/// otherwise the caller's own, which <see cref="RaisedOnly"/> narrows to the ones they raised.
/// </summary>
public sealed record RemsApprovalDashboardQuery(Guid UserId, Guid? TenantId, bool RaisedOnly, int Limit);

/// <summary>One request out for approval. <see cref="TaskId"/> is set when the caller's own decision is the one awaited.</summary>
public sealed record RemsApprovalDashboardRow(
    Guid RemsId,
    string RemsNumber,
    string ClientName,
    string? ClientNameSuffix,
    Guid? TaskId,
    DateTime SentOnUtc,
    int ApprovedCount,
    int ApproverCount);

/// <summary>The caller's undecided tasks first, then the requests still with other approvers, with the size of each group.</summary>
public sealed record RemsApprovalDashboard(
    IReadOnlyList<RemsApprovalDashboardRow> Rows,
    int AwaitingYouCount,
    int WithOthersCount);
