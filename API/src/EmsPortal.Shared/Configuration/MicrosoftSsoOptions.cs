namespace EmsPortal.Shared.Configuration;

/// <summary>
/// "Login with Microsoft" (Microsoft 365 / Entra ID), bound from <c>Authentication:Microsoft</c>. The three keys
/// come from the Entra app registration and are meant to be supplied through the API's <c>.env</c> file rather
/// than appsettings. Leaving any of them empty keeps the feature switched off.
/// </summary>
public sealed class MicrosoftSsoOptions
{
    /// <summary>
    /// Whose accounts may sign in: one organisation's directory (tenant) ID, or <c>organizations</c> for work
    /// and school accounts of any directory (narrow that with <see cref="AllowedTenantIds"/>). <c>common</c>
    /// and <c>consumers</c> are refused: they admit personal Microsoft accounts.
    /// </summary>
    public string TenantId { get; set; } = string.Empty;

    /// <summary>
    /// With <c>organizations</c>: the directory (tenant) IDs allowed to sign in. Empty admits every directory.
    /// </summary>
    public List<string> AllowedTenantIds { get; set; } = new();

    /// <summary>Application (client) ID of the app registration.</summary>
    public string ClientId { get; set; } = string.Empty;

    /// <summary>A client secret from the app registration's "Certificates &amp; secrets" page.</summary>
    public string ClientSecret { get; set; } = string.Empty;

    /// <summary>
    /// The exact redirect URI registered in Entra. Empty means it is derived from the incoming request
    /// (<c>{scheme}://{host}/api/auth/microsoft/callback</c>); set it when a proxy hides the public host.
    /// </summary>
    public string RedirectUri { get; set; } = string.Empty;

    /// <summary>
    /// Optional OpenID Connect <c>prompt</c> (e.g. <c>select_account</c>). Empty lets Microsoft sign a single
    /// signed-in work account straight in.
    /// </summary>
    public string Prompt { get; set; } = string.Empty;

    /// <summary>Entra's sign-in host. Only changes for national clouds.</summary>
    public string Instance { get; set; } = "https://login.microsoftonline.com";

    private const string AnyOrganisation = "organizations";

    private static readonly string[] PersonalAccountAliases = { "common", "consumers" };

    /// <summary>True when accounts of more than one directory may sign in.</summary>
    public bool IsMultiTenant => string.Equals(TenantId.Trim(), AnyOrganisation, StringComparison.OrdinalIgnoreCase);

    /// <summary>Why the feature is unavailable, or null when every required setting is present.</summary>
    public string? ConfigurationProblem
    {
        get
        {
            var missing = new List<string>(3);
            if (string.IsNullOrWhiteSpace(TenantId))
            {
                missing.Add(nameof(TenantId));
            }

            if (string.IsNullOrWhiteSpace(ClientId))
            {
                missing.Add(nameof(ClientId));
            }

            if (string.IsNullOrWhiteSpace(ClientSecret))
            {
                missing.Add(nameof(ClientSecret));
            }

            if (missing.Count > 0)
            {
                return $"Authentication:Microsoft:{string.Join(", ", missing)} not set.";
            }

            if (PersonalAccountAliases.Contains(TenantId.Trim(), StringComparer.OrdinalIgnoreCase))
            {
                return $"Authentication:Microsoft:TenantId must be a directory's tenant id or '{AnyOrganisation}', not '{TenantId.Trim()}'.";
            }

            if (AllowedTenantIds.FirstOrDefault(id => !Guid.TryParse(id, out _)) is { } notAnId)
            {
                return $"Authentication:Microsoft:AllowedTenantIds holds '{notAnId}', which is not a directory (tenant) id.";
            }

            return null;
        }
    }

    /// <summary>The authority every Entra endpoint hangs off: one directory's, or the any-organisation one.</summary>
    public string Authority => $"{Instance.TrimEnd('/')}/{TenantId.Trim()}";
}
