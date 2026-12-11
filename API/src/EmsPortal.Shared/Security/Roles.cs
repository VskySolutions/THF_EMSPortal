namespace EmsPortal.Shared.Security;

/// <summary>
/// The system roles: SuperAdmin and TenantAdmin, the REMS operational roles (Partner, Admin) and the
/// REMS seat roles. All other access is governed by custom, permission-based roles.
/// </summary>
public static class Roles
{
    public const string SuperAdmin = "SuperAdmin";
    public const string TenantAdmin = "TenantAdmin";

    // REMS operational roles (WO-122). Seeded system roles carrying the REMS permission sets; assigned
    // per (user, tenant) alongside any other roles (multi-role assignments).
    public const string Partner = "Partner";
    public const string Admin = "Admin";

    // ---- REMS seat roles ----
    // What a person is to the firm: holding one offers them in that seat's picker. The names carry spaces
    // because the UI shows them as they are. Each grants the same COP set (Permissions.ForCopUser).
    public const string Cse = "CSE";
    public const string EngagementExecutive = "Engagement Executive";
    public const string BillingManager = "Billing Manager";

    /// <summary>
    /// On every engagement's approver list by standing, like the Department Director and the CSE: nothing
    /// writes its holders onto the editable list, so nothing takes them off. Grants the shared COP set, like every non-admin role.
    /// </summary>
    public const string ManagingShareholder = "Managing Shareholder";

    /// <summary>A shareholder of the firm. It no longer approves; it grants the shared COP set, like every non-admin role.</summary>
    public const string Shareholder = "Shareholder";

    // There is deliberately no Approver role: any user can be added as an approver, and deciding a task is
    // authorised by owning it.
}
