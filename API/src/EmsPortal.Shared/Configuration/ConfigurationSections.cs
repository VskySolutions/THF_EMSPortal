namespace EmsPortal.Shared.Configuration;

/// <summary>
/// Canonical names of the <c>appsettings.json</c> configuration sections used across
/// the EmsPortal platform. Centralizing the section names here keeps binding code
/// (in the Infrastructure layer) and the configuration templates in sync.
/// </summary>
public static class ConfigurationSections
{
    /// <summary>Connection string key for the shared SQL Server database.</summary>
    public const string SqlServerConnection = "SqlServer";

    /// <summary>General application settings (e.g. the public SPA base URL used in emails).</summary>
    public const string App = "App";

    /// <summary>Hangfire background queue configuration.</summary>
    public const string Hangfire = "Hangfire";

    /// <summary>Serilog structured logging configuration.</summary>
    public const string Serilog = "Serilog";

    /// <summary>Authentication (JWT / API key) configuration.</summary>
    public const string Authentication = "Authentication";

    /// <summary>"Login with Microsoft" (Entra ID app registration keys), normally supplied via the API's .env file.</summary>
    public const string MicrosoftSso = "Authentication:Microsoft";

    /// <summary>Registered machine-to-machine API keys.</summary>
    public const string ApiKeys = "ApiKeys";

    /// <summary>REMS provider email-event webhook (shared secret) configuration (WO-121).</summary>
    public const string RemsEmailWebhook = "Rems:EmailWebhook";

    // STATIC-APPROVAL-POLICY
    public const string RemsApprovalPolicy = "Rems:ApprovalPolicy";

    /// <summary>The automatic reminders to clients who have not submitted their COP form.</summary>
    public const string RemsAutoReminders = "Rems:AutoReminders";

    /// <summary>Platform-wide caps for the Maconomy integration; the connections themselves are per tenant, in the database.</summary>
    public const string Maconomy = "Maconomy";

    /// <summary>Rate limits and the page-size, bulk, upload and timeout ceilings, all editable after a publish.</summary>
    public const string Limits = "Limits";
}
