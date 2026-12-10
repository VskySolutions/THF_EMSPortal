using System.ComponentModel.DataAnnotations.Schema;
using EmsPortal.Domain.Enums;

namespace EmsPortal.Domain.Entities;

/// <summary>
/// A legal party the firm deals with: a person or an organisation. Created when an initiator names a new
/// client, filled in by the intake form, kept by staff afterwards. Outlives any one <see cref="RemsRequest"/>.
/// </summary>
public class Client : AuditableEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }

    /// <summary>"CL-n" from the client sequence; never reused.</summary>
    public string ClientNumber { get; set; } = string.Empty;
    public ClientStatus Status { get; set; } = ClientStatus.Prospect;

    /// <summary>The person, when the client is an individual. Null for an organisation.</summary>
    public Guid? PersonId { get; set; }
    /// <summary>The organisation's legal name. Null for an individual.</summary>
    public string? LegalName { get; set; }

    /// <summary>REMS.EntityType option. Locked once a request references the client.</summary>
    public Guid? EntityTypeId { get; set; }
    /// <summary>REMS.Industry option.</summary>
    public Guid? IndustryId { get; set; }
    /// <summary>The Client Service Executive who owns the relationship: one per client, read by every request for them.</summary>
    public Guid? CSEId { get; set; }
    /// <summary>The request the CSE was chosen on, which alone may change it. Null when Maconomy named them.</summary>
    public Guid? CSESetByRemsId { get; set; }
    public string? EIN { get; set; }
    public DateOnly? FiscalYearEnd { get; set; }

    /// <summary>The channel the firm uses for this client. Clients may share one.</summary>
    public string? PrimaryEmail { get; set; }
    public string? PrimaryPhone { get; set; }

    /// <summary>The country picked for <see cref="PrimaryPhone"/>, ISO-2 ("CA"): +1 alone cannot tell Canada from the US.</summary>
    public string? PrimaryPhoneCountryCode { get; set; }

    /// <summary>REMS.ReferralSource option, with the free-text detail the form asks for.</summary>
    public Guid? ReferralSourceId { get; set; }
    public string? ReferralSourceDetail { get; set; }

    // ---- Intake: a client fills the form once, and every later request reads it off these ----
    /// <summary>When the intake was completed; null until it is. THE flag a request's Submit for review reads.</summary>
    public DateTime? IntakeSubmittedOnUtc { get; set; }
    /// <summary>The request the intake came in on.</summary>
    public Guid? IntakeSubmittedRemsId { get; set; }
    /// <summary>The user who completed the form for the client; null when the client did.</summary>
    public Guid? IntakeSubmittedByUserId { get; set; }

    // ---- Maconomy ----
    public string? MaconomyCustomerNumber { get; set; }
    public RemsMaconomyCustomerSyncStatus MaconomySyncStatus { get; set; } = RemsMaconomyCustomerSyncStatus.NotSynced;
    public DateTime? MaconomySyncedOnUtc { get; set; }
    public string? MaconomySyncError { get; set; }
    // The contact company made for the client, ahead of its customer and under the same number. Kept as soon
    // as Maconomy has it, so a second attempt does not make a second company.
    public string? MaconomyContactCompanyNumber { get; set; }
    // The customer is in Maconomy but the contact persons under its contact company are still to be added.
    public bool IsMaconomyContactSyncPending { get; set; }

    // ---- Navigations ----
    public Person? Person { get; set; }
    public OptionSetItem? EntityType { get; set; }
    public OptionSetItem? Industry { get; set; }
    public User? CSE { get; set; }
    public OptionSetItem? ReferralSource { get; set; }
    public ICollection<ClientAddress> Addresses { get; set; } = new List<ClientAddress>();
    public ICollection<ClientContact> Contacts { get; set; } = new List<ClientContact>();
    public ICollection<ClientRelationship> Relationships { get; set; } = new List<ClientRelationship>();
    public ICollection<ClientContract> Contracts { get; set; } = new List<ClientContract>();
    public ICollection<RemsRequest> Requests { get; set; } = new List<RemsRequest>();

    /// <summary>The person's display name or the organisation's legal name; not a column.</summary>
    [NotMapped]
    // Surname first for a person (the computed ClientDisplayName the lists sort on), the legal name for an organisation.
    public string DisplayName => Person is { } person
        ? (person.ClientDisplayName.Length > 0 ? person.ClientDisplayName : person.DisplayName)
        : LegalName ?? string.Empty;

    [NotMapped]
    public bool IsOrganisation => PersonId is null;

    /// <summary>Whether the client has completed the intake form, on any request: they are not sent it again.</summary>
    [NotMapped]
    public bool IsIntakeOnFile => IntakeSubmittedOnUtc is not null;

    /// <summary>Whether this client is a Maconomy customer; the directory, not the row, then holds the name and contact.</summary>
    [NotMapped]
    public bool IsMaconomyClient => !string.IsNullOrWhiteSpace(MaconomyCustomerNumber);

    /// <summary>The Maconomy customer card, hydrated from the directory on read; never stored.</summary>
    [NotMapped]
    public MaconomyClientDetails? Maconomy { get; set; }

    /// <summary>What to call the client: the Maconomy card's name for a linked customer, the row's name otherwise.</summary>
    [NotMapped]
    public string ClientName => IsMaconomyClient
        ? Maconomy?.Name ?? (DisplayName.Length > 0 ? DisplayName : MaconomyPlaceholderName(MaconomyCustomerNumber!))
        : DisplayName;

    /// <summary>What stands in for the name while Maconomy cannot be read: the one thing the portal does hold.</summary>
    public static string MaconomyPlaceholderName(string customerNumber) => $"Maconomy client {customerNumber.Trim()}";

    [NotMapped]
    public string? ClientEmail => IsMaconomyClient ? Maconomy?.Email ?? PrimaryEmail : PrimaryEmail;

    [NotMapped]
    public string? ClientPhone => IsMaconomyClient ? Maconomy?.Phone ?? PrimaryPhone : PrimaryPhone;
}
