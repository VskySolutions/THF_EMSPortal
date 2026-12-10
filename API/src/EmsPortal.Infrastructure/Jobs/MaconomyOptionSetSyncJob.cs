using System.Globalization;
using System.Net;
using System.Text;
using global::Hangfire;
using EmsPortal.Application.Abstractions.Email;
using EmsPortal.Application.Abstractions.Integrations.Maconomy;
using EmsPortal.Application.Abstractions.Persistence;
using EmsPortal.Application.Abstractions.Tenancy;
using EmsPortal.Application.Common;
using EmsPortal.Domain.Enums;
using EmsPortal.Shared.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EmsPortal.Infrastructure.Jobs;

/// <summary>
/// Nightly sweep that brings every Maconomy-fed option list in step, for every tenant whose connection
/// is on. Each list is synced in its own scope so one failure leaves the next untouched; the tenant's
/// developers get one email when anything changed or failed. One attempt: a failure is on the list and
/// in that email, and tomorrow's run is the retry.
/// </summary>
public sealed class MaconomyOptionSetSyncJob
{
    /// <summary>The Hangfire recurring job id.</summary>
    public const string Name = "maconomy-option-set-sync";

    private readonly IOptionSetRepository _sets;
    private readonly IMaconomyConnectionRepository _connections;
    private readonly IEmailDispatcher _email;
    private readonly IServiceScopeFactory _scopes;
    private readonly AppOptions _app;
    private readonly ILogger<MaconomyOptionSetSyncJob> _logger;

    public MaconomyOptionSetSyncJob(
        IOptionSetRepository sets,
        IMaconomyConnectionRepository connections,
        IEmailDispatcher email,
        IServiceScopeFactory scopes,
        IOptions<AppOptions> app,
        ILogger<MaconomyOptionSetSyncJob> logger)
    {
        _sets = sets;
        _connections = connections;
        _email = email;
        _scopes = scopes;
        _app = app.Value;
        _logger = logger;
    }

    [AutomaticRetry(Attempts = 0)]
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var fed = await _sets.ListMaconomyFedSetsAsync(cancellationToken);
        var byTenant = fed
            .Select(set => (Set: set, TenantId: set.TenantId ?? set.MaconomySourceTenantId))
            .Where(pair => pair.TenantId is not null)
            .GroupBy(pair => pair.TenantId!.Value);

        foreach (var tenant in byTenant)
        {
            // A tenant whose connection is off is left alone: its own switch-off email already said so.
            var connection = await _connections.GetByTenantAsync(tenant.Key, cancellationToken);
            if (connection is null || !connection.IsEnabled)
            {
                _logger.LogInformation("Maconomy option lists skipped for tenant {TenantId}: the connection is off.", tenant.Key);
                continue;
            }

            var results = new List<Outcome>();
            foreach (var (set, _) in tenant)
            {
                results.Add(await SyncOneAsync(tenant.Key, set.Id, set.Name, cancellationToken));
            }
            await NotifyAsync(tenant.Key, results, cancellationToken);
        }
    }

    private async Task<Outcome> SyncOneAsync(Guid tenantId, Guid setId, string setName, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(tenantId, string.Empty);
            var result = await scope.ServiceProvider.GetRequiredService<IMaconomyOptionSetSyncService>()
                .SyncAsync(tenantId, setId, scheduled: true, cancellationToken);
            return result is null
                ? new Outcome(setName, false, false, "The list could not be read.", Array.Empty<string>())
                : new Outcome(result.SetName, result.Succeeded, result.Changed, result.Summary, result.Changes);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Maconomy sync of option list {SetId} failed for tenant {TenantId}.", setId, tenantId);
            return new Outcome(setName, false, false, ex.Message, Array.Empty<string>());
        }
    }

    private sealed record Outcome(string SetName, bool Succeeded, bool Changed, string Summary, IReadOnlyList<string> Changes);

    /// <summary>One email per developer, and only when a list changed or failed: a quiet night sends nothing.</summary>
    private async Task NotifyAsync(Guid tenantId, IReadOnlyList<Outcome> results, CancellationToken cancellationToken)
    {
        var worthTelling = results.Where(r => r.Changed || !r.Succeeded).ToList();
        if (worthTelling.Count == 0)
        {
            return;
        }

        await using var scope = _scopes.CreateAsyncScope();
        var tenant = await scope.ServiceProvider.GetRequiredService<ITenantRepository>().GetByIdAsync(tenantId, cancellationToken);
        var developers = TenantDeveloperEmails.Parse(tenant?.DeveloperEmails);
        if (developers.Count == 0)
        {
            _logger.LogWarning("Maconomy option lists changed or failed for tenant {TenantId}, and no developer email is named on it.", tenantId);
            return;
        }

        var changed = worthTelling.Count(r => r.Succeeded);
        var failed = worthTelling.Count - changed;
        var outcome = string.Join(", ", new[]
        {
            changed > 0 ? $"{changed} changed" : null,
            failed > 0 ? $"{failed} failed" : null,
        }.Where(part => part is not null));

        // The template is HTML and the renderer substitutes as-is, so what Maconomy said is encoded here.
        var details = new StringBuilder();
        foreach (var result in worthTelling)
        {
            details.Append("<p><strong>").Append(WebUtility.HtmlEncode(result.SetName)).Append("</strong>: ")
                .Append(WebUtility.HtmlEncode(result.Succeeded ? result.Summary : $"Failed. {result.Summary}")).Append("</p>");
            if (result.Changes.Count > 0)
            {
                details.Append("<ul>");
                foreach (var change in result.Changes)
                {
                    details.Append("<li>").Append(WebUtility.HtmlEncode(change)).Append("</li>");
                }
                details.Append("</ul>");
            }
        }

        var model = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["Outcome"] = outcome,
            ["RunOn"] = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC",
            ["Details"] = details.ToString(),
            ["OptionSetsLink"] = $"{_app.BaseUrl.TrimEnd('/')}/option-sets",
        };
        foreach (var to in developers)
        {
            _email.Enqueue(tenantId, EmailTemplateKey.MaconomyOptionListsSynced, to, model);
        }
    }
}
