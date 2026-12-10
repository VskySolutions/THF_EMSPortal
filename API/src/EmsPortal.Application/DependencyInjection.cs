using Microsoft.Extensions.DependencyInjection;

namespace EmsPortal.Application;

/// <summary>
/// Composition-root entry point for the Application layer. Host projects
/// (Api, Workers, McpServer) call <see cref="AddApplication"/> to register
/// the access, email, option-set, and universal-feature services.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        // Permission Groups: effective-permission cache computation.
        services.AddScoped<Abstractions.Security.IPermissionGroupEffectivePermissionService, Security.PermissionGroupEffectivePermissionService>();

        // SMTP Email Accounts: account management business logic.
        services.AddScoped<Abstractions.Email.ISmtpAccountService, Email.SmtpAccountService>();

        // The Maconomy session and customer services and the option-code resolver cache in IMemoryCache;
        // registered here so every host that composes this layer has it, not only the API.
        services.AddMemoryCache();

        // The name a tenant's site goes by, for wording and request numbers.
        services.AddScoped<Abstractions.Branding.ISiteNameProvider, Branding.SiteNameProvider>();

        // Maconomy: the tenant's connection, the token that keeps it alive, and the customer lookup.
        services.AddScoped<Abstractions.Integrations.Maconomy.IMaconomyConnectionService, Integrations.Maconomy.MaconomyConnectionService>();
        services.AddScoped<Abstractions.Integrations.Maconomy.IMaconomySessionManager, Integrations.Maconomy.MaconomySessionManager>();
        services.AddScoped<Abstractions.Integrations.Maconomy.IMaconomyCustomerService, Integrations.Maconomy.MaconomyCustomerService>();
        // One for the process: it is the in-memory copy of what Maconomy says about the tenant's clients.
        services.AddSingleton<Abstractions.Integrations.Maconomy.IMaconomyClientDirectory, Integrations.Maconomy.MaconomyClientDirectory>();
        // The customer sync: posting a fully approved brand-new client to Maconomy.
        services.AddScoped<Abstractions.Integrations.Maconomy.IMaconomyCustomerWriter, Integrations.Maconomy.MaconomyCustomerWriter>();
        services.AddScoped<Abstractions.Integrations.Maconomy.IMaconomyCustomerSyncService, Integrations.Maconomy.MaconomyCustomerSyncService>();
        // The job sync: posting an approved engagement to Maconomy as a job, queued on approval or pressed from a list.
        // What is sent lives in Integrations/Maconomy/Mapping; the card writer only carries it.
        services.AddScoped<Abstractions.Integrations.Maconomy.IMaconomyCardWriter, Integrations.Maconomy.MaconomyCardWriter>();
        // The Maconomy numbers the tenant's option items carry, read once per call and kept a minute.
        services.AddScoped<Abstractions.Integrations.Maconomy.IMaconomyNumberMaps, Integrations.Maconomy.MaconomyNumberMaps>();
        services.AddScoped<Abstractions.Integrations.Maconomy.IMaconomyJobSyncService, Integrations.Maconomy.MaconomyJobSyncService>();
        // Option lists fed from Maconomy: the list's Test and Sync now, and the nightly job.
        services.AddScoped<Abstractions.Integrations.Maconomy.IMaconomyOptionSetSyncService, Integrations.Maconomy.MaconomyOptionSetSyncService>();
        // Maconomy's pick lists (the country list, the job's Popup 1), read once and kept briefly: a popup takes its own literal.
        services.AddScoped<Abstractions.Integrations.Maconomy.IMaconomyPickLists, Integrations.Maconomy.MaconomyPickLists>();
        // The document upload: the request's files under the client's customer and the engagement's job.
        services.AddScoped<Abstractions.Integrations.Maconomy.IMaconomyDocumentWriter, Integrations.Maconomy.MaconomyDocumentWriter>();
        services.AddScoped<Abstractions.Integrations.Maconomy.IMaconomyDocumentSyncService, Integrations.Maconomy.MaconomyDocumentSyncService>();

        // Email templates: management + rendering.
        services.AddScoped<Abstractions.Email.IEmailTemplateService, Email.EmailTemplateService>();

        // REMS external emails (WO-124): typed background dispatch for WO-112/113.
        services.AddScoped<Abstractions.Email.IRemsEmailNotifier, Email.RemsEmailNotifier>();

        // Swallowed delivery failures surface as a Failed event on the REMS form's email log.
        services.AddScoped<Abstractions.Email.IEmailDeliveryFailureSink, Email.RemsEmailDeliveryFailureSink>();

        // Option Sets: tenant-configurable input value lists.
        services.AddScoped<Abstractions.OptionSets.IOptionSetService, OptionSets.OptionSetService>();
        // Turns the option-item ids stored on a row back into the codes the application branches on, and
        // back again. Scoped, because it resolves against the CALLER's tenant; the cache behind it is the
        // shared IMemoryCache, so the reads are shared across requests.
        services.AddScoped<Abstractions.OptionSets.IOptionCodeResolver, OptionSets.OptionCodeResolver>();

        // Universal Features (Phase 14): cross-cutting activity writer + notification dispatcher.
        services.AddScoped<Abstractions.UniversalFeatures.IActivityEventWriter, UniversalFeatures.ActivityEventWriter>();
        services.AddScoped<Abstractions.UniversalFeatures.INotificationDispatcher, UniversalFeatures.NotificationDispatcher>();

        return services;
    }
}
