using System.Net.Mail;
using global::Hangfire;
using EmsPortal.Application.Abstractions.Email;
using EmsPortal.Application.Abstractions.Integrations.Maconomy;
using EmsPortal.Application.Abstractions.Persistence;
using EmsPortal.Application.Abstractions.Tenancy;
using EmsPortal.Application.Email;
using EmsPortal.Domain.Entities;
using EmsPortal.Domain.Enums;
using EmsPortal.Shared.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EmsPortal.Infrastructure.Jobs;

/// <summary>
/// Hourly sweep that reminds clients who have not submitted their COP form, on the third, fifth and seventh
/// day after it went out (<see cref="RemsAutoReminderSchedule"/>). Each request is handled in its own scope, so
/// one failure leaves the next untouched; whatever could not be sent is looked at again in an hour.
/// </summary>
public sealed class RemsAutoReminderJob
{
    /// <summary>The Hangfire recurring job id.</summary>
    public const string Name = "rems-auto-reminders";

    private readonly IRemsRequestRepository _requests;
    private readonly IServiceScopeFactory _scopes;
    private readonly RemsAutoReminderOptions _options;
    private readonly string _baseUrl;
    private readonly ILogger<RemsAutoReminderJob> _logger;

    public RemsAutoReminderJob(
        IRemsRequestRepository requests,
        IServiceScopeFactory scopes,
        IOptions<RemsAutoReminderOptions> options,
        IOptions<AppOptions> app,
        ILogger<RemsAutoReminderJob> logger)
    {
        _requests = requests;
        _scopes = scopes;
        _options = options.Value;
        _baseUrl = app.Value.BaseUrl.TrimEnd('/');
        _logger = logger;
    }

    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(60)]
    public Task RunAsync(CancellationToken cancellationToken) => RunAsync(DateTime.UtcNow, cancellationToken);

    /// <summary>The sweep as of a given moment.</summary>
    public async Task RunAsync(DateTime nowUtc, CancellationToken cancellationToken)
    {
        if (!_options.Enabled)
        {
            return;
        }

        // A day wider than the schedule on both sides, since the days themselves are counted in each tenant's time zone.
        var candidates = await _requests.ListAutoReminderCandidatesAsync(
            nowUtc.AddDays(-(RemsAutoReminderSchedule.LastDay + 2)), nowUtc.AddDays(-(RemsAutoReminderSchedule.FirstDay - 1)), cancellationToken);
        var sent = 0;
        foreach (var candidate in candidates)
        {
            if (RemsAutoReminderSchedule.DueNow(candidate, nowUtc) is not { } reminder)
            {
                continue;
            }
            try
            {
                if (await SendAsync(candidate, reminder, nowUtc, cancellationToken))
                {
                    sent++;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Automatic COP form reminder failed for request {RemsId}.", candidate.RemsId);
            }
        }
        if (sent > 0)
        {
            _logger.LogInformation("Queued {Count} automatic COP form reminder(s).", sent);
        }
    }

    private async Task<bool> SendAsync(
        RemsAutoReminderCandidate candidate, RemsAutoReminder reminder, DateTime nowUtc, CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantContext>().Set(candidate.TenantId, string.Empty);

        var notifications = services.GetRequiredService<IEmailNotificationService>();
        // Emails off: the reminder goes the usual way and the send pipeline logs it as not sent. It is dealt
        // with either way, so turning emails back on sends nothing late.
        var emailsOn = await notifications.NotificationsEnabledAsync(candidate.TenantId, cancellationToken);
        // No account: nothing is recorded, and the next sweep tries again.
        if (emailsOn && !await notifications.HasActiveSenderAsync(candidate.TenantId, cancellationToken))
        {
            return false;
        }

        var requests = services.GetRequiredService<IRemsRequestRepository>();
        if (await requests.GetByIdAsync(candidate.RemsId, cancellationToken) is not { Client: { } client } rems
            || await ClientEmailAsync(services, candidate.TenantId, client, cancellationToken) is not { } to)
        {
            _logger.LogWarning("No automatic COP form reminder for request {RemsId}: the client's email address is missing or could not be read.", candidate.RemsId);
            return false;
        }

        var key = reminder switch
        {
            RemsAutoReminder.First => EmailTemplateKey.RemsFormFirstAutoReminder,
            RemsAutoReminder.Second => EmailTemplateKey.RemsFormSecondAutoReminder,
            _ => EmailTemplateKey.RemsFormThirdAutoReminder,
        };
        var tenant = await services.GetRequiredService<ITenantRepository>().GetByIdAsync(candidate.TenantId, cancellationToken);
        var model = CommonEmailPlaceholders.Merge(new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["ClientName"] = client.ClientName,
            ["FormLink"] = $"{_baseUrl}/rems/form/{rems.InviteCode}",
            ["RemsNumber"] = rems.RemsNumber,
            ["DueDate"] = RemsAutoReminderSchedule.DueDate(candidate),
        }, _baseUrl, tenant?.Name);
        if (await services.GetRequiredService<IEmailTemplateService>()
            .RenderEffectiveAsync(candidate.TenantId, key, model, cancellationToken) is not { } email)
        {
            return false;
        }

        var host = Uri.TryCreate(_baseUrl, UriKind.Absolute, out var uri) && uri.Host.Length > 0 ? uri.Host : "emsportal.local";
        var messageId = $"{Guid.NewGuid():N}@{host}";
        var template = await services.GetRequiredService<IEmailTemplateRepository>().GetEffectiveAsync(candidate.TenantId, key, cancellationToken);
        var logged = new RemsEmailEvent
        {
            Id = Guid.NewGuid(),
            TenantId = candidate.TenantId,
            REMSId = rems.Id,
            EmailTemplateId = template?.Id,
            ProviderMessageId = messageId,
            EventType = RemsFormEmailEventType.Reminder,
            RecipientEmail = to,
            OccurredOnUtc = nowUtc,
            Subject = email.Subject,
            Body = email.Body,
        };
        // Straight to the timeline, past the writer that would stamp the request as edited just now by nobody.
        var activity = new ActivityEvent
        {
            Id = Guid.NewGuid(),
            EntityType = EntityType.Rems,
            EntityId = rems.Id,
            EventType = ActivityEventTypes.RemsFormReminderSent,
        };

        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var claimed = false;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // The last look: a client who submitted a moment ago is not written to.
            claimed = await requests.TryClaimAutoReminderAsync(rems.Id, reminder, nowUtc, ct);
            if (!claimed)
            {
                return;
            }
            await requests.AddEmailEventAsync(logged, ct);
            if (emailsOn)
            {
                await services.GetRequiredService<IActivityEventRepository>().AddAsync(activity, ct);
            }
            await unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken);
        if (claimed)
        {
            services.GetRequiredService<IEmailDispatcher>()
                .EnqueueComposed(candidate.TenantId, key, to, model, email.Subject, email.Body, messageId);
        }
        return claimed;
    }

    /// <summary>The client's one address on file; for a Maconomy customer, what Maconomy holds now. Null when there is none to use.</summary>
    private static async Task<string?> ClientEmailAsync(
        IServiceProvider services, Guid tenantId, Client client, CancellationToken cancellationToken)
    {
        if (client.IsMaconomyClient)
        {
            try
            {
                client.Maconomy = await services.GetRequiredService<IMaconomyClientDirectory>()
                    .ReadAsync(tenantId, client.MaconomyCustomerNumber!, cancellationToken);
            }
            catch (MaconomyException)
            {
                return null;
            }
            if (client.Maconomy is null)
            {
                return null;
            }
        }

        var email = client.ClientEmail?.Trim();
        return MailAddress.TryCreate(email, out _) && email!.IndexOfAny([' ', ',', ';']) < 0 ? email : null;
    }
}
