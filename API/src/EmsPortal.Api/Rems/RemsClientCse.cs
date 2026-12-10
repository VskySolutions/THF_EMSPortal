using EmsPortal.Application.Abstractions.Persistence;
using EmsPortal.Domain.Entities;
using EmsPortal.Shared.Security;

namespace EmsPortal.Api.Rems;

/// <summary>
/// The CSE is the client's, not the request's. Maconomy's account manager decides it where the customer
/// has one; otherwise only the request it was chosen on may change it, and anyone may fill a blank.
/// </summary>
public static class RemsClientCse
{
    /// <summary>The tenant's active holders of the CSE role: who a CSE has to be.</summary>
    public static Task<IReadOnlyList<User>> HoldersAsync(
        IUserRepository users, Guid tenantId, CancellationToken cancellationToken)
        => users.ListByTenantRolesAsync(tenantId, new[] { Roles.Cse }, cancellationToken);

    /// <summary>The CSE Maconomy names for the customer: its account manager, matched on the user's Maconomy Number.</summary>
    public static Guid? FromMaconomy(MaconomyClientDetails? customer, IReadOnlyList<User> holders)
        => customer?.AccountManagerNumber?.Trim() is { Length: > 0 } number
            ? holders.FirstOrDefault(u => string.Equals(u.MaconomyNumber?.Trim(), number, StringComparison.OrdinalIgnoreCase))?.Id
            : null;

    /// <summary>The client's CSE as a request for them reads it. Somebody who no longer holds the role reads as none.</summary>
    public static Guid? Of(Client client, IReadOnlyList<User> holders)
        => FromMaconomy(client.Maconomy, holders) ?? OnRecord(client, holders);

    /// <summary>Whether the request cannot choose the CSE. A null <paramref name="remsId"/> is a request not saved yet.</summary>
    public static bool IsLocked(Client client, Guid? remsId, IReadOnlyList<User> holders)
        => FromMaconomy(client.Maconomy, holders) is not null
            || (OnRecord(client, holders) is not null && (remsId is null || client.CSESetByRemsId != remsId));

    /// <summary>Leaves the client with the CSE this save may give them. True when it changed.</summary>
    public static bool Apply(Client client, Guid remsId, Guid? picked, IReadOnlyList<User> holders)
    {
        var before = client.CSEId;
        if (FromMaconomy(client.Maconomy, holders) is { } maconomys)
        {
            if (client.CSEId != maconomys)
            {
                client.CSEId = maconomys;
                client.CSESetByRemsId = null;
            }
        }
        else if (picked is { } wanted && wanted != client.CSEId && !IsLocked(client, remsId, holders))
        {
            client.CSEId = wanted;
            client.CSESetByRemsId = remsId;
        }
        return client.CSEId != before;
    }

    private static Guid? OnRecord(Client client, IReadOnlyList<User> holders)
        => client.CSEId is { } id && holders.Any(u => u.Id == id) ? id : null;
}
