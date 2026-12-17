using EmsPortal.Application.Abstractions.Auditing;
using EmsPortal.Application.Abstractions.Integrations.Maconomy;
using EmsPortal.Application.Abstractions.Persistence;
using EmsPortal.Application.Abstractions.Security;
using EmsPortal.Application.Abstractions.Tenancy;
using EmsPortal.Infrastructure.Auditing;
using EmsPortal.Infrastructure.Tenancy;
using EmsPortal.Infrastructure.Persistence;
using EmsPortal.Infrastructure.Persistence.Repositories;
using EmsPortal.Infrastructure.Security;
using EmsPortal.Shared.Configuration;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace EmsPortal.Infrastructure;

/// <summary>
/// Composition-root entry point for the Infrastructure layer. Host projects
/// (Api, Workers, McpServer) call <see cref="AddInfrastructure"/> to register
/// data access and infrastructure-bound options.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers the Infrastructure layer services and binds shared configuration
    /// sections into strongly-typed options.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<HangfireOptions>(configuration.GetSection(ConfigurationSections.Hangfire));
        services.Configure<AuthenticationOptions>(configuration.GetSection(ConfigurationSections.Authentication));
        services.Configure<ApiKeysOptions>(configuration.GetSection(ConfigurationSections.ApiKeys));
        services.Configure<AppOptions>(configuration.GetSection(ConfigurationSections.App));
        services.Configure<RemsWebhookOptions>(configuration.GetSection(ConfigurationSections.RemsEmailWebhook));
        // STATIC-APPROVAL-POLICY
        services.Configure<RemsApprovalPolicyOptions>(configuration.GetSection(ConfigurationSections.RemsApprovalPolicy));
        services.Configure<RemsAutoReminderOptions>(configuration.GetSection(ConfigurationSections.RemsAutoReminders));
        services.Configure<MicrosoftSsoOptions>(configuration.GetSection(ConfigurationSections.MicrosoftSso));
        services.Configure<MaconomyOptions>(configuration.GetSection(ConfigurationSections.Maconomy));
        services.Configure<LimitsOptions>(configuration.GetSection(ConfigurationSections.Limits));

        services.AddSecurity();
        services.AddEmail();
        services.AddMaconomy();

        // Field-level change-history capture (Universal Features — Modified Log).
        services.AddSingleton<Persistence.ModifiedLog.IFieldValueFormatter, Persistence.ModifiedLog.FieldValueFormatter>();
        services.AddScoped<Persistence.ModifiedLog.FieldChangeInterceptor>();

        services.AddDbContext<EmsPortalDbContext>((sp, options) =>
            options.UseSqlServer(
                    configuration.GetConnectionString(ConfigurationSections.SqlServerConnection),
                    sql => sql.MigrationsAssembly(typeof(EmsPortalDbContext).Assembly.FullName))
                .AddInterceptors(
                    sp.GetRequiredService<Persistence.ModifiedLog.FieldChangeInterceptor>(),
                    sp.GetRequiredService<Integrations.Maconomy.MaconomyClientInterceptor>()));

        services.AddPersistence();

        // Persist the Data Protection key ring to SQL Server so every API/Worker instance
        // shares the same keys (Multi-Tenancy ADR-002). Application name isolates the ring.
        services.AddDataProtection()
            .PersistKeysToDbContext<EmsPortalDbContext>()
            .SetApplicationName("EmsPortal");

        return services;
    }

    /// <summary>
    /// Registers the unit of work and EF Core repositories. All share the scoped
    /// <see cref="EmsPortalDbContext"/> so writes commit in a single transaction.
    /// </summary>
    private static IServiceCollection AddPersistence(this IServiceCollection services)
    {
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IAuditTrailRepository, AuditTrailRepository>();
        services.AddScoped<IAuditTrailService, AuditTrailService>();
        services.AddScoped<ITenantRepository, TenantRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<IPasswordResetTokenRepository, PasswordResetTokenRepository>();
        services.AddScoped<IRoleRepository, RoleRepository>();
        services.AddScoped<IPersonRepository, PersonRepository>();
        services.AddScoped<IUserGroupRepository, UserGroupRepository>();
        services.AddScoped<IUserDepartmentRepository, UserDepartmentRepository>();
        services.AddScoped<IAddressRepository, AddressRepository>();
        services.AddScoped<IMediaRepository, MediaRepository>();
        services.AddScoped<IPermissionGroupRepository, PermissionGroupRepository>();
        services.AddScoped<IDashboardLayoutRepository, DashboardLayoutRepository>();
        services.AddScoped<ISmtpAccountRepository, SmtpAccountRepository>();
        services.AddScoped<IMaconomyConnectionRepository, MaconomyConnectionRepository>();
        services.AddScoped<ITenantBrandingRepository, TenantBrandingRepository>();
        services.AddScoped<ITenantEmailSettingsRepository, TenantEmailSettingsRepository>();
        services.AddScoped<IEmailLogRepository, EmailLogRepository>();
        services.AddScoped<IApplicationLogRepository, ApplicationLogRepository>();
        services.AddScoped<IUserImportRepository, UserImportRepository>();
        services.AddScoped<IEmailTemplateRepository, EmailTemplateRepository>();
        services.AddScoped<IOptionSetRepository, OptionSetRepository>();

        // Universal Features (Phase 14) repositories.
        services.AddScoped<IActivityEventRepository, ActivityEventRepository>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<IConversationMessageRepository, ConversationMessageRepository>();
        services.AddScoped<ITagRepository, TagRepository>();
        services.AddScoped<IAttachmentRepository, AttachmentRepository>();
        services.AddScoped<IReminderRepository, ReminderRepository>();
        services.AddScoped<IPinRepository, PinRepository>();
        services.AddScoped<IColourCodeRepository, ColourCodeRepository>();
        services.AddScoped<IChecklistRepository, ChecklistRepository>();
        services.AddScoped<IStickyNoteRepository, StickyNoteRepository>();
        services.AddScoped<IDeletedRecordsRepository, DeletedRecordsRepository>();
        services.AddScoped<IRetentionConfigRepository, RetentionConfigRepository>();
        services.AddScoped<IModifiedLogRepository, ModifiedLogRepository>();

        // Universal Features recurring jobs (Hangfire resolves them from DI).
        services.AddScoped<Jobs.ReminderDispatchJob>();
        services.AddScoped<Jobs.StickyNoteExpiryJob>();

        // REMS (WO-110) repositories and per-tenant request-number generation.
        services.AddScoped<MaconomyClientReader>();
        services.AddScoped<IRemsDelegationRepository, RemsDelegationRepository>();
        services.AddScoped<IRemsSettingsRepository, RemsSettingsRepository>();
        // REMS data model v2: the client master, the request as one row, and tasks without a round table.
        services.AddScoped<IClientRepository, ClientRepository>();
        services.AddScoped<IRemsRequestRepository, RemsRequestRepository>();
        services.AddScoped<IRemsApprovalTaskRepository, RemsApprovalTaskRepository>();
        services.AddScoped<IClientNumberGenerator, Persistence.ClientNumberGenerator>();

        // Bubbles a child write's timestamp up to the aggregate root it belongs to (see AggregateRootTouch).
        services.AddScoped<Application.Abstractions.UniversalFeatures.IAggregateRootTouch, Persistence.AggregateRootTouch>();
        services.AddScoped<IRemsNumberGenerator, Persistence.RemsNumberGenerator>();

        return services;
    }

    /// <summary>
    /// Registers the email infrastructure: the low-level SMTP sender used by the SMTP account
    /// management service for test sends (and by notification flows for production sends).
    /// </summary>
    private static IServiceCollection AddEmail(this IServiceCollection services)
    {
        // Factory registration so the sender uses its built-in 15-second default timeout (the optional
        // constructor parameter is not resolvable by the DI container).
        services.AddScoped<Application.Abstractions.Email.ISmtpEmailSender>(sp =>
            new Email.SmtpEmailSender(sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<Email.SmtpEmailSender>>()));
        services.AddScoped<Application.Abstractions.Email.IEmailNotificationService, Email.EmailNotificationService>();

        // Transactional emails are queued and delivered on a Hangfire worker so requests never block on SMTP.
        services.AddScoped<Application.Abstractions.Email.IEmailDispatcher, Jobs.EmailDispatcher>();
        services.AddScoped<Jobs.EmailSendJob>();

        // The Maconomy customer sync is queued the same way; the job class lives here so Workers can run it.
        services.AddScoped<IMaconomyCustomerSyncQueue, Jobs.MaconomyCustomerSyncQueue>();
        services.AddScoped<Jobs.MaconomyCustomerSyncJob>();
        // The job sync follows: queued on approval, or once the customer sync has made the client a customer.
        services.AddScoped<IMaconomyJobSyncQueue, Jobs.MaconomyJobSyncQueue>();
        services.AddScoped<Jobs.MaconomyJobSyncJob>();
        // The request's files follow both: attachments once the customer is there, the CAF and purchase order once the job is.
        services.AddScoped<IMaconomyDocumentSyncQueue, Jobs.MaconomyDocumentSyncQueue>();
        services.AddScoped<Jobs.MaconomyDocumentSyncJob>();
        // The nightly sync of the option lists fed from Maconomy.
        services.AddScoped<Jobs.MaconomyOptionSetSyncJob>();
        // The hourly sweep of the automatic COP form reminders.
        services.AddScoped<Jobs.RemsAutoReminderJob>();
        return services;
    }

    /// <summary>
    /// Registers the Maconomy gateway: one named HttpClient for the process, its timeout from
    /// configuration, and the client that speaks Maconomy's REST dialect over it. The connection a
    /// tenant uses is data, so nothing here is configured per tenant.
    /// </summary>
    private static IServiceCollection AddMaconomy(this IServiceCollection services)
    {
        services.AddHttpClient(Integrations.Maconomy.MaconomyGateway.HttpClientName)
            .ConfigureHttpClient((sp, client) => client.Timeout = TimeSpan.FromSeconds(
                Math.Max(1, sp.GetRequiredService<IOptions<MaconomyOptions>>().Value.TimeoutSeconds)));
        // A document upload carries megabytes, so it gets a longer wait than a search does.
        services.AddHttpClient(Integrations.Maconomy.MaconomyGateway.UploadHttpClientName)
            .ConfigureHttpClient((sp, client) => client.Timeout = TimeSpan.FromSeconds(
                Math.Max(1, sp.GetRequiredService<IOptions<MaconomyOptions>>().Value.UploadTimeoutSeconds)));
        services.AddSingleton<IMaconomyGateway, Integrations.Maconomy.MaconomyGateway>();
        services.AddSingleton<Integrations.Maconomy.MaconomyClientInterceptor>();
        return services;
    }

    /// <summary>
    /// Registers cross-cutting security services shared by the API and Worker hosts:
    /// the scoped correlation/tenant context, the token-version store, the API key validator,
    /// and the Data Protection-backed credential encryption used for SMTP passwords.
    /// </summary>
    private static IServiceCollection AddSecurity(this IServiceCollection services)
    {
        services.AddScoped<ICorrelationContext, CorrelationContext>();
        services.AddScoped<ITenantContext, TenantContext>();
        services.AddScoped<ITokenVersionValidator, DbTokenVersionValidator>();
        services.AddSingleton<IApiKeyValidator, Pbkdf2ApiKeyValidator>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<ISigningKeyProvider, RsaSigningKeyProvider>();
        services.AddSingleton<IJwtTokenService, JwtTokenService>();
        // "Login with Microsoft": one client for the process, so Entra's signing keys are fetched once and cached.
        services.AddHttpClient(MicrosoftIdentityClient.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(15));
        services.AddSingleton<IMicrosoftIdentityClient, MicrosoftIdentityClient>();
        // Symmetric encryption for stored SMTP account passwords (Data Protection key ring).
        services.AddSingleton<ICredentialEncryptionService, DataProtectionCredentialEncryptionService>();
        // Default actor identity is the system; the API replaces this with an
        // HttpContext-based accessor that resolves the authenticated user.
        services.TryAddScoped<IActorAccessor, SystemActorAccessor>();
        return services;
    }
}
