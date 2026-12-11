namespace EmsPortal.Api.Models.Rems;

/// <summary>Create payload for a REMS request (WO-111).</summary>
public sealed class CreateRemsRequestRequest
{
    /// <summary>
    /// Loose reference to an existing client (Person id) when the referral is for a client THF already
    /// has.
    /// </summary>
    public Guid? ExistingClientReferenceId { get; set; }

    /// <summary>The client's name as one string.</summary>
    public string ClientName { get; set; } = string.Empty;

    /// <summary>The name in PARTS, for an individual client.</summary>
    public string? ClientFirstName { get; set; }

    /// <inheritdoc cref="ClientFirstName"/>
    public string? ClientLastName { get; set; }

    /// <summary>The legal name, for an ORGANISATION client — every entity type except Individual.</summary>
    public string? ClientCorporateName { get; set; }

    /// <summary>
    /// The generational suffix on that name — Jr., Sr., II, III, IV — kept out of <see
    /// cref="ClientName"/> so the two can be told apart afterwards.
    /// </summary>
    public string? ClientNameSuffix { get; set; }

    /// <summary>An individual client's middle name. Omitted leaves the record's alone; "" clears it.</summary>
    public string? ClientMiddleName { get; set; }

    /// <summary>Request type (option-set <c>REMS.Type</c> code, e.g. <c>brand_new_client</c>).</summary>
    public string Type { get; set; } = string.Empty;
    public string? Description { get; set; }

    public string? CustomerEmail { get; set; }
    public string? CustomerMobileNumber { get; set; }

    /// <summary>The country picked for <see cref="CustomerMobileNumber"/>, ISO-2 ("CA").</summary>
    public string? CustomerMobileCountryCode { get; set; }

    /// <summary>
    /// The Maconomy customer the client IS, when they were picked from Maconomy. The request then names
    /// that customer by number alone: nothing of the name, email or mobile above is kept, and all three
    /// are read from Maconomy wherever the client is shown.
    /// </summary>
    public string? MaconomyCustomerNumber { get; set; }

    /// <summary>Optional single attachment: a previously-uploaded media id (POST /api/media).</summary>
    public Guid? MediaId { get; set; }

    // No Submit flag and no admin to name.

    /// <summary>
    /// The <c>REMSAdditionalEntity</c> row this request was raised from, when the initiator used the
    /// Create COP action on another business the client named.
    /// </summary>
    public Guid? FromAdditionalEntityId { get; set; }
}

/// <summary>Edit payload for a REMS request (WO-111).</summary>
public sealed class UpdateRemsRequestRequest
{
    public string? Description { get; set; }
    public string? Type { get; set; }
    public string? ClientName { get; set; }

    /// <inheritdoc cref="CreateRemsRequestRequest.ClientFirstName"/>
    public string? ClientFirstName { get; set; }

    /// <inheritdoc cref="CreateRemsRequestRequest.ClientFirstName"/>
    public string? ClientLastName { get; set; }

    /// <inheritdoc cref="CreateRemsRequestRequest.ClientCorporateName"/>
    public string? ClientCorporateName { get; set; }

    /// <summary>The client's generational suffix.</summary>
    public string? ClientNameSuffix { get; set; }

    /// <inheritdoc cref="CreateRemsRequestRequest.ClientMiddleName"/>
    public string? ClientMiddleName { get; set; }

    public string? CustomerEmail { get; set; }
    public string? CustomerMobileNumber { get; set; }

    /// <inheritdoc cref="CreateRemsRequestRequest.CustomerMobileCountryCode"/>
    public string? CustomerMobileCountryCode { get; set; }
    public Guid? ExistingClientReferenceId { get; set; }

    /// <inheritdoc cref="CreateRemsRequestRequest.MaconomyCustomerNumber"/>
    public string? MaconomyCustomerNumber { get; set; }

    /// <summary>
    /// Takes the request off the existing client it is linked to, so the details sent with it file a
    /// new one. Its own flag because a null <see cref="ExistingClientReferenceId"/> means "leave alone".
    /// </summary>
    public bool ClearExistingClientReference { get; set; }

    // Saving a request cannot re-point who reviews it: an admin gains a request by picking it up and loses
    // it by handing it back, both actions of their own rather than a field somebody else writes on an edit.
}

/// <summary>What is waiting on the caller in each COP list, for the menu.</summary>
public sealed record RemsMenuCounts(int MyRequests, int CopReview, int Approvals);

/// <summary>The requests on a list page whose row-action counts are wanted.</summary>
public sealed class RemsRowActivityCountsRequest
{
    public IReadOnlyList<Guid> Ids { get; set; } = Array.Empty<Guid>();
}

/// <summary>How many conversation messages and email-log entries a request has.</summary>
public sealed record RemsRowActivityCount(Guid RemsId, int Conversation, int Emails);

/// <summary>Attach already-uploaded media to an existing request (POST /api/media first).</summary>
public sealed class AddRemsFilesRequest
{
    public IReadOnlyList<Guid> MediaIds { get; set; } = Array.Empty<Guid>();
}

/// <summary>The Admin's reason for returning a request for rework, and who they are handing it to.</summary>
public sealed class SendBackRemsRequestRequest
{
    /// <summary>Why the setup needs work.</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>
    /// Who owns the rework: <see cref="RemsSendBackTargets.Initiator"/> or <see
    /// cref="RemsSendBackTargets.Cse"/>.
    /// </summary>
    public string? ReturnTo { get; set; }
}

/// <summary>The two people an admin may hand rework to.</summary>
public static class RemsSendBackTargets
{
    public const string Initiator = "initiator";
    public const string Cse = "cse";
}

/// <summary>One return of a request for rework, as history.</summary>
public sealed record RemsSendBackView(
    Guid Id,
    string Reason,
    string? ReturnedBy,
    DateTime ReturnedOnUtc,
    /// <summary>When the initiator handed the revised setup back; null while it is still with them.</summary>
    DateTime? ResolvedOnUtc,
    /// <summary>Who the admin addressed it to, or null on returns made before they were asked to choose.</summary>
    string? ReturnedTo);

/// <summary>A user reference (id + display name) for the assigned admin / CSE columns.</summary>
public sealed record RemsUserRef(Guid Id, string Name);

/// <summary>Another request, by id and number: the one a copy was made from.</summary>
public sealed record RemsRequestRef(Guid Id, string RemsNumber);

/// <summary>Which row actions the caller may perform on a request (drives the dashboard action menu).</summary>
public sealed record RemsRowActions(
    bool CanView,
    bool CanEdit,
    /// <summary>The caller may claim this request as its reviewing admin.</summary>
    bool CanPickUp,
    bool CanDelete,
    /// <summary>The caller may raise a new request from this one's engagement setup.</summary>
    bool CanCopy = false,
    /// <summary>A Tenant Admin or Super Admin may put a request somebody else holds back in the queue.</summary>
    bool CanRelease = false,
    /// <summary>The caller raised this request (or had it raised for them), so its review is somebody else's.</summary>
    bool IsOwnRequest = false,
    /// <summary>The caller holds an admin role (Admin, Tenant Admin, Super Admin): the reach a permission no longer tells apart.</summary>
    bool IsAdminRole = false);

/// <summary>Dashboard list row for a REMS request (WO-111).</summary>
public sealed record RemsRequestRow(
    Guid Id,
    string RemsNumber,
    /// <summary>
    /// The client's name as it reads — "Smith John Jr." for a person, the legal name for an
    /// organisation.
    /// </summary>
    string ClientName,
    /// <summary>The generational particle, so the Client column can draw it in bold at the end of the name.</summary>
    string? ClientNameSuffix,
    string Type,
    DateTime CreatedOnUtc,
    string Status,
    // The Admin Pool renders these under the client name and lets you filter on them (its `contact` filter
    // searches exactly these two columns server-side).
    string? CustomerEmail,
    string? CustomerMobileNumber,
    RemsUserRef? AssignedAdmin,
    RemsUserRef? Cse,
    string? EntityType,
    string EmsFormState,
    string? ClientSubmissionState,
    // Audit trail, offered as hidden-by-default columns on every list (mirrors RemsRequestDetail).
    string? CreatedBy,
    string? UpdatedBy,
    DateTime UpdatedOnUtc,
    RemsRowActions Actions,
    /// <summary>Set when the client is a Maconomy customer.</summary>
    string? MaconomyCustomerNumber = null,
    /// <summary>Where posting the client to Maconomy has got to; null on a request whose client is not posted.</summary>
    RemsMaconomySyncView? MaconomySync = null,
    /// <summary>Where posting the engagement to Maconomy as a job has got to.</summary>
    RemsMaconomyJobSyncView? MaconomyJobSync = null,
    /// <summary>The request this one was copied from, when it was made with Copy.</summary>
    RemsRequestRef? CopiedFrom = null,
    /// <summary>The request reused the client's intake on file instead of sending its own form: there is no email log to read.</summary>
    bool IntakeReused = false,
    /// <summary>When the intake form was emailed to the client; null when it never was.</summary>
    DateTime? InviteSentOnUtc = null,
    /// <summary>The engagement's department (REMS.Department code); null until the setup names one.</summary>
    string? Department = null);

/// <summary>An attached file on a request detail (linked media).</summary>
public sealed record RemsFileRef(
    Guid Id,
    Guid MediaId,
    string? FileName,
    string? MimeType,
    long? FileSize,
    string? Url,
    /// <summary>Where uploading the file to Maconomy has got to; null while there is nothing to say.</summary>
    RemsMaconomyDocumentView? Maconomy = null);

/// <summary>Full REMS request detail (WO-111).</summary>
public sealed record RemsRequestDetail(
    Guid Id,
    string RemsNumber,
    string? Description,
    /// <summary>The client's name as it reads — the suffix after the requested name.</summary>
    string ClientName,
    /// <summary>The generational particle, so a cell can draw it in bold at the end of the name.</summary>
    string? ClientNameSuffix,
    /// <summary>An individual client's middle name, null when they have none.</summary>
    string? ClientMiddleName,
    /// <summary>
    /// The name in PARTS, which is how the form asks for it: two boxes for an individual, one for an
    /// organisation.
    /// </summary>
    string? ClientFirstName,
    string? ClientLastName,
    string? ClientCorporateName,
    string Type,
    string Status,
    string? CustomerEmail,
    string? CustomerMobileNumber,
    Guid? ExistingClientReferenceId,
    // The Person master record this request's client is.
    Guid? ClientPersonId,
    RemsUserRef? AssignedAdmin,
    RemsUserRef? Cse,
    string? EntityType,
    string EmsFormState,
    string? ClientSubmissionState,
    IReadOnlyList<RemsFileRef> Files,
    RecordAudit Audit,
    RemsRowActions Actions,
    /// <summary>Whether the send-back dialog may offer the CSE as the person to hand the rework to.</summary>
    bool CanSendBackToCse,
    /// <summary>
    /// The client's own intake link, for copying — non-null only while it is theirs to follow: the
    /// form has been sent and they have not answered yet.
    /// </summary>
    string? ClientFormLink,
    /// <summary>Set when the client is a Maconomy customer: their name, email and mobile above are Maconomy's, read by this number.</summary>
    string? MaconomyCustomerNumber = null,
    /// <summary>The client is a Maconomy customer and Maconomy could not be read, so the name is a stand-in and the contact details are missing.</summary>
    bool MaconomyUnavailable = false,
    /// <summary>Where posting the client to Maconomy has got to; null on a request whose client is not posted.</summary>
    RemsMaconomySyncView? MaconomySync = null,
    /// <summary>Where posting the engagement to Maconomy as a job has got to.</summary>
    RemsMaconomyJobSyncView? MaconomyJobSync = null,
    /// <summary>The request this one was copied from, when it was made with Copy.</summary>
    RemsRequestRef? CopiedFrom = null,
    /// <summary>
    /// Submit for review is offered: a draft the caller may finish, handed to the admins without a form
    /// because its client's intake is on file (or on its way in on another request).
    /// </summary>
    bool CanSubmitForReview = false,
    /// <summary>Why the offered Submit for review is not possible yet: the client's intake is not in yet.</summary>
    string? SubmitForReviewBlockedReason = null,
    /// <summary>Submit to Client is offered: a draft the caller may finish, for a client the form has to go to.</summary>
    bool CanSendToClient = false,
    /// <summary>The client's intake on file, from whichever request it came in on; null for a client who has not filled it.</summary>
    RemsIntakeOnFileView? IntakeOnFile = null,
    /// <summary>The request reused that intake instead of sending its own form: nothing was emailed, there is nothing to remind.</summary>
    bool IntakeReused = false,
    /// <summary>The intake form has been emailed to the client on this request.</summary>
    bool FormSent = false,
    /// <summary>The form is out with the client, unanswered, and THIS caller may complete it for them.</summary>
    bool CanCompleteIntake = false,
    /// <summary>The user who completed this request's form for the client; null when the client did.</summary>
    string? IntakeCompletedBy = null,
    /// <summary>The country picked for the client's phone number, ISO-2 ("CA"); null when none was.</summary>
    string? CustomerMobileCountryCode = null,
    /// <summary>This request cannot choose the CSE: Maconomy names them, or another request for the client chose them.</summary>
    bool IsCseLocked = false,
    /// <summary>The engagement setup is this caller's to work at this stage (RemsSetupAccess.CanWork).</summary>
    bool CanWork = false,
    /// <summary>Why it is not, worded for the stage; null when it is, or once the request is frozen.</summary>
    string? WorkDeniedReason = null,
    /// <summary>This caller may correct the client's submitted intake.</summary>
    bool CanCorrectIntake = false,
    /// <summary>An existing Maconomy customer with no intake on file: no form is sent and there is none to show.</summary>
    bool IntakeNotNeeded = false);

/// <summary>A client's intake on file: when it was completed, on which request, and by whom if not the client.</summary>
public sealed record RemsIntakeOnFileView(
    DateTime SubmittedOnUtc,
    Guid? RemsId,
    string? RemsNumber,
    string? CompletedBy);

/// <summary>A client-lookup result (WO-111).</summary>
public sealed record RemsClientLookupItem(
    /// <summary>The client's record. Null for a Maconomy customer no request has named yet.</summary>
    Guid? Id,
    /// <summary>The name as it reads — "Smith John Jr." for a person, the legal name for an organisation.</summary>
    string Name,
    string? Email,
    string? Phone,
    string? Suffix,
    /// <summary>
    /// The name in PARTS, so picking a result can fill the three boxes a person's name is asked in
    /// rather than making the browser split a joined string and guess where the split was.
    /// </summary>
    string FirstName,
    string LastName,
    /// <summary>The legal name, for an organisation.</summary>
    string? CorporateName,
    /// <summary>Which of the two this is.</summary>
    bool IsOrganisation,
    /// <summary>
    /// The REMS.EntityType code the client's record holds, which a request for them is filed under. Null
    /// for an organisation no intake form has classified yet.
    /// </summary>
    string? EntityType,
    /// <summary>Set for a Maconomy customer: everything above was read from Maconomy by this number.</summary>
    string? MaconomyCustomerNumber = null,
    /// <summary>The REMS.Industry code Maconomy's specification 1 stands for, so the picker can fill the industry in. Null otherwise.</summary>
    string? Industry = null,
    /// <summary>The country picked for <see cref="Phone"/>, ISO-2 ("CA"); null for a Maconomy customer.</summary>
    string? PhoneCountryCode = null,
    /// <summary>The client's CSE: Maconomy's account manager where it names one of the tenant's CSEs, else the one on their record.</summary>
    Guid? CseUserId = null,
    /// <summary>The asking request cannot choose the CSE: Maconomy names them, or another request chose them.</summary>
    bool IsCseLocked = false);

/// <summary>The Maconomy half of the client search.</summary>
public sealed record RemsMaconomyLookup(
    /// <summary><c>ok</c>, <c>notConnected</c> (the tenant has no Maconomy to search) or <c>unavailable</c>.</summary>
    string Status,
    /// <summary>What to tell the person searching when Maconomy could not be asked.</summary>
    string? Note,
    /// <summary>More customers matched than are returned.</summary>
    bool More,
    IReadOnlyList<RemsClientLookupItem> Items);

/// <summary>The three answers <see cref="RemsMaconomyLookup.Status"/> gives.</summary>
public static class RemsMaconomyLookupStatuses
{
    public const string Ok = "ok";
    public const string NotConnected = "notConnected";
    public const string Unavailable = "unavailable";
}

/// <summary>
/// The client already on file that a NEW client's name belongs to — what the save would link to, asked
/// before it is attempted.
/// </summary>
public sealed record RemsClientOnFile(
    /// <summary>The organisation filed under exactly this name, which the save links the request to.</summary>
    RemsClientLookupItem? ByName);

/// <summary>An option in the assign-to-admin dropdown (WO-111).</summary>
public sealed record RemsAdminOption(Guid Id, string Name, string? Email);

/// <summary>
/// The client's own details as a request submits them — the four things that used to be columns on
/// <c>REMS</c> and now live on the client's <c>Person</c>.
/// </summary>
public sealed record ClientDetails(
    string? Name,
    string? Suffix,
    string? Email,
    string? Phone,
    /// <summary>The name in PARTS, for an individual client.</summary>
    string? FirstName = null,
    string? LastName = null,
    /// <summary>The legal name, for an ORGANISATION client.</summary>
    string? CorporateName = null,
    /// <summary>An individual's middle name: null leaves the record's alone, "" clears it.</summary>
    string? MiddleName = null,
    /// <summary>The country picked for <see cref="Phone"/>, ISO-2.</summary>
    string? PhoneCountryCode = null)
{
    /// <summary>Whether these details describe a company rather than a human.</summary>
    public bool IsOrganisation => !string.IsNullOrWhiteSpace(CorporateName);
}
