using global::Hangfire;
using EmsPortal.Infrastructure.Jobs;
using EmsPortal.Shared.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace EmsPortal.Infrastructure.Hangfire;

/// <summary>
/// Registers the platform's recurring background jobs on startup: the Universal Features sweeps for
/// reminder dispatch (every minute) and sticky-note expiry (hourly), and the nightly sync of the option
/// lists fed from Maconomy.
/// </summary>
public sealed class UniversalFeaturesRecurringJobs : IHostedService
{
    private readonly IRecurringJobManager _recurringJobs;
    private readonly MaconomyOptions _maconomy;

    public UniversalFeaturesRecurringJobs(IRecurringJobManager recurringJobs, IOptions<MaconomyOptions> maconomy)
    {
        _recurringJobs = recurringJobs;
        _maconomy = maconomy.Value;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        // Reminder dispatch: every minute.
        _recurringJobs.AddOrUpdate<ReminderDispatchJob>(
            ReminderDispatchJob.Name, job => job.RunAsync(CancellationToken.None), "* * * * *");

        // Sticky-note expiry: hourly (soft-deletes expired tenant notes).
        _recurringJobs.AddOrUpdate<StickyNoteExpiryJob>(
            StickyNoteExpiryJob.Name, job => job.RunAsync(CancellationToken.None), "0 * * * *");

        // Option lists fed from Maconomy: nightly, at Maconomy:OptionSetSyncCron (UTC).
        _recurringJobs.AddOrUpdate<MaconomyOptionSetSyncJob>(
            MaconomyOptionSetSyncJob.Name, job => job.RunAsync(CancellationToken.None), _maconomy.OptionSetSyncCron);

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
