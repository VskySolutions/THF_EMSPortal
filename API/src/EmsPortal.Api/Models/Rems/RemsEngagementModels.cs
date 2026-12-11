using System.Text.Json;

namespace EmsPortal.Api.Models.Rems;

// ---------------------------------------------------------------------------------------------------
// WO-114 — REMS engagement workspace (Part A) + copy/marketing/commission (Part B).

/// <summary>
/// One row of the client-forms list (AC-REMS-013.1): a request that has (or once had) an COP form,
/// with its submitted/not-submitted state, client name, submission date, and assigned Admin/CSE.
/// </summary>
public sealed record RemsClientFormRow(
    Guid RemsId,
    string RemsNumber,
    /// <summary>
    /// The client's name as it reads — "Smith John Jr." for a person, the legal name for an
    /// organisation.
    /// </summary>
    string ClientName,
    /// <summary>The generational particle, so the Client column can draw it in bold at the end of the name.</summary>
    string? ClientNameSuffix,
    string RequestStatus,
    bool HasForm,
    bool Submitted,
    DateTime? SubmittedOnUtc,
    /// <summary>The admin holding this request, or null while it is still waiting for one to pick it up.</summary>
    RemsUserRef? AssignedAdmin,
    RemsUserRef? Cse,
    /// <summary>This caller may claim the request.</summary>
    bool CanPickUp,
    /// <summary>
    /// This caller may put the request back in the pool — the undo of Pick up, for the admin who
    /// claimed something by mistake.
    /// </summary>
    bool CanHandBack,
    // The owning REQUEST's audit trail — the row is keyed on it, and it is what the actions open.
    string? CreatedBy,
    DateTime CreatedOnUtc,
    string? UpdatedBy,
    DateTime UpdatedOnUtc,
    /// <summary>The Maconomy customer sync status word, where a row has been recorded for the request.</summary>
    string? MaconomySyncStatus = null,
    /// <summary>Where posting the engagement to Maconomy as a job has got to, on an approved request; Sync job now lives on this list.</summary>
    RemsMaconomyJobSyncView? MaconomyJobSync = null,
    /// <summary>The number of the request this one was copied from, when it was made with Copy.</summary>
    string? CopiedFromRemsNumber = null,
    /// <summary>The caller may raise a new request from this one's engagement setup.</summary>
    bool CanCopy = false,
    /// <summary>The request reused the client's intake on file instead of sending its own form: there is no email log to read.</summary>
    bool IntakeReused = false,
    /// <summary>The client's Maconomy customer number, once it has one.</summary>
    string? MaconomyCustomerNumber = null,
    /// <summary>It is this caller's turn on the request: the row opens the form, not just the read-only page.</summary>
    bool CanManage = false,
    /// <summary>A Tenant Admin or Super Admin may put a request somebody else holds back in the queue.</summary>
    bool CanRelease = false,
    /// <summary>The caller raised this request (or had it raised for them), so its review is somebody else's.</summary>
    bool IsOwnRequest = false,
    /// <summary>The engagement's department (REMS.Department code); null until the setup names one.</summary>
    string? Department = null);

/// <summary>
/// The intake form as the request page shows it: the client's answers, rebuilt from their rows. A completed
/// intake (this request's own, or the one on file from an earlier request), or what the client has saved so
/// far while the form is out with them.
/// </summary>
public sealed record RemsSubmissionView(
    Guid SubmissionId,
    Guid RemsId,
    string RemsNumber,
    string EntityType,
    string? LockedEmail,
    /// <summary>The request's generational suffix on the client's name.</summary>
    string? ClientNameSuffix,
    /// <summary>When the intake was completed, on this request or the one it is on file from. Null while the form is out and unanswered.</summary>
    DateTime? SubmittedOnUtc,
    RemsFormPayloadV1 Payload,
    /// <summary>The staff member who last corrected these answers; null while they are the client's own.</summary>
    string? EditedBy = null,
    /// <summary>When they were last corrected; null while they are the client's own.</summary>
    DateTime? EditedOnUtc = null,
    /// <summary>
    /// Whether THIS caller may write them: an Admin correcting a completed intake on a request no round has
    /// frozen, or one of the people on the request completing a form that is out with the client.
    /// </summary>
    bool CanEdit = false,
    /// <summary>The answers are a completed intake. False while the form is out with the client.</summary>
    bool Submitted = true,
    /// <summary>The request the intake came in on, when it was not this one.</summary>
    RemsRequestRef? OnFileFrom = null,
    /// <summary>The user who completed the form for the client; null when the client did.</summary>
    string? CompletedBy = null,
    /// <summary>When the client last saved the unanswered form; null while they have not opened it.</summary>
    DateTime? LastSavedOnUtc = null);

// -------------------- Workspace read model --------------------

/// <summary>The engagement workspace (AC-REMS-014): the client, its entities, and each entity's engagement.</summary>
public sealed record RemsEngagementWorkspace(
    Guid RemsId,
    string RemsNumber,
    string RequestStatus,
    // The request's client, held from its first save; whether they have answered is the detail's ClientSubmissionState.
    RemsClientView? Client,
    IReadOnlyList<RemsEntityView> Entities,
    // The request's single engagement. Null only before the initiator has saved the request for the
    // first time.
    RemsEngagementView? Engagement,
    // The industry group the client's intake was built around. It lives on the form record rather than the
    // engagement, but the setup section shows and edits it, so it travels with the workspace.
    string? EntityType,
    // Other businesses the client named at intake. Each is a prompt for its own request; a row carrying a
    // CreatedRemsId has already produced one.
    IReadOnlyList<RemsAdditionalEntityView> AdditionalEntities,
    // The tenant's department → director map, so the setup form can show the director a department will
    // get the moment it is picked rather than only after the save round-trip.
    IReadOnlyList<RemsDepartmentDirectorView> DepartmentDirectors);

/// <summary>Another business the client named at intake, and the request it has produced (if any).</summary>
public sealed record RemsAdditionalEntityView(
    Guid Id,
    string FullName,
    string? EmailAddress,
    string? PhoneNumber,
    Guid? CreatedRemsId,
    string? CreatedRemsNumber);

/// <summary>The editable client record.</summary>
public sealed record RemsClientView(
    Guid Id,
    string Name,
    string Email,
    string? MobileNumber,
    string? ReferralSource,
    string? BillingContactName,
    string? BillingEmail);

/// <summary>
/// A shared postal address projected for the workspace (mirrors <see cref="RemsAddressInput"/>), plus
/// whoever the post is addressed to.
/// </summary>
public sealed record RemsAddressView(
    Guid Id,
    string? Street,
    string? AddressLine2,
    string? City,
    string? State,
    string? StateCode,
    string? Zip,
    string? CountryCode,
    string? CountryName,
    string? Suffix = null,
    string? FirstName = null,
    string? LastName = null,
    string? Email = null,
    string? PhoneNumber = null);

/// <summary>An entity within the workspace, with its addresses and contacts.</summary>
public sealed record RemsEntityView(
    Guid Id,
    string Name,
    string? Ein,
    bool IsMainEntity,
    IReadOnlyList<RemsEntityAddressView> Addresses,
    IReadOnlyList<RemsEntityContactView> Contacts);

/// <summary>An entity address (physical/mailing/billing) row.</summary>
public sealed record RemsEntityAddressView(Guid Id, string AddressType, RemsAddressView Address);

/// <summary>An entity contact row (person resolved to name/email/phone).</summary>
public sealed record RemsEntityContactView(
    Guid Id, string Role, bool IsRequired, string? Name, string? Email, string? Phone, string? Suffix = null);

/// <summary>An engagement with its team, fee/realization, marketing, commission and conditional details.</summary>
public sealed record RemsEngagementView(
    Guid Id,
    string? Department,
    string? ServiceLine,
    string? JobType,
    string? Industry,
    RemsUserRef? DepartmentDirector,
    RemsUserRef? EngagementExecutive,
    RemsUserRef? BillingManager,
    decimal? FirstYearFeeEstimate,
    decimal? EngagementFee,
    decimal? RealizationPercentage,
    string? BillingPeriod,
    string? BillingProcessDescription,
    /// <summary>The short plain-text job description from the setup form.</summary>
    string? JobDescription,
    string Status,
    IReadOnlyList<Guid> MarketingMethodIds,
    IReadOnlyList<RemsCommissionSplitView> CommissionSplits,
    RemsAuditDetailView? Audit,
    RemsGovernmentDetailView? Government,
    RemsTaxDetailView? Tax,
    /// <summary>True when the money has been withheld from this reader (RemsSetupAccess.MaySeeFinancials): the fee rows are null and the rate card carries no rates.</summary>
    bool FinancialsRestricted = false);

/// <summary>A commission split (employee + percentage).</summary>
public sealed record RemsCommissionSplitView(Guid Id, RemsUserRef Employee, decimal Percentage);

/// <summary>Attest detail: the linked signed client-acceptance-form media (Audit and Assurance both).</summary>
public sealed record RemsAuditDetailView(
    Guid Id,
    Guid? ClientAcceptanceFormMediaId,
    string? FileName,
    DateOnly? ClientFiscalYearEnd,
    /// <summary>Where uploading the signed form to the Maconomy job has got to.</summary>
    RemsMaconomyDocumentView? MaconomyDocument = null);

/// <summary>
/// Government audit detail — contract number, Florida 1% flag and the copied contract/PO dates —
/// plus the GCS purchase order, which hangs off the SAME PO dates rather than a second copy of them.
/// </summary>
public sealed record RemsGovernmentDetailView(
    Guid Id,
    string? ContractNumber,
    bool? FloridaOnePercentStateFeeApplies,
    DateOnly? ContractStartDate,
    DateOnly? ContractEndDate,
    string? OriginalTerm,
    string? RenewalTerms,
    DateOnly? PurchaseOrderStartDate,
    DateOnly? PurchaseOrderEndDate,
    string? PurchaseOrderNumber,
    decimal? PurchaseOrderAmount,
    Guid? PurchaseOrderMediaId,
    string? PurchaseOrderFileName,
    /// <summary>The GCS rate card, in the personnel-level list's own order.</summary>
    IReadOnlyList<RemsPersonnelRateView> PersonnelRates,
    /// <summary>Where uploading the purchase order to the Maconomy job has got to.</summary>
    RemsMaconomyDocumentView? PurchaseOrderMaconomyDocument = null);

/// <summary>
/// One line of a GCS engagement's rate card. The level is the <c>REMS.PersonnelLevel</c> code, with its
/// label beside it so a level since retired from the list still reads; the rate is null where the reader
/// may not see money.
/// </summary>
public sealed record RemsPersonnelRateView(string PersonnelLevel, string PersonnelLevelLabel, decimal? BillRatePerHour);

/// <summary>
/// Tax engagement detail: fiscal year end, the two due dates (derived from it and then editable), and the
/// snapshot JSON the approver's packet reads.
/// </summary>
public sealed record RemsTaxDetailView(
    Guid Id,
    DateOnly? FiscalYearEnd,
    DateOnly? OriginalDueDate,
    DateOnly? FirstExtensionDueDate,
    string? CalculatedDueDates);

// -------------------- Editing requests --------------------

/// <summary>A postal address input node (all lines optional; null/all-blank clears where allowed).</summary>
public sealed class RemsAddressInput
{
    public string? Street { get; set; }
    public string? AddressLine2 { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public string? StateCode { get; set; }
    public string? Zip { get; set; }
    public string? CountryCode { get; set; }
    public string? CountryName { get; set; }

    /// <summary>Content in any postal line.</summary>
    public bool HasAny =>
        !string.IsNullOrWhiteSpace(Street) || !string.IsNullOrWhiteSpace(AddressLine2)
        || !string.IsNullOrWhiteSpace(City) || !string.IsNullOrWhiteSpace(State)
        || !string.IsNullOrWhiteSpace(Zip);
}

/// <summary>Update the client record (AC-REMS-014).</summary>
public sealed class UpdateRemsClientRequest
{
    public string? Name { get; set; }
    public string? MobileNumber { get; set; }
    public string? ReferralSource { get; set; }
    public string? BillingContactName { get; set; }
    public string? BillingEmail { get; set; }

    // No billing ADDRESS here.
}

/// <summary>Replace an entity's physical/mailing addresses (each null =&gt; remove that address type).</summary>
public sealed class UpdateRemsEntityAddressesRequest
{
    public RemsAddressInput? PhysicalAddress { get; set; }
    public RemsAddressInput? MailingAddress { get; set; }
}

/// <summary>Replace an entity's contacts (AC-REMS-014).</summary>
public sealed class UpdateRemsEntityContactsRequest
{
    public List<RemsEntityContactInput> Contacts { get; set; } = new();
}

/// <summary>A single entity contact input (role + person name/email/phone).</summary>
public sealed class RemsEntityContactInput
{
    public string Role { get; set; } = string.Empty;
    public string? Name { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public bool IsRequired { get; set; }
}

/// <summary>Update an engagement's team, service placement and fee/realization (AC-REMS-014).</summary>
public sealed class UpdateRemsEngagementRequest
{
    public string? Department { get; set; }

    /// <summary>
    /// The service being sold — the SERVICE LINE as the setup form labels it (option-set
    /// <c>REMS.ServiceLine</c> code; the key kept its old name).
    /// </summary>
    public string? ServiceLine { get; set; }

    /// <summary>The job type the engagement is set up from (option-set <c>REMS.JobType</c> code).</summary>
    public string? JobType { get; set; }

    /// <summary>
    /// The client's trade — the INDUSTRY as the setup form labels it (option-set
    /// <c>REMS.Industry</c> code, likewise).
    /// </summary>
    public string? Industry { get; set; }

    public Guid? DepartmentDirectorId { get; set; }
    public Guid? EngagementExecutiveId { get; set; }
    public Guid? BillingManagerId { get; set; }
    public decimal? FirstYearFeeEstimate { get; set; }

    /// <summary>The Assurance department's fee — its own column, not a relabelled fee estimate.</summary>
    public decimal? EngagementFee { get; set; }

    public decimal? RealizationPercentage { get; set; }

    /// <summary>How often the client is billed (option-set <c>REMS.BillingPeriod</c> code).</summary>
    public string? BillingPeriod { get; set; }

    /// <summary>How the client is actually billed, in prose.</summary>
    public string? BillingProcessDescription { get; set; }

    /// <summary>Short plain-text job description, at most 6 characters. Null leaves it alone; empty clears it.</summary>
    public string? JobDescription { get; set; }
}

/// <summary>
/// The engagement update result: the refreshed engagement plus the director the chosen department maps
/// to (prefill hint).
/// </summary>
public sealed record RemsEngagementUpdateResult(RemsEngagementView Engagement, Guid? MappedDepartmentDirectorId);

/// <summary>Link a previously-uploaded media id as the signed client-acceptance form (AC-REMS-014.12).</summary>
public sealed class LinkClientAcceptanceFormRequest
{
    public Guid MediaId { get; set; }
}

/// <summary>Link a previously-uploaded media id as the GCS engagement's purchase-order document.</summary>
public sealed class LinkPurchaseOrderRequest
{
    public Guid MediaId { get; set; }
}

/// <summary>Set the ASSURANCE detail: the client's fiscal year end.</summary>
public sealed class UpdateRemsAuditDetailRequest
{
    public DateOnly? ClientFiscalYearEnd { get; set; }
}

/// <summary>Set the government-audit contract detail (AC-REMS-014.13) and the GCS purchase order.</summary>
public sealed class UpdateRemsGovernmentDetailRequest
{
    public string? ContractNumber { get; set; }
    public bool? FloridaOnePercentStateFeeApplies { get; set; }
    public DateOnly? ContractStartDate { get; set; }
    public DateOnly? ContractEndDate { get; set; }
    public string? OriginalTerm { get; set; }
    public string? RenewalTerms { get; set; }

    /// <summary>The purchase order's dates.</summary>
    public DateOnly? PurchaseOrderStartDate { get; set; }
    public DateOnly? PurchaseOrderEndDate { get; set; }

    // ---- GCS ----
    public string? PurchaseOrderNumber { get; set; }
    public decimal? PurchaseOrderAmount { get; set; }

    /// <summary>The rate card. Null leaves the stored card alone; levels not listed, and lines with no rate, are levels the engagement is not staffed at.</summary>
    public List<RemsPersonnelRateInput>? PersonnelRates { get; set; }
}

/// <summary>One line of the rate card: a <c>REMS.PersonnelLevel</c> code and the hourly rate billed at it.</summary>
public sealed class RemsPersonnelRateInput
{
    public string PersonnelLevel { get; set; } = string.Empty;
    public decimal? BillRatePerHour { get; set; }
}

/// <summary>
/// Set the tax detail: fiscal year end and the two due dates (AC-REMS-014.14).
/// </summary>
public sealed class UpdateRemsTaxDetailRequest
{
    public DateOnly? FiscalYearEnd { get; set; }
    public DateOnly? OriginalDueDate { get; set; }
    public DateOnly? FirstExtensionDueDate { get; set; }
}

// -------------------- Part B: marketing + commission --------------------

/// <summary>Set the engagement marketing tags (AC-REMS-017): at least one REMS marketing option id is required.</summary>
public sealed class SetRemsMarketingRequest
{
    public List<Guid> MarketingMethodIds { get; set; } = new();
}

/// <summary>
/// Set the engagement commission splits (AC-REMS-016): up to three recipients, each &gt; 0 and &lt;=
/// 100, allocating no more than 100% in total.
/// </summary>
public sealed class SetRemsCommissionRequest
{
    public List<RemsCommissionInput> Splits { get; set; } = new();
}

/// <summary>A single commission recipient input.</summary>
public sealed class RemsCommissionInput
{
    public Guid EmployeeId { get; set; }
    public decimal Percentage { get; set; }
}

// -------------------- Shared helpers --------------------

/// <summary>
/// The canonical engagement Department / entity-type codes this WO branches on (seeded in
/// <c>DefaultOptionSets</c>).
/// </summary>
internal static class RemsEngagementCodes
{
    public const string DepartmentAudit = "audit";
    public const string DepartmentTax = "tax";
    public const string DepartmentCas = "cas";
    public const string DepartmentGcs = "gcs";

    /// <summary>Attest work priced for the engagement rather than for its first year.</summary>
    public const string DepartmentAssurance = "assurance";

    /// <summary>The <c>REMS.EntityType</c> code shown as Entity Type = "Government".</summary>
    public const string EntityTypeGovernment = "government";

    public static bool IsAudit(string? department)
        => string.Equals(department, DepartmentAudit, StringComparison.OrdinalIgnoreCase);

    public static bool IsTax(string? department)
        => string.Equals(department, DepartmentTax, StringComparison.OrdinalIgnoreCase);

    public static bool IsCas(string? department)
        => string.Equals(department, DepartmentCas, StringComparison.OrdinalIgnoreCase);

    public static bool IsGcs(string? department)
        => string.Equals(department, DepartmentGcs, StringComparison.OrdinalIgnoreCase);

    public static bool IsAssurance(string? department)
        => string.Equals(department, DepartmentAssurance, StringComparison.OrdinalIgnoreCase);

    /// <summary>The departments asked for a signed client-acceptance form: Audit and Assurance.</summary>
    public static bool RequiresClientAcceptanceForm(string? department)
        => IsAudit(department) || IsAssurance(department);

    /// <summary>
    /// An audit engagement for a government entity — the one that additionally needs a contract
    /// number and the Florida 1% state-fee flag.
    /// </summary>
    public static bool IsGovernmentAudit(string? department, string? entityType)
        => IsAudit(department) && string.Equals(entityType, EntityTypeGovernment, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// The computed tax due-date schedule stored as JSON on
/// <c>REMSEngagementTaxDetail.CalculatedDueDates</c>.
/// </summary>
public sealed record RemsTaxDueDateSet(DateOnly FiscalYearEnd, DateOnly OriginalDueDate, DateOnly ExtendedDueDate);

/// <summary>
/// Derives a simple, documented tax due-date schedule from a fiscal year end: the original return is
/// due on the 15th day of the 4th month following the fiscal year-end month (e.g. FYE 31 Dec =&gt.
/// </summary>
internal static class RemsTaxDueDates
{
    /// <summary>The 15th of the fourth month after the fiscal year end.</summary>
    public static DateOnly OriginalDueFor(DateOnly fiscalYearEnd)
    {
        var monthStart = new DateOnly(fiscalYearEnd.Year, fiscalYearEnd.Month, 1);
        var fourthMonth = monthStart.AddMonths(4);
        return new DateOnly(fourthMonth.Year, fourthMonth.Month, 15);
    }

    /// <summary>Six months after the original due date.</summary>
    public static DateOnly FirstExtensionFor(DateOnly originalDue) => originalDue.AddMonths(6);

    public static RemsTaxDueDateSet Compute(DateOnly fiscalYearEnd)
    {
        var originalDue = OriginalDueFor(fiscalYearEnd);
        return new RemsTaxDueDateSet(fiscalYearEnd, originalDue, FirstExtensionFor(originalDue));
    }

    /// <summary>
    /// The schedule as it should actually be recorded: whatever was typed wins, and the rule fills in
    /// only what was left blank.
    /// </summary>
    public static RemsTaxDueDateSet Effective(DateOnly fiscalYearEnd, DateOnly? originalDue, DateOnly? firstExtension)
    {
        var original = originalDue ?? OriginalDueFor(fiscalYearEnd);
        return new RemsTaxDueDateSet(fiscalYearEnd, original, firstExtension ?? FirstExtensionFor(original));
    }

    public static string ComputeJson(DateOnly fiscalYearEnd)
        => JsonSerializer.Serialize(Compute(fiscalYearEnd), Options);

    public static string EffectiveJson(DateOnly fiscalYearEnd, DateOnly? originalDue, DateOnly? firstExtension)
        => JsonSerializer.Serialize(Effective(fiscalYearEnd, originalDue, firstExtension), Options);

    /// <summary>Reads back a stored schedule.</summary>
    public static RemsTaxDueDateSet? TryDeserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<RemsTaxDueDateSet>(json, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}
