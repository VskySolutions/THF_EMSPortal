using EmsPortal.Application.Abstractions.Persistence;
using EmsPortal.Application.Common;
using EmsPortal.Domain.Entities;
using EmsPortal.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace EmsPortal.Infrastructure.Persistence.Repositories;

internal sealed class RemsApprovalTaskRepository : IRemsApprovalTaskRepository
{
    private const string PartiallyApproved = "partially_approved";

    private readonly EmsPortalDbContext _dbContext;
    private readonly MaconomyClientReader _maconomy;

    public RemsApprovalTaskRepository(EmsPortalDbContext dbContext, MaconomyClientReader maconomy)
    {
        _dbContext = dbContext;
        _maconomy = maconomy;
    }

    private IQueryable<RemsApprovalTask> Tasks => _dbContext.RemsApprovalTasks;

    public Task<RemsApprovalTask?> GetTaskByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => Tasks.Include(t => t.ChecklistItems.Where(i => !i.Deleted))
            .AsSplitQuery()
            .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public Task<RemsApprovalTask?> GetTaskWithContextAsync(Guid id, CancellationToken cancellationToken = default)
        => Tasks
            .Include(t => t.ChecklistItems.Where(i => !i.Deleted))
            .Include(t => t.Approver)
            .Include(t => t.Request).ThenInclude(r => r!.ApprovalTasks.Where(o => !o.Deleted)).ThenInclude(o => o.ChecklistItems.Where(i => !i.Deleted))
            .Include(t => t.Request).ThenInclude(r => r!.Type)
            .Include(t => t.Request).ThenInclude(r => r!.Status)
            .Include(t => t.Request).ThenInclude(r => r!.Department)
            .Include(t => t.Request).ThenInclude(r => r!.ServiceLine)
            .Include(t => t.Request).ThenInclude(r => r!.JobType)
            .Include(t => t.Request).ThenInclude(r => r!.BillingPeriod)
            .Include(t => t.Request).ThenInclude(r => r!.Contract)
            .Include(t => t.Request).ThenInclude(r => r!.Files.Where(f => !f.Deleted)).ThenInclude(f => f.Media)
            .Include(t => t.Request).ThenInclude(r => r!.PersonnelRates.Where(x => !x.Deleted)).ThenInclude(x => x.PersonnelLevel)
            .Include(t => t.Request).ThenInclude(r => r!.MarketingMethods.Where(x => !x.Deleted)).ThenInclude(x => x.MarketingMethod)
            .Include(t => t.Request).ThenInclude(r => r!.CommissionSplits.Where(x => !x.Deleted))
            .Include(t => t.Request).ThenInclude(r => r!.TaxDueDates.Where(x => !x.Deleted))
            .Include(t => t.Request).ThenInclude(r => r!.Approvers.Where(x => !x.Deleted))
            .Include(t => t.Request).ThenInclude(r => r!.Client).ThenInclude(c => c!.Person)
            .Include(t => t.Request).ThenInclude(r => r!.Client).ThenInclude(c => c!.EntityType)
            .Include(t => t.Request).ThenInclude(r => r!.Client).ThenInclude(c => c!.Industry)
            .Include(t => t.Request).ThenInclude(r => r!.Client).ThenInclude(c => c!.ReferralSource)
            .Include(t => t.Request).ThenInclude(r => r!.Client).ThenInclude(c => c!.Addresses.Where(a => !a.Deleted)).ThenInclude(a => a.Address)
            .Include(t => t.Request).ThenInclude(r => r!.Client).ThenInclude(c => c!.Addresses.Where(a => !a.Deleted)).ThenInclude(a => a.AddressType)
            .Include(t => t.Request).ThenInclude(r => r!.Client).ThenInclude(c => c!.Contacts.Where(x => !x.Deleted)).ThenInclude(x => x.Person)
            .Include(t => t.Request).ThenInclude(r => r!.Client).ThenInclude(c => c!.Contacts.Where(x => !x.Deleted)).ThenInclude(x => x.ContactRole)
            .Include(t => t.Request).ThenInclude(r => r!.Client).ThenInclude(c => c!.Relationships.Where(x => !x.Deleted)).ThenInclude(x => x.RelatedClient).ThenInclude(x => x!.Person)
            .Include(t => t.Request).ThenInclude(r => r!.Client).ThenInclude(c => c!.Relationships.Where(x => !x.Deleted)).ThenInclude(x => x.RelationType)
            .Include(t => t.Request).ThenInclude(r => r!.Client).ThenInclude(c => c!.Relationships.Where(x => !x.Deleted)).ThenInclude(x => x.FilingType)
            .Include(t => t.Request).ThenInclude(r => r!.Client).ThenInclude(c => c!.Relationships.Where(x => !x.Deleted)).ThenInclude(x => x.BillingPreference)
            .Include(t => t.Request).ThenInclude(r => r!.Client).ThenInclude(c => c!.Relationships.Where(x => !x.Deleted)).ThenInclude(x => x.RelatedStatus)
            .Include(t => t.Request).ThenInclude(r => r!.Client).ThenInclude(c => c!.Contracts.Where(x => !x.Deleted))
            .AsSplitQuery()
            .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public async Task<IReadOnlyList<RemsApprovalTask>> ListByRequestAsync(Guid remsId, CancellationToken cancellationToken = default)
        => await Tasks
            .Include(t => t.ChecklistItems.Where(i => !i.Deleted))
            .Include(t => t.Approver)
            .Where(t => t.REMSId == remsId)
            .OrderBy(t => t.RoundNumber).ThenBy(t => t.CreatedOnUtc).ThenBy(t => t.Id)
            .ToListAsync(cancellationToken);

    public async Task<int> GetNextRoundNumberAsync(Guid remsId, CancellationToken cancellationToken = default)
    {
        var max = await Tasks.IgnoreQueryFilters()
            .Where(t => t.REMSId == remsId)
            .Select(t => (int?)t.RoundNumber)
            .MaxAsync(cancellationToken);
        return (max ?? 0) + 1;
    }

    // The Approvals list: requests out for approval, declined or approved, on their current round. The whole
    // tenant's for an admin role, else those the caller is on as approver, initiator, CSE or reviewer.
    private IQueryable<RemsApprovalTask> InboxOf(Guid userId, Guid? tenantId)
    {
        const string pending = RemsRequestStatuses.PendingApproval;
        const string declined = RemsRequestStatuses.ChangesRequested;
        const string approved = RemsRequestStatuses.Approved;
        var all = Tasks;
        var current = all.Where(t =>
            !all.Any(other => other.REMSId == t.REMSId && other.RoundNumber > t.RoundNumber)
            && (t.Request!.Status!.Value == pending || t.Request!.Status!.Value == declined || t.Request!.Status!.Value == approved));
        if (tenantId is { } tenant)
        {
            return current.Where(t => t.TenantId == tenant);
        }
        return current.Where(t =>
            t.Request!.CreatedById == userId || t.Request!.OnBehalfOfUserId == userId
            || t.Request!.AdminAssignedToId == userId || t.Request!.Client!.CSEId == userId
            || all.Any(o => o.REMSId == t.REMSId && o.RoundNumber == t.RoundNumber && o.ApproverId == userId));
    }

    // One row per request, carried by the caller's own task where they hold one, else the task updated last.
    private IQueryable<RemsApprovalTask> InboxRowsOf(Guid userId, Guid? tenantId)
    {
        var tasks = InboxOf(userId, tenantId);
        return tasks.Where(t =>
            (t.ApproverId == userId
                && !tasks.Any(other => other.REMSId == t.REMSId && other.ApproverId == userId && other.Id > t.Id))
            || (!tasks.Any(other => other.REMSId == t.REMSId && other.ApproverId == userId)
                && !tasks.Any(other =>
                    other.REMSId == t.REMSId
                    && (other.UpdatedOnUtc > t.UpdatedOnUtc || (other.UpdatedOnUtc == t.UpdatedOnUtc && other.Id > t.Id)))));
    }

    public async Task<IReadOnlyList<Guid>> ListInboxCseIdsAsync(Guid approverId, Guid? tenantId, CancellationToken cancellationToken = default)
        => await InboxOf(approverId, tenantId)
            .Where(t => t.Request!.Client!.CSEId != null)
            .Select(t => t.Request!.Client!.CSEId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListInboxApproverIdsAsync(Guid approverId, Guid? tenantId, CancellationToken cancellationToken = default)
        => await InboxOf(approverId, tenantId)
            .Select(t => t.ApproverId)
            .Distinct()
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<RemsClientChoice>> ListInboxClientsAsync(Guid approverId, Guid? tenantId, CancellationToken cancellationToken = default)
    {
        var clients = await InboxOf(approverId, tenantId)
            .Select(t => new
            {
                Id = t.Request!.ClientId,
                Name = t.Request!.Client!.Person != null ? t.Request!.Client!.Person.ClientDisplayName : t.Request!.Client!.LegalName ?? string.Empty,
                Maconomy = t.Request!.Client!.MaconomyCustomerNumber,
            })
            .Distinct()
            .ToListAsync(cancellationToken);
        return _maconomy.Choices(clients.Select(c => (c.Id, c.Name, c.Maconomy)));
    }

    private IQueryable<RemsApprovalTask> InboxTasks(RemsApprovalTaskQuery query, bool withRoundStatus, bool withStatus)
    {
        var tasks = InboxRowsOf(query.ApproverId, query.MineOnly ? null : query.TenantId);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var t = query.Search.Trim();
            var maconomy = _maconomy.NumbersByName(t);
            tasks = tasks.Where(x =>
                x.Request!.RemsNumber.Contains(t)
                || (x.Request!.Client!.Person != null
                    && (x.Request!.Client!.Person.ClientDisplayName.Contains(t)
                        || x.Request!.Client!.Person.FirstName.Contains(t)
                        || x.Request!.Client!.Person.LastName.Contains(t)))
                || (x.Request!.Client!.LegalName != null && x.Request!.Client!.LegalName.Contains(t))
                || (x.Request!.Client!.MaconomyCustomerNumber != null && maconomy.Contains(x.Request!.Client!.MaconomyCustomerNumber)));
        }
        if (query.Role is { } role)
        {
            tasks = tasks.Where(t => t.ApproverRole == role);
        }
        if (query.ApproverUserId is { } approverId)
        {
            // A row is a request: the round it is on has to hold the approver's task.
            tasks = tasks.Where(t => _dbContext.RemsApprovalTasks.Any(o =>
                o.REMSId == t.REMSId && o.RoundNumber == t.RoundNumber && o.ApproverId == approverId));
        }
        // The caller's own decision: only a row carried by their task has one.
        if (withStatus && query.Status is { } status)
        {
            var me = query.ApproverId;
            tasks = tasks.Where(t => t.ApproverId == me && t.Status == status);
        }
        if (query.CseUserId is { } cseId)
        {
            tasks = tasks.Where(x => x.Request!.Client!.CSEId == cseId);
        }
        if (!string.IsNullOrWhiteSpace(query.Department))
        {
            var department = query.Department.Trim();
            tasks = tasks.Where(x => x.Request!.Department != null && x.Request!.Department.Value == department);
        }
        if (!string.IsNullOrWhiteSpace(query.RemsNumber))
        {
            var number = query.RemsNumber.Trim();
            tasks = tasks.Where(x => x.Request!.RemsNumber.Contains(number));
        }
        if (query.ClientPersonIds is { Count: > 0 } clientIds)
        {
            tasks = tasks.Where(x => clientIds.Contains(x.Request!.ClientId));
        }
        if (query.SentFromUtc is { } sentFrom)
        {
            tasks = tasks.Where(t => t.CreatedOnUtc >= sentFrom);
        }
        if (query.SentToUtc is { } sentTo)
        {
            tasks = tasks.Where(t => t.CreatedOnUtc <= sentTo);
        }
        if (query.DecidedFromUtc is { } decidedFrom)
        {
            tasks = tasks.Where(t => t.DecidedOnUtc >= decidedFrom);
        }
        if (query.DecidedToUtc is { } decidedTo)
        {
            tasks = tasks.Where(t => t.DecidedOnUtc <= decidedTo);
        }
        if (query.CreatedFromUtc is { } createdFrom)
        {
            tasks = tasks.Where(t => t.CreatedOnUtc >= createdFrom);
        }
        if (query.CreatedToUtc is { } createdTo)
        {
            tasks = tasks.Where(t => t.CreatedOnUtc <= createdTo);
        }
        if (query.UpdatedFromUtc is { } updatedFrom)
        {
            tasks = tasks.Where(t => t.UpdatedOnUtc >= updatedFrom);
        }
        if (query.UpdatedToUtc is { } updatedTo)
        {
            tasks = tasks.Where(t => t.UpdatedOnUtc <= updatedTo);
        }
        if (withRoundStatus && !string.IsNullOrWhiteSpace(query.RoundStatus))
        {
            tasks = WhereRoundStatus(tasks, query.RoundStatus);
        }
        return tasks;
    }

    // A round's outcome, from its tasks: one decline rejects it, every approval approves it, otherwise it is pending.
    private IQueryable<RemsApprovalTask> WhereRoundStatus(IQueryable<RemsApprovalTask> tasks, string value)
    {
        var all = _dbContext.RemsApprovalTasks;
        var wanted = value.Trim();
        if (wanted.Equals(PartiallyApproved, StringComparison.OrdinalIgnoreCase))
        {
            return tasks.Where(x =>
                !all.Any(o => o.REMSId == x.REMSId && o.RoundNumber == x.RoundNumber && o.Status == RemsApprovalTaskStatus.Rejected)
                && all.Any(o => o.REMSId == x.REMSId && o.RoundNumber == x.RoundNumber && o.Status != RemsApprovalTaskStatus.Approved)
                && all.Any(o => o.REMSId == x.REMSId && o.RoundNumber == x.RoundNumber && o.Status == RemsApprovalTaskStatus.Approved));
        }
        if (!Enum.TryParse<RemsApprovalRoundStatus>(wanted, true, out var roundStatus))
        {
            return tasks.Where(x => false);
        }
        return roundStatus switch
        {
            RemsApprovalRoundStatus.Rejected => tasks.Where(x =>
                all.Any(o => o.REMSId == x.REMSId && o.RoundNumber == x.RoundNumber && o.Status == RemsApprovalTaskStatus.Rejected)),
            RemsApprovalRoundStatus.Approved => tasks.Where(x =>
                !all.Any(o => o.REMSId == x.REMSId && o.RoundNumber == x.RoundNumber && o.Status != RemsApprovalTaskStatus.Approved)),
            _ => tasks.Where(x =>
                !all.Any(o => o.REMSId == x.REMSId && o.RoundNumber == x.RoundNumber && o.Status == RemsApprovalTaskStatus.Rejected)
                && all.Any(o => o.REMSId == x.REMSId && o.RoundNumber == x.RoundNumber && o.Status != RemsApprovalTaskStatus.Approved)
                && !all.Any(o => o.REMSId == x.REMSId && o.RoundNumber == x.RoundNumber && o.Status == RemsApprovalTaskStatus.Approved)),
        };
    }

    public async Task<int> CountAwaitingDecisionAsync(Guid approverId, Guid? tenantId, CancellationToken cancellationToken = default)
    {
        // Only while the request is still out for approval: a task left pending on a round that was
        // declined, or superseded, is nobody's to decide.
        const string open = RemsRequestStatuses.PendingApproval;
        const string declined = RemsRequestStatuses.ChangesRequested;
        var rows = InboxRowsOf(approverId, tenantId).Where(t => t.Request!.Status!.Value == open);
        if (tenantId is not null)
        {
            return await rows.CountAsync(cancellationToken);
        }
        var deciding = await rows
            .Where(t => t.ApproverId == approverId && t.Status == RemsApprovalTaskStatus.Pending)
            .CountAsync(cancellationToken);
        // A declined request waits on whoever raised it, and it sits on this list while it does.
        var reworking = await _dbContext.RemsRequests
            .Where(r => r.Status!.Value == declined && (r.CreatedById == approverId || r.OnBehalfOfUserId == approverId))
            .CountAsync(cancellationToken);
        return deciding + reworking;
    }

    public async Task<RemsApprovalTaskQuickCounts> CountInboxQuickFiltersAsync(RemsApprovalTaskQuery query, CancellationToken cancellationToken = default)
    {
        var forRound = InboxTasks(query, withRoundStatus: false, withStatus: true);
        var round = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var value in new[]
        {
            nameof(RemsApprovalRoundStatus.Pending), PartiallyApproved,
            nameof(RemsApprovalRoundStatus.Approved), nameof(RemsApprovalRoundStatus.Rejected),
        })
        {
            round[value] = await WhereRoundStatus(forRound, value).CountAsync(cancellationToken);
        }
        // The caller's own decisions: only the rows carried by their task hold one.
        var decision = new Dictionary<string, int>(StringComparer.Ordinal);
        var me = query.ApproverId;
        var forDecision = InboxTasks(query, withRoundStatus: true, withStatus: false).Where(t => t.ApproverId == me);
        foreach (var status in new[] { RemsApprovalTaskStatus.Pending, RemsApprovalTaskStatus.Approved })
        {
            decision[status.ToString()] = await forDecision.Where(t => t.Status == status).CountAsync(cancellationToken);
        }
        // The View pair, for a caller who reads the whole tenant: every other filter on, either side of it.
        Dictionary<string, int>? view = null;
        if (query.TenantId is not null)
        {
            view = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["all"] = await InboxTasks(query with { MineOnly = false }, withRoundStatus: true, withStatus: true).CountAsync(cancellationToken),
                ["mine"] = await InboxTasks(query with { MineOnly = true }, withRoundStatus: true, withStatus: true).CountAsync(cancellationToken),
            };
        }
        return new RemsApprovalTaskQuickCounts(round, decision, view);
    }

    public async Task<(IReadOnlyList<RemsApprovalTask> Items, int Total)> ListTasksByApproverAsync(RemsApprovalTaskQuery query, CancellationToken cancellationToken = default)
    {
        var all = _dbContext.RemsApprovalTasks;
        var tasks = InboxTasks(query, withRoundStatus: true, withStatus: true);
        var total = await tasks.CountAsync(cancellationToken);
        var actors = ActorNames.Of(_dbContext);
        var withGraph = tasks
            .Include(t => t.Request).ThenInclude(r => r!.Status)
            .Include(t => t.Request).ThenInclude(r => r!.Type)
            .Include(t => t.Request).ThenInclude(r => r!.Department)
            .Include(t => t.Request).ThenInclude(r => r!.Client).ThenInclude(c => c!.Person)
            .Include(t => t.Request).ThenInclude(r => r!.ApprovalTasks.Where(o => !o.Deleted));
        var sorts = SortMap.For(withGraph, "updatedOnUtc")
            .Add("remsNumber", t => t.Request!.RemsNumber)
            .Add("client", t => t.Request!.Client!.Person != null ? t.Request!.Client!.Person.ClientDisplayName : t.Request!.Client!.LegalName, t => t.UpdatedOnUtc)
            .Add("cse", t => actors.Where(a => a.Id == t.Request!.Client!.CSEId).Select(a => a.Name).FirstOrDefault(), t => t.UpdatedOnUtc)
            .Add("department", t => t.Request!.Department != null ? t.Request!.Department.Label : null, t => t.UpdatedOnUtc)
            .Add(
                "roundStatus",
                t => all.Any(o => o.REMSId == t.REMSId && o.RoundNumber == t.RoundNumber && o.Status == RemsApprovalTaskStatus.Rejected) ? 2
                    : !all.Any(o => o.REMSId == t.REMSId && o.RoundNumber == t.RoundNumber && o.Status != RemsApprovalTaskStatus.Approved) ? 1
                    : 0,
                t => all.Any(o => o.REMSId == t.REMSId && o.RoundNumber == t.RoundNumber && o.Status == RemsApprovalTaskStatus.Approved))
            .Add("status", t => t.Status, t => t.UpdatedOnUtc)
            .Add("approvals", t => all.Count(o => o.REMSId == t.REMSId && o.RoundNumber == t.RoundNumber && o.Status != RemsApprovalTaskStatus.Approved), t => t.UpdatedOnUtc)
            .Add("sentOnUtc", t => t.CreatedOnUtc, t => t.UpdatedOnUtc)
            .Add("decidedOnUtc", t => t.DecidedOnUtc, t => t.UpdatedOnUtc)
            .Add("createdBy", t => actors.Where(a => a.Id == t.CreatedById).Select(a => a.Name).FirstOrDefault(), t => t.UpdatedOnUtc)
            .Add("updatedBy", t => actors.Where(a => a.Id == t.UpdatedById).Select(a => a.Name).FirstOrDefault(), t => t.UpdatedOnUtc)
            .Add("createdOnUtc", t => t.CreatedOnUtc)
            .Add("updatedOnUtc", t => t.UpdatedOnUtc, t => t.CreatedOnUtc);
        if (string.Equals(query.Sort.SortBy, "client", StringComparison.OrdinalIgnoreCase)
            && await tasks.AnyAsync(t => t.Request!.Client!.MaconomyCustomerNumber != null, cancellationToken))
        {
            var keys = await tasks
                .Select(t => new ClientSortKey<DateTime>(
                    t.Id,
                    t.Request!.Client!.Person != null ? t.Request!.Client!.Person.ClientDisplayName : t.Request!.Client!.LegalName,
                    t.Request!.Client!.MaconomyCustomerNumber, t.UpdatedOnUtc))
                .ToListAsync(cancellationToken);
            var ids = _maconomy.PageByName(keys, query.Sort.Descending, query.Page, query.Limit);
            var page = await withGraph.Where(t => ids.Contains(t.Id)).ToListAsync(cancellationToken);
            return (ids.Join(page, id => id, t => t.Id, (_, t) => t).ToList(), total);
        }
        var items = await sorts.Apply(withGraph, query.Sort.SortBy, query.Sort.Descending)
            .Skip((query.Page - 1) * query.Limit)
            .Take(query.Limit)
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    public async Task<RemsApprovalDashboard> GetDashboardAsync(RemsApprovalDashboardQuery query, CancellationToken cancellationToken = default)
    {
        const string open = RemsRequestStatuses.PendingApproval;
        var me = query.UserId;
        var all = _dbContext.RemsApprovalTasks;

        // The same reading as the menu's Approvals number, so the card and the badge never disagree.
        var mine = InboxRowsOf(me, null).Where(t =>
            t.ApproverId == me && t.Status == RemsApprovalTaskStatus.Pending && t.Request!.Status!.Value == open);
        var mineCount = await mine.CountAsync(cancellationToken);
        var mineRows = await mine
            .OrderBy(t => t.CreatedOnUtc).ThenBy(t => t.Id)
            .Take(query.Limit)
            .Select(t => new
            {
                RemsId = t.REMSId,
                t.Request!.RemsNumber,
                Name = t.Request!.Client!.Person != null ? t.Request!.Client!.Person.ClientDisplayName : t.Request!.Client!.LegalName ?? string.Empty,
                Suffix = t.Request!.Client!.Person != null ? t.Request!.Client!.Person.Suffix : null,
                Maconomy = t.Request!.Client!.MaconomyCustomerNumber,
                TaskId = (Guid?)t.Id,
            })
            .ToListAsync(cancellationToken);

        var others = _dbContext.RemsRequests.Where(r => r.Status!.Value == open && !mine.Any(t => t.REMSId == r.Id));
        if (query.TenantId is { } tenant)
        {
            others = others.Where(r => r.TenantId == tenant);
        }
        else if (query.RaisedOnly)
        {
            others = others.Where(r => r.CreatedById == me || r.OnBehalfOfUserId == me);
        }
        else
        {
            others = others.Where(r => r.CreatedById == me || r.OnBehalfOfUserId == me || r.AdminAssignedToId == me || r.Client!.CSEId == me);
        }
        var othersCount = await others.CountAsync(cancellationToken);
        var otherRows = await others
            .OrderBy(r => all.Where(t => t.REMSId == r.Id).Max(t => (DateTime?)t.CreatedOnUtc)).ThenBy(r => r.RemsNumber)
            .Take(Math.Max(0, query.Limit - mineRows.Count))
            .Select(r => new
            {
                RemsId = r.Id,
                r.RemsNumber,
                Name = r.Client!.Person != null ? r.Client!.Person.ClientDisplayName : r.Client!.LegalName ?? string.Empty,
                Suffix = r.Client!.Person != null ? r.Client!.Person.Suffix : null,
                Maconomy = r.Client!.MaconomyCustomerNumber,
                TaskId = (Guid?)null,
            })
            .ToListAsync(cancellationToken);

        // The round each listed request is on, read once: a handful of tasks per request.
        var listed = mineRows.Concat(otherRows).ToList();
        var ids = listed.Select(x => x.RemsId).ToList();
        var tasks = await all
            .Where(t => ids.Contains(t.REMSId))
            .Select(t => new { t.REMSId, t.RoundNumber, t.Status, t.CreatedOnUtc })
            .ToListAsync(cancellationToken);
        var rounds = tasks
            .GroupBy(t => t.REMSId)
            .ToDictionary(g => g.Key, g => g.Where(t => t.RoundNumber == g.Max(x => x.RoundNumber)).ToList());

        var rows = listed.Select(x =>
        {
            var round = rounds.GetValueOrDefault(x.RemsId);
            return new RemsApprovalDashboardRow(
                x.RemsId, x.RemsNumber, _maconomy.Name(x.Maconomy, x.Name), x.Suffix, x.TaskId,
                round is { Count: > 0 } ? round.Min(t => t.CreatedOnUtc) : default,
                round?.Count(t => t.Status == RemsApprovalTaskStatus.Approved) ?? 0,
                round?.Count ?? 0);
        }).ToList();
        return new RemsApprovalDashboard(rows, mineCount, othersCount);
    }

    public Task<bool> IsApproverOnRequestAsync(Guid remsId, Guid userId, CancellationToken cancellationToken = default)
        => Tasks.AnyAsync(t => t.ApproverId == userId && t.REMSId == remsId, cancellationToken);

    public async Task<IReadOnlySet<Guid>> RequestsWithApproverAsync(IReadOnlyCollection<Guid> remsIds, Guid userId, CancellationToken cancellationToken = default)
    {
        var wanted = remsIds.Distinct().ToList();
        if (wanted.Count == 0)
        {
            return new HashSet<Guid>();
        }
        var found = await Tasks
            .Where(t => t.ApproverId == userId && wanted.Contains(t.REMSId))
            .Select(t => t.REMSId)
            .Distinct()
            .ToListAsync(cancellationToken);
        return found.ToHashSet();
    }

    public Task<Guid?> GetCurrentTaskIdOnRequestAsync(Guid remsId, Guid userId, CancellationToken cancellationToken = default)
        => Tasks
            .Where(t => t.ApproverId == userId && t.REMSId == remsId)
            .OrderByDescending(t => t.RoundNumber)
            .ThenByDescending(t => t.Id)
            .Select(t => (Guid?)t.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task AddTaskAsync(RemsApprovalTask task, CancellationToken cancellationToken = default)
        => await _dbContext.RemsApprovalTasks.AddAsync(task, cancellationToken);

    public void UpdateTask(RemsApprovalTask task) => _dbContext.RemsApprovalTasks.Update(task);

    public async Task AddChecklistItemAsync(RemsApprovalChecklistItem item, CancellationToken cancellationToken = default)
        => await _dbContext.RemsApprovalChecklistItems.AddAsync(item, cancellationToken);

    public void UpdateChecklistItem(RemsApprovalChecklistItem item) => _dbContext.RemsApprovalChecklistItems.Update(item);
}
