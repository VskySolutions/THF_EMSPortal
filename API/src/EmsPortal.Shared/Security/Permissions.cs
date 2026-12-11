namespace EmsPortal.Shared.Security;

/// <summary>
/// The platform permission catalogue: roles are composed of these keys and API endpoints are gated by
/// them. Keys are stable strings of the form "area.action".
/// </summary>
public static class Permissions
{
    // Tenants
    public const string TenantsRead = "tenants.read";
    public const string TenantsWrite = "tenants.write";
    public const string TenantsArchive = "tenants.archive";

    // Persons (CRM master records — the precursor to a login account)
    public const string PersonsRead = "persons.read";
    public const string PersonsWrite = "persons.write";
    public const string PersonsDelete = "persons.delete";

    // Users
    public const string UsersRead = "users.read";
    public const string UsersWrite = "users.write";
    public const string UsersResetPassword = "users.reset_password";
    /// <summary>Delete a user account. Held by Super Admin and Tenant Admin only.</summary>
    public const string UsersDelete = "users.delete";
    /// <summary>Create user groups and assign/remove users from them (and delete groups).</summary>
    public const string UsersGroupManagement = "users.groupManagement";

    // Roles (RBAC management)
    public const string RolesRead = "roles.read";
    public const string RolesWrite = "roles.write";
    public const string RolesAssign = "roles.assign";

    // Permission Groups (RBAC composition layer)
    /// <summary>Create, edit, and compose Permission Groups (and compose them into roles).</summary>
    public const string GroupsManage = "groups.manage";

    // SMTP Email Accounts
    /// <summary>Create, edit, delete, set-active, and test-send SMTP email accounts. Reads require only <see cref="UsersRead"/>.</summary>
    public const string EmailManage = "email.manage";

    // Error Log
    /// <summary>Read the errors the application logged for the tenant. Held by Super Admin and Tenant Admin only.</summary>
    public const string LogsRead = "logs.read";

    // Background Jobs
    /// <summary>See the background job queue, retry jobs and clear it. Held by Super Admin and Tenant Admin only.</summary>
    public const string JobsManage = "jobs.manage";

    // Integrations
    /// <summary>Set up, test and remove the tenant's Maconomy connection. The customer lookup it powers needs no permission beyond signing in.</summary>
    public const string IntegrationsMaconomyManage = "integrations.maconomy.manage";

    // Branding
    /// <summary>Change how the tenant's copy of the application looks: name, logos, colours, type and buttons. Reading it needs no permission — everyone has to be able to draw the screen.</summary>
    public const string BrandingManage = "branding.manage";

    // Universal Features (Phase 14)
    /// <summary>Manage tenant-wide Universal Feature settings: tags, shared saved views, tenant sticky
    /// notes, and Modified Log field configuration.</summary>
    public const string SettingsManage = "settings.manage";
    /// <summary>View, restore, and permanently delete soft-deleted records (Deleted Records Management).</summary>
    public const string RecordsAdminDelete = "records.adminDelete";

    // Option Sets (tenant-configurable input value lists)
    /// <summary>Read option lists and their values (for pickers and the management UI).</summary>
    public const string OptionSetsRead = "optionSets.read";
    /// <summary>Create, edit, reorder, and delete a tenant's own option lists and values.</summary>
    public const string OptionSetsManage = "optionSets.manage";

    // REMS — Real Estate Management System (WO-110+). Every role below Tenant Admin carries the same set of
    // these keys (ForCopUser); the Admin role adds the setup keys (ForAdmin).
    /// <summary>View REMS requests.</summary>
    public const string RemsRequestsRead = "rems.requests.read";
    /// <summary>Create REMS requests.</summary>
    public const string RemsRequestsCreate = "rems.requests.create";
    /// <summary>Edit REMS requests.</summary>
    public const string RemsRequestsUpdate = "rems.requests.update";
    /// <summary>Delete a draft REMS request. Record-scoped on top: your own, or any for a Tenant/Super Admin.</summary>
    public const string RemsRequestsDelete = "rems.requests.delete";
    /// <summary>
    /// File a brand-new client on a REMS request. Without it a request can only name a client already on
    /// file or a Maconomy customer.
    /// </summary>
    public const string RemsClientsCreate = "rems.clients.create";
    /// <summary>
    /// Pick a REMS request up from COP Review, and hand it back. Nobody assigns anybody — the key means
    /// "may claim work off the shared queue". The name is historical; read it as the pick-up right.
    /// </summary>
    public const string RemsRequestsAssign = "rems.requests.assign";
    // Which requests a caller SEES is not a permission either: each list is cut by status and by who is
    // on the request (RemsRequestRepository), and a request waiting for pickup shows to everybody.
    /// <summary>Create, edit, and configure REMS forms.</summary>
    public const string RemsFormsManage = "rems.forms.manage";
    /// <summary>Send REMS forms to recipients.</summary>
    public const string RemsFormsSend = "rems.forms.send";
    /// <summary>Create and manage REMS engagements.</summary>
    public const string RemsEngagementsManage = "rems.engagements.manage";
    /// <summary>Initiate/route a REMS approval round.</summary>
    public const string RemsApprovalsSend = "rems.approvals.send";
    // There is deliberately no "act on an approval task" permission: approver-ness is data, and any role
    // can end up in a seat. RemsApprovalController checks ApproverId == caller on every task instead.
    /// <summary>Read the REMS email log.</summary>
    public const string RemsEmailLogRead = "rems.emailLog.read";

    /// <summary>
    /// Configure REMS for the tenant, such as who directs each department. Separate from
    /// <see cref="RemsEngagementsManage"/>, which everybody holds.
    /// </summary>
    public const string RemsSettingsManage = "rems.settings.manage";

    /// <summary>Arrange REMS delegation on somebody else's behalf; naming your own delegates needs no permission.</summary>
    public const string RemsDelegationsManage = "rems.delegations.manage";

    /// <summary>Every defined permission key.</summary>
    public static readonly IReadOnlyList<string> All = new[]
    {
        TenantsRead, TenantsWrite, TenantsArchive,
        PersonsRead, PersonsWrite, PersonsDelete,
        UsersRead, UsersWrite, UsersResetPassword, UsersDelete, UsersGroupManagement,
        RolesRead, RolesWrite, RolesAssign,
        GroupsManage,
        EmailManage,
        LogsRead, JobsManage,
        IntegrationsMaconomyManage,
        BrandingManage,
        SettingsManage, RecordsAdminDelete,
        OptionSetsRead, OptionSetsManage,
        RemsRequestsRead, RemsRequestsCreate, RemsRequestsUpdate, RemsRequestsDelete, RemsRequestsAssign,
        RemsClientsCreate,
        RemsFormsManage, RemsFormsSend, RemsEngagementsManage,
        RemsApprovalsSend, RemsEmailLogRead, RemsSettingsManage, RemsDelegationsManage
    };

    /// <summary>Permission sets for the seeded system roles.</summary>
    public static IReadOnlyList<string> ForSuperAdmin() => All;

    public static IReadOnlyList<string> ForTenantAdmin() => new[]
    {
        TenantsRead,
        // Deleting persons stays Super-Admin-only (PersonsDelete intentionally excluded here).
        PersonsRead, PersonsWrite,
        UsersRead, UsersWrite, UsersResetPassword, UsersDelete, UsersGroupManagement,
        // Tenant Admins manage roles in their own tenant only. The rest of that boundary is enforced in
        // UsersController and RolesController (ADR-003).
        RolesRead, RolesWrite, RolesAssign,
        // Tenant Admins manage Permission Groups within their own tenant.
        GroupsManage,
        // Tenant Admins manage their tenant's SMTP email accounts.
        EmailManage,
        // Tenant Admins read their own tenant's error log.
        LogsRead,
        // Tenant Admins see and manage the background jobs queued for their own tenant.
        JobsManage,
        // Tenant Admins connect their tenant to Maconomy.
        IntegrationsMaconomyManage,
        // Tenant Admins decide how their tenant's copy of the application looks.
        BrandingManage,
        // Tenant Admins manage tenant-wide UF settings and the deleted-records lifecycle.
        SettingsManage, RecordsAdminDelete,
        // Tenant Admins manage their tenant's option lists.
        OptionSetsRead, OptionSetsManage,
        // Full REMS access within their tenant — the same set a REMS Admin holds. Tenant isolation still
        // applies: this widens WHAT they can do in their tenant, never WHICH tenant.
        RemsRequestsRead, RemsRequestsCreate, RemsRequestsUpdate, RemsRequestsDelete, RemsRequestsAssign,
        RemsClientsCreate,
        RemsFormsManage, RemsFormsSend, RemsEngagementsManage,
        RemsApprovalsSend, RemsEmailLogRead, RemsSettingsManage, RemsDelegationsManage
    };

    /// <summary>
    /// The one COP set every role below Tenant Admin carries. Who may do what to which request is a record
    /// rule (RemsSetupAccess), not a key.
    /// </summary>
    public static IReadOnlyList<string> ForCopUser() => new[]
    {
        RemsRequestsRead, RemsRequestsCreate, RemsRequestsUpdate, RemsRequestsDelete, RemsRequestsAssign,
        RemsClientsCreate,
        RemsFormsManage, RemsFormsSend, RemsEngagementsManage,
        RemsApprovalsSend, RemsEmailLogRead, OptionSetsRead
    };

    /// <summary>REMS Admin: the shared set, plus the firm's REMS setup and its cover arrangements.</summary>
    public static IReadOnlyList<string> ForAdmin()
        => ForCopUser().Concat(new[] { RemsSettingsManage, RemsDelegationsManage }).ToArray();

    /// <summary>
    /// The seeded permission set for a system role name; empty for any other name, custom roles included.
    /// The fallback when an assignment carries no keys or a caller holds only a role claim.
    /// </summary>
    public static IReadOnlyList<string> ForSystemRole(string? roleName) => roleName switch
    {
        Roles.SuperAdmin => ForSuperAdmin(),
        Roles.TenantAdmin => ForTenantAdmin(),
        Roles.Admin => ForAdmin(),
        // The seats grant what everybody holds: what a seat adds is being offered in its picker.
        Roles.Partner or Roles.EngagementExecutive or Roles.BillingManager
            or Roles.Cse or Roles.ManagingShareholder or Roles.Shareholder => ForCopUser(),
        _ => Array.Empty<string>(),
    };
}
