using EmsPortal.Application.Abstractions.Integrations.Maconomy;
using EmsPortal.Application.Abstractions.Persistence;
using EmsPortal.Application.Abstractions.Tenancy;
using EmsPortal.Application.Abstractions.UniversalFeatures;
using EmsPortal.Application.Integrations.Maconomy.Mapping;
using EmsPortal.Domain.Entities;
using EmsPortal.Domain.Enums;
using EmsPortal.Shared.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EmsPortal.Application.Integrations.Maconomy;

public sealed class MaconomyCustomerSyncService : IMaconomyCustomerSyncService
{
    private const int FailureReasonMax = 1000;

    private readonly IClientRepository _clients;
    private readonly IRemsRequestRepository _requests;
    private readonly IUserRepository _users;
    private readonly IMaconomyConnectionRepository _connections;
    private readonly IMaconomyCustomerWriter _writer;
    private readonly IMaconomyCardWriter _cards;
    private readonly IMaconomyNumberMaps _numbers;
    private readonly IMaconomyClientDirectory _directory;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IActivityEventWriter _activity;
    private readonly IMaconomyCustomerSyncQueue _queue;
    private readonly IMaconomyJobSyncService _jobSync;
    private readonly IMaconomyPickLists _pickLists;
    private readonly IMaconomyDocumentSyncService _documents;
    private readonly ITenantContext _tenant;
    private readonly MaconomyOptions _options;
    private readonly ILogger<MaconomyCustomerSyncService> _logger;

    public MaconomyCustomerSyncService(
        IClientRepository clients,
        IRemsRequestRepository requests,
        IUserRepository users,
        IMaconomyConnectionRepository connections,
        IMaconomyCustomerWriter writer,
        IMaconomyCardWriter cards,
        IMaconomyNumberMaps numbers,
        IMaconomyClientDirectory directory,
        IUnitOfWork unitOfWork,
        IActivityEventWriter activity,
        IMaconomyCustomerSyncQueue queue,
        IMaconomyJobSyncService jobSync,
        IMaconomyPickLists pickLists,
        IMaconomyDocumentSyncService documents,
        ITenantContext tenant,
        IOptions<MaconomyOptions> options,
        ILogger<MaconomyCustomerSyncService> logger)
    {
        _clients = clients;
        _requests = requests;
        _users = users;
        _connections = connections;
        _writer = writer;
        _cards = cards;
        _numbers = numbers;
        _directory = directory;
        _unitOfWork = unitOfWork;
        _activity = activity;
        _queue = queue;
        _jobSync = jobSync;
        _pickLists = pickLists;
        _documents = documents;
        _tenant = tenant;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<Client?> RecordOnApprovalAsync(RemsRequest request, CancellationToken cancellationToken = default)
    {
        var client = request.Client ?? await _clients.GetByIdAsync(request.ClientId, cancellationToken);
        if (client is null || WhyNotPosted(request, client, requireApproved: false) is not null)
        {
            return null;
        }
        if (IsDone(client))
        {
            return null;
        }
        if (client.MaconomySyncStatus == RemsMaconomyCustomerSyncStatus.Syncing && !IsStale(client))
        {
            return null;
        }
        var enabled = await IsEnabledAsync(request.TenantId, cancellationToken);
        client.MaconomySyncStatus = enabled ? RemsMaconomyCustomerSyncStatus.Pending : RemsMaconomyCustomerSyncStatus.NotSynced;
        client.MaconomySyncError = null;
        _clients.Update(client);
        return enabled ? client : null;
    }

    public void Enqueue(Client client) => _queue.Enqueue(client.Id, client.TenantId);

    public async Task<Client?> RunAsync(Guid clientId, Guid tenantId, CancellationToken cancellationToken = default)
    {
        var client = await _clients.GetByIdUnscopedAsync(clientId, tenantId, cancellationToken);
        if (client is null)
        {
            _logger.LogWarning("Client {ClientId} for tenant {TenantId} no longer exists; nothing to post to Maconomy.", clientId, tenantId);
            return null;
        }
        if (IsDone(client))
        {
            return client;
        }
        if (client.MaconomySyncStatus == RemsMaconomyCustomerSyncStatus.Syncing && !IsStale(client))
        {
            _logger.LogInformation("Maconomy customer sync for client {ClientId} is already under way; the job leaves it alone.", clientId);
            return client;
        }
        await AttemptAsync(client, remsId: null, actorId: null, cancellationToken);
        return client;
    }

    public async Task<Client> SyncNowAsync(Guid remsId, Guid tenantId, Guid actorId, CancellationToken cancellationToken = default)
    {
        var connection = await _connections.GetByTenantAsync(tenantId, cancellationToken);
        if (connection is null || !connection.IsEnabled)
        {
            throw new MaconomyCustomerSyncException(MaconomyCustomerSyncRefusal.NotConnected, "Maconomy is not connected for this tenant.");
        }
        if (!connection.CustomerSyncEnabled)
        {
            throw new MaconomyCustomerSyncException(
                MaconomyCustomerSyncRefusal.SyncOff, "The customer sync is switched off. Start it on the Maconomy settings page, then sync again.");
        }
        var request = await _requests.GetByIdAsync(remsId, cancellationToken)
            ?? throw new MaconomyCustomerSyncException(MaconomyCustomerSyncRefusal.NotFound, "Request not found.");
        var client = await _clients.GetSyncSubjectAsync(remsId, tenantId, cancellationToken)
            ?? throw new MaconomyCustomerSyncException(MaconomyCustomerSyncRefusal.NotFound, "Request not found.");
        if (IsDone(client))
        {
            throw new MaconomyCustomerSyncException(
                MaconomyCustomerSyncRefusal.NotEligible, $"This client is already Maconomy client {client.MaconomyCustomerNumber}.");
        }
        if (WhyNotPosted(request, client, requireApproved: true) is { } reason)
        {
            throw new MaconomyCustomerSyncException(MaconomyCustomerSyncRefusal.NotEligible, reason);
        }
        if (client.MaconomySyncStatus == RemsMaconomyCustomerSyncStatus.Syncing && !IsStale(client))
        {
            throw new MaconomyCustomerSyncException(
                MaconomyCustomerSyncRefusal.Running, "An attempt is already under way. Give it a moment, then refresh.");
        }
        await AttemptAsync(client, remsId, actorId, cancellationToken);
        return client;
    }

    public async Task<bool> IsEnabledAsync(Guid tenantId, CancellationToken cancellationToken = default)
        => await _connections.GetByTenantAsync(tenantId, cancellationToken) is { IsEnabled: true, CustomerSyncEnabled: true };

    public async Task<MaconomyConnection> SetEnabledAsync(
        Guid tenantId, bool enabled, Guid actorId, CancellationToken cancellationToken = default)
    {
        var connection = await _connections.GetByTenantAsync(tenantId, cancellationToken)
            ?? throw new MaconomyCustomerSyncException(MaconomyCustomerSyncRefusal.NotConnected, "Save a Maconomy connection first.");
        if (connection.CustomerSyncEnabled != enabled)
        {
            connection.CustomerSyncEnabled = enabled;
            connection.CustomerSyncChangedOnUtc = DateTime.UtcNow;
            connection.CustomerSyncChangedById = actorId;
            _connections.Update(connection);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        return connection;
    }

    public async Task<MaconomyCustomerSyncOverview> GetOverviewAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var connection = await _connections.GetByTenantAsync(tenantId, cancellationToken);
        var counts = await _clients.CountSyncAsync(tenantId, StaleBefore(), cancellationToken);
        return new MaconomyCustomerSyncOverview(
            Connected: connection is { IsEnabled: true },
            Enabled: connection is { IsEnabled: true, CustomerSyncEnabled: true },
            connection?.CustomerSyncChangedOnUtc,
            connection?.CustomerSyncChangedById,
            counts.Synced,
            counts.Linked,
            counts.Failed + counts.Stale,
            counts.NotSynced,
            counts.Pending + counts.Syncing);
    }

    public async Task<IReadOnlyList<MaconomyUnsyncedClient>> ListUnsyncedAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var recorded = await _clients.ListUnsyncedAsync(tenantId, StaleBefore(), cancellationToken);
        var unrecorded = await _clients.ListApprovedUnrecordedAsync(tenantId, cancellationToken);
        var clients = recorded.Concat(unrecorded)
            .GroupBy(c => c.Id)
            .Select(g => g.First())
            .OrderByDescending(c => c.UpdatedOnUtc)
            .ToList();
        var rows = new List<MaconomyUnsyncedClient>(clients.Count);
        foreach (var client in clients)
        {
            rows.Add(new MaconomyUnsyncedClient(client, await SubjectRequestAsync(client, cancellationToken)));
        }
        return rows;
    }

    public bool IsStale(Client client)
        => client.MaconomySyncStatus == RemsMaconomyCustomerSyncStatus.Syncing && client.UpdatedOnUtc < StaleBefore();

    private DateTime StaleBefore() => DateTime.UtcNow.AddMinutes(-Math.Max(1, _options.CustomerSyncStaleMinutes));

    // Where the activity is logged: the client's approved Brand New Client request, else any approved one.
    private async Task<RemsRequest?> SubjectRequestAsync(Client client, CancellationToken cancellationToken)
    {
        if (!_tenant.IsResolved)
        {
            return null;
        }
        var requests = await _requests.ListByClientAsync(client.Id, cancellationToken);
        return requests.FirstOrDefault(r =>
                string.Equals(r.Type?.Value, RemsRequestTypes.BrandNewClient, StringComparison.Ordinal)
                && string.Equals(r.Status?.Value, RemsRequestStatuses.Approved, StringComparison.Ordinal))
            ?? requests.FirstOrDefault(r => string.Equals(r.Status?.Value, RemsRequestStatuses.Approved, StringComparison.Ordinal))
            ?? requests.FirstOrDefault();
    }

    private async Task AttemptAsync(Client client, Guid? remsId, Guid? actorId, CancellationToken cancellationToken)
    {
        if (!_tenant.IsResolved)
        {
            _tenant.Set(client.TenantId, string.Empty);
        }
        remsId ??= (await SubjectRequestAsync(client, cancellationToken))?.Id;
        client.MaconomySyncStatus = RemsMaconomyCustomerSyncStatus.Syncing;
        client.MaconomySyncError = null;
        _clients.Update(client);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        try
        {
            if (client.IsMaconomyClient && !client.IsMaconomyContactSyncPending)
            {
                await SucceedAsync(client, remsId, client.MaconomyCustomerNumber!, RemsMaconomyCustomerSyncStatus.Linked, actorId, cancellationToken);
                return;
            }
            var connection = await _connections.GetByTenantAsync(client.TenantId, cancellationToken);
            if (connection is null || !connection.IsEnabled)
            {
                throw new PortalRefusal("Maconomy is not connected for this tenant.");
            }
            if (client.IsMaconomyClient)
            {
                // The customer was created on an earlier attempt; only its contact persons are owed.
                await AddContactPersonsAsync(client, connection, remsId, actorId, cancellationToken);
                return;
            }
            var email = (client.PrimaryEmail ?? client.Person?.PrimaryEmail)?.Trim();
            if (string.IsNullOrEmpty(email))
            {
                throw new PortalRefusal("The client has no email address, and the duplicate check needs one.");
            }
            var name = MaconomyCustomerDataMapping.CustomerNameOf(client);
            if (name.Length == 0)
            {
                throw new PortalRefusal("The client has no name to post.");
            }
            // Clients may share an email, so a customer holding it is this client only under the same name.
            var matches = (await _writer.FindByEmailAsync(connection, email, cancellationToken))
                .Where(m => SameName(m.Name, name))
                .ToList();
            if (matches.Count > 1)
            {
                throw new PortalRefusal(
                    $"Maconomy already has {matches.Count} customers named \"{name}\" with the email {email} "
                    + $"({string.Join(", ", matches.Select(m => m.Number))}). Pick the right one in Maconomy, or link the client to it in the portal.");
            }
            if (matches.Count == 1)
            {
                await SucceedAsync(client, remsId, matches[0].Number, RemsMaconomyCustomerSyncStatus.Linked, actorId, cancellationToken);
                return;
            }
            // The card's country is a pick list holding the state codes and the countries: a place it does not
            // hold would be refused by Maconomy, record and all, so it is said here instead.
            var countries = await _pickLists.GetAsync(connection, MaconomyCustomerDataMapping.CountryList, cancellationToken);
            if (MaconomyCustomerDataMapping.UnlistedCountryOf(client, countries) is { } unlisted)
            {
                throw new PortalRefusal(
                    $"The client's mailing address names \"{unlisted}\", which Maconomy's Country list does not have. "
                    + $"Ask your Maconomy administrator to add \"{unlisted}\" to the Country list, or correct the address, then sync again.");
            }
            // The mapping says what is sent; the card writer sends it; the container is the instance's own.
            var mapped = MaconomyCustomerDataMapping.Map(
                client, email, await _numbers.GetAsync(client.TenantId, cancellationToken), countries,
                await CseMaconomyNumberAsync(client, cancellationToken)) with { Container = _options.CustomerCard.Container };
            // The contact company comes first: Maconomy hands out no number for one and refuses a customer
            // whose company it does not hold. Its number is kept at once, so a retry does not make another.
            if (string.IsNullOrWhiteSpace(client.MaconomyContactCompanyNumber))
            {
                var next = await _writer.NextContactCompanyNumberAsync(connection, cancellationToken);
                await _cards.CreateAsync(connection, MaconomyContactCompanyDataMapping.Map(mapped, next), cancellationToken);
                client.MaconomyContactCompanyNumber = next;
                _clients.Update(client);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }
            var write = MaconomyCustomerDataMapping.WithNumber(mapped, client.MaconomyContactCompanyNumber!);
            var created = MaconomyCustomerDataMapping.FromCreated((await _cards.CreateAsync(connection, write, cancellationToken)).Data, write);
            // The customer is in, under its company's number; the company's people follow.
            client.IsMaconomyContactSyncPending = true;
            await SucceedAsync(client, remsId, created.Number, RemsMaconomyCustomerSyncStatus.Synced, actorId, cancellationToken);
            await AddContactPersonsAsync(client, connection, remsId, actorId, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (MaconomyException ex)
        {
            await FailAsync(client, remsId, ex.Message, actorId, cancellationToken);
        }
        catch (PortalRefusal ex)
        {
            await FailAsync(client, remsId, ex.Message, actorId, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Maconomy customer sync for client {ClientId} failed unexpectedly.", client.Id);
            await FailAsync(client, remsId, $"The portal hit an error: {ex.Message}", actorId, cancellationToken);
        }
    }

    private static bool SameName(string? a, string? b)
        => string.Equals(Squeeze(a), Squeeze(b), StringComparison.OrdinalIgnoreCase);

    private static string Squeeze(string? text)
        => string.Join(' ', (text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    private static bool IsDone(Client client)
        => client.MaconomySyncStatus is RemsMaconomyCustomerSyncStatus.Synced or RemsMaconomyCustomerSyncStatus.Linked
            && !client.IsMaconomyContactSyncPending;

    // The client's contacts and individuals, as contact persons under the contact company made ahead of
    // the customer. A failure leaves the customer in place and the people owed: syncing again adds them.
    private async Task AddContactPersonsAsync(
        Client client, MaconomyConnection connection, Guid? remsId, Guid? actorId, CancellationToken cancellationToken)
    {
        var number = client.MaconomyCustomerNumber!;
        int added;
        try
        {
            var lists = new MaconomyContactPersonDataMapping.PickLists(
                await _pickLists.GetAsync(connection, MaconomyContactPersonDataMapping.TypeList, cancellationToken),
                await _pickLists.GetAsync(connection, MaconomyContactPersonDataMapping.FilingTypeList, cancellationToken),
                await _pickLists.GetAsync(connection, MaconomyContactPersonDataMapping.MinorList, cancellationToken),
                await _pickLists.GetAsync(connection, MaconomyContactPersonDataMapping.BillingPreferenceList, cancellationToken));
            var add = MaconomyContactPersonDataMapping.Map(client, number, lists);
            added = add.Rows.Count == 0 ? 0 : await _cards.AddTableRowsAsync(connection, add, cancellationToken);
        }
        catch (MaconomyException ex)
        {
            throw new PortalRefusal(
                $"Customer {number} is in Maconomy, but its contact persons could not be added: {ex.Message} Sync again to add them.");
        }
        client.IsMaconomyContactSyncPending = false;
        client.MaconomySyncStatus = RemsMaconomyCustomerSyncStatus.Synced;
        client.MaconomySyncError = null;
        _clients.Update(client);
        if (added > 0)
        {
            await WriteActivityAsync(
                client, remsId, ActivityEventTypes.RemsMaconomyCustomerSynced,
                $"Added {added} contact person{(added == 1 ? string.Empty : "s")} to Maconomy contact company {number}", actorId, cancellationToken);
        }
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    // The client's CSE, as the Maconomy Number on their user record; null when there is no CSE or no number.
    private async Task<string?> CseMaconomyNumberAsync(Client client, CancellationToken cancellationToken)
        => client.CSEId is { } cseId ? (await _users.GetByIdAsync(cseId, cancellationToken))?.MaconomyNumber : null;

    private async Task SucceedAsync(
        Client client, Guid? remsId, string customerNumber, RemsMaconomyCustomerSyncStatus status,
        Guid? actorId, CancellationToken cancellationToken)
    {
        if (!client.IsMaconomyClient
            && !await _clients.MaconomyNumberHeldByAnotherAsync(client.TenantId, customerNumber, client.Id, cancellationToken))
        {
            client.MaconomyCustomerNumber = customerNumber;
        }
        client.MaconomySyncStatus = status;
        client.MaconomySyncedOnUtc = DateTime.UtcNow;
        client.MaconomySyncError = null;
        _clients.Update(client);
        await WriteActivityAsync(
            client, remsId, ActivityEventTypes.RemsMaconomyCustomerSynced,
            status == RemsMaconomyCustomerSyncStatus.Linked
                ? $"Linked to Maconomy client {customerNumber}"
                : $"Created Maconomy client {customerNumber}",
            actorId, cancellationToken);
        // The engagement follows as a Maconomy job, now that there is a customer to put it under: recorded
        // with the customer, queued once both are committed.
        var pendingJob = remsId is { } subject && await _requests.GetForJobSyncAsync(subject, cancellationToken) is { } request
            ? await _jobSync.RecordPendingAsync(request, requireApproved: true, cancellationToken)
            : null;
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        if (pendingJob is not null)
        {
            _jobSync.Enqueue(pendingJob);
        }
        // The request's attachments go under the customer, now that there is one.
        if (remsId is { } withFiles)
        {
            _documents.Enqueue(withFiles, client.TenantId);
        }
        try
        {
            await _directory.ReadAsync(client.TenantId, customerNumber, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogDebug(ex, "Maconomy customer {CustomerNumber} could not be read back after the sync; the directory will pick it up later.", customerNumber);
        }
    }

    private async Task FailAsync(Client client, Guid? remsId, string reason, Guid? actorId, CancellationToken cancellationToken)
    {
        client.MaconomySyncStatus = RemsMaconomyCustomerSyncStatus.Failed;
        client.MaconomySyncError = reason.Length <= FailureReasonMax ? reason : reason[..FailureReasonMax];
        _clients.Update(client);
        await WriteActivityAsync(client, remsId, ActivityEventTypes.RemsMaconomyCustomerSyncFailed, client.MaconomySyncError, actorId, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private async Task WriteActivityAsync(
        Client client, Guid? remsId, string eventType, string? detail, Guid? actorId, CancellationToken cancellationToken)
    {
        if (remsId is { } id && _tenant.IsResolved && _tenant.TenantId == client.TenantId)
        {
            await _activity.WriteAsync(new CreateActivityEventDto(EntityType.Rems, id, eventType, null, detail, actorId), cancellationToken);
        }
        else
        {
            _logger.LogInformation("{EventType} for client {ClientId}: {Detail}", eventType, client.Id, detail);
        }
    }

    // Whatever the request's type: an Existing Client request can be the first one approved for a client
    // whose own Brand New Client request never was (user, 18 Nov 2026).
    private static string? WhyNotPosted(RemsRequest request, Client client, bool requireApproved)
    {
        if (requireApproved && !string.Equals(request.Status?.Value, RemsRequestStatuses.Approved, StringComparison.Ordinal))
        {
            return "The request is not approved yet.";
        }
        if (client.IsMaconomyClient && !client.IsMaconomyContactSyncPending)
        {
            return $"The client is already Maconomy client {client.MaconomyCustomerNumber}.";
        }
        return null;
    }

    private sealed class PortalRefusal : Exception
    {
        public PortalRefusal(string message) : base(message)
        {
        }
    }
}
