using System.Net.Mail;
using EmsPortal.Api.Models.Rems;
using FluentValidation.Results;

namespace EmsPortal.Api.Validators.Rems;

/// <summary>
/// Validates a <see cref="RemsFormPayloadV1"/> against the FULL entity-type rules
/// (AC-REMS-011.1/2/3, AC-REMS-024.8).
/// </summary>
public sealed class RemsFormPayloadValidator
{
    public const string Individual = "individual";
    public const string Government = "government";

    /// <summary>
    /// Whether the form asks for billing information. Off for now: the mailing address is the billing
    /// address, so none is owed and blocks already on a client pass unchecked. The browser's half is
    /// <c>SHOW_BILLING_INFORMATION</c> in <c>WEB/src/modules/rems/remsFeatureFlags.js</c>.
    /// </summary>
    public static readonly bool AsksBillingInformation = false;

    /// <summary>How many places a client may be invoiced at.</summary>
    public const int MaxBillingAddresses = 10;

    /// <summary>How many other people one individual client may declare on their return.</summary>
    public const int MaxAdditionalIndividuals = 10;

    // The business FAMILY: the kinds of business THF onboards are asked for exactly the same things.
    public const string Business = "business";
    public const string NotForProfit = "not_for_profit";
    public const string Insurance = "insurance";
    public const string Commercial = "commercial";

    /// <summary>A trust or a decedent's estate.</summary>
    public const string TrustEstate = "trust_estate";

    private static readonly HashSet<string> BusinessGroups =
        new(StringComparer.Ordinal) { Business, NotForProfit, Insurance, Commercial, TrustEstate };

    /// <summary>True for any industry group that asks the business questions.</summary>
    public static bool IsBusinessGroup(string? entityType)
        => entityType is not null && BusinessGroups.Contains(entityType);

    /// <summary>
    /// The entity types whose contacts must carry a phone number as well as a name and an email: a trust
    /// or estate on every contact it gives, a government body on any it chooses to give. Mirrored by
    /// <c>contactPhoneRequired</c> in <c>WEB/src/modules/rems/remsContactRoles.js</c>.
    /// </summary>
    public static bool RequiresContactPhone(string? entityType)
        => entityType is TrustEstate or Government;

    /// <summary>
    /// Which business-family contacts are required. The family shares its questions, not its rules: a
    /// commercial client owes only a primary contact, the rest a financial one too.
    /// </summary>
    private static bool RequiresFinancialContact(string entityType) => entityType != Commercial;

    public ValidationResult Validate(RemsFormPayloadV1? payload, string entityType)
    {
        var failures = new List<ValidationFailure>();

        if (payload is null)
        {
            failures.Add(new ValidationFailure("payload", "No form data was supplied."));
            return new ValidationResult(failures);
        }

        // ---- Common ----
        // An individual is a person and is asked for a first and a last name; a business or government body is
        // asked for the one name it has.
        if (entityType == Individual)
        {
            RequireField(failures, "clientFirstName", payload.ClientFirstName, "First name is required.");
            RequireField(failures, "clientLastName", payload.ClientLastName, "Last name is required.");
            // …and what IS typed has to read as a name. An individual client becomes a Person record under
            // exactly these two boxes. See PersonNames, which the browser mirrors.
            RequireName(failures, "clientFirstName", payload.ClientFirstName, "First name");
            RequireName(failures, "clientLastName", payload.ClientLastName, "Last name");
            LimitSuffix(failures, "clientSuffix", payload.ClientSuffix);
            if ((payload.ClientMiddleName?.Trim().Length ?? 0) > 100)
            {
                failures.Add(new ValidationFailure("clientMiddleName", "A middle name is at most 100 characters."));
            }
        }
        else if (string.IsNullOrWhiteSpace(payload.ClientName))
        {
            failures.Add(new ValidationFailure("clientName", "Client name is required."));
        }

        // The physical address always.
        RequireAddress(failures, "physicalAddress", payload.PhysicalAddress);
        if (!payload.MailingSameAsPhysical)
        {
            RequireAddress(failures, "mailingAddress", payload.MailingAddress);
        }

        // Billing: who each invoice is for, and where it goes.
        if (payload.BillingAddresses.Count > MaxBillingAddresses)
        {
            failures.Add(new ValidationFailure(
                "billingAddresses", $"Give at most {MaxBillingAddresses} billing blocks."));
        }

        if (AsksBillingInformation)
        {
            if (payload.EffectiveBillingAddresses.Count == 0)
            {
                failures.Add(new ValidationFailure(
                    "billingAddresses",
                    "Billing information is required — give a name, an email address and an address for the invoice."));
            }

            // A trust or estate gives a phone number for whoever its invoice is addressed to; nobody else has to.
            var billingPhone = entityType == TrustEstate;
            for (var i = 0; i < payload.BillingAddresses.Count; i++)
            {
                ValidateBillingAddress(failures, $"billingAddresses[{i}]", payload.BillingAddresses[i], billingPhone);
            }
        }

        // Optional like the rest of the spouse block, but checked when given — a mistyped address is
        // worse than a blank one, since nobody finds out until someone tries to use it.
        if (!string.IsNullOrWhiteSpace(payload.SpouseEmail) && !IsEmail(payload.SpouseEmail))
        {
            failures.Add(new ValidationFailure("spouseEmail", "Spouse email is not a valid email address."));
        }

        // ---- Entity-type role rules ----
        // Normalized, so a payload written before the business roles were renamed is validated on the answers
        // it actually carries rather than failing for three contacts it gave under the old keys.
        var roles = payload.EffectiveRoles;
        // if/else rather than a switch: the business branch matches a FAMILY of codes, not one literal.
        if (entityType == Individual)
        {
            // No contact roles at all.
            if (payload.AdditionalIndividuals.Count > MaxAdditionalIndividuals)
            {
                failures.Add(new ValidationFailure(
                    "additionalIndividuals", $"Give at most {MaxAdditionalIndividuals} people here."));
            }

            for (var i = 0; i < payload.AdditionalIndividuals.Count; i++)
            {
                var individual = payload.AdditionalIndividuals[i];
                // A block somebody opened and left empty is a change of mind, not an answer — the browser
                // drops those on the way out, and one that arrives anyway is not worth nine complaints.
                if (individual is not { HasAny: true })
                {
                    continue;
                }

                ValidateAdditionalIndividual(failures, $"additionalIndividuals[{i}]", individual);
            }
        }
        else if (IsBusinessGroup(entityType))
        {
            // The EIN is asked but no longer required of anyone (since October 2026).
            var phone = RequiresContactPhone(entityType);

            // A trust or estate must be reachable by phone, not only at the locked email.
            if (entityType == TrustEstate)
            {
                RequireField(failures, "mobileNumber", payload.MobileNumber, "Phone number is required.");
            }

            RequireRole(failures, "roles.primaryContact", roles.PrimaryContact, phone);
            if (RequiresFinancialContact(entityType))
            {
                RequireRole(failures, "roles.financialContact", roles.FinancialContact, phone);
            }
            else
            {
                OptionalRole(failures, "roles.financialContact", roles.FinancialContact, phone);
            }
            OptionalRole(failures, "roles.otherContact", roles.OtherContact, phone);
            // Trust and Estate only, and optional — but still shape-checked. Unconditional like the
            // retired roles: an answer already given survives a change of entity type.
            OptionalRole(failures, "roles.trustEstateContact", roles.TrustEstateContact, phone);
        }
        else if (entityType == Government)
        {
            // Neither contact is owed, but one that is started has to be finished, phone included.
            OptionalRole(failures, "roles.financeDirector", roles.FinanceDirector, requirePhone: true);
            OptionalRole(failures, "roles.otherContact", roles.OtherContact, requirePhone: true);
        }
        else
        {
            failures.Add(new ValidationFailure("entityType", $"Unsupported entity type '{entityType}'."));
        }

        // ---- Billing contacts ----
        // Neither `roles.billingContact` nor `additionalBillingContacts` is validated any more.

        // ---- Contract details ----
        // Each pair of dates has to run forwards. Checked whenever both ends were given, whatever the
        // entity type: the answers survive a change of type, and a backwards pair is wrong under any.
        RequireOrdered(
            failures, "contractEndDate", payload.ContractStartDate, payload.ContractEndDate,
            "The Contract End Date cannot be before the Contract Start Date.");
        RequireOrdered(
            failures, "poEndDate", payload.PoStartDate, payload.PoEndDate,
            "The Purchase Order End Date cannot be before the Purchase Order Start Date.");

        // ---- Additional entities ----
        // Each row is another of the client's businesses for the firm to set up separately.
        if (entityType != Individual)
        {
            for (var i = 0; i < payload.RelatedEntities.Count; i++)
            {
                var related = payload.RelatedEntities[i];
                RequireField(
                    failures, $"relatedEntities[{i}].fullName", related.FullName,
                    "A client / entity name is required for each additional entity.");

                if (string.IsNullOrWhiteSpace(related.EmailAddress))
                {
                    failures.Add(new ValidationFailure(
                        $"relatedEntities[{i}].emailAddress", "An email address is required for each additional entity."));
                }
                else if (!IsEmail(related.EmailAddress))
                {
                    failures.Add(new ValidationFailure(
                        $"relatedEntities[{i}].emailAddress", "Email is not a valid email address."));
                }
            }
        }

        return new ValidationResult(failures);
    }

    /// <summary>
    /// A required address must carry the whole standard block except line 2: country, state, city,
    /// address line 1 and zip code.
    /// </summary>
    private static void RequireAddress(List<ValidationFailure> failures, string prefix, RemsAddressPayload? address)
    {
        if (address is null)
        {
            failures.Add(new ValidationFailure(
                prefix, "A complete address is required (country, state, city, address line 1, zip code)."));
            return;
        }

        // Country is keyed on the ISO code, not the display name — that is what the client's cascade binds
        // and what the state / city lists below it are resolved from.
        RequireField(failures, $"{prefix}.countryCode", address.CountryCode, "Country is required.");
        RequireField(failures, $"{prefix}.state", address.State, "State / Province is required.");
        RequireField(failures, $"{prefix}.city", address.City, "City is required.");
        RequireField(failures, $"{prefix}.street", address.Street, "Address Line 1 is required.");
        RequireField(failures, $"{prefix}.zip", address.Zip, "Zip Code is required.");
    }

    /// <summary>A billing block the client has started.</summary>
    private static void ValidateBillingAddress(
        List<ValidationFailure> failures, string prefix, RemsAddressPayload? address, bool requirePhone)
    {
        if (address is null || !address.HasAnyContent)
        {
            return;
        }

        RequireAddress(failures, prefix, address);

        RequireField(failures, $"{prefix}.firstName", address.FirstName, "First name is required.");
        RequireField(failures, $"{prefix}.lastName", address.LastName, "Last name is required.");
        RequireName(failures, $"{prefix}.firstName", address.FirstName, "First name");
        RequireName(failures, $"{prefix}.lastName", address.LastName, "Last name");
        LimitSuffix(failures, $"{prefix}.suffix", address.Suffix);

        if (string.IsNullOrWhiteSpace(address.Email))
        {
            failures.Add(new ValidationFailure($"{prefix}.email", "Email Address is required."));
        }
        else if (!IsEmail(address.Email))
        {
            failures.Add(new ValidationFailure($"{prefix}.email", "Email is not a valid email address."));
        }

        if (requirePhone)
        {
            RequireField(failures, $"{prefix}.phone", address.Phone, "Phone number is required.");
        }
    }

    /// <summary>One of the other people on an individual's return.</summary>
    private static void ValidateAdditionalIndividual(
        List<ValidationFailure> failures, string prefix, RemsAdditionalIndividualPayload individual)
    {
        RequireField(failures, $"{prefix}.type", individual.Type, "A type is required (spouse, child or other).");
        RequireField(
            failures, $"{prefix}.filingType", individual.FilingType,
            "A filing type is required (joint or individual).");
        RequireField(failures, $"{prefix}.firstName", individual.FirstName, "First name is required.");
        RequireField(failures, $"{prefix}.lastName", individual.LastName, "Last name is required.");
        RequireName(failures, $"{prefix}.firstName", individual.FirstName, "First name");
        RequireName(failures, $"{prefix}.lastName", individual.LastName, "Last name");
        LimitSuffix(failures, $"{prefix}.suffix", individual.Suffix);
        RequireField(
            failures, $"{prefix}.billingPreference", individual.BillingPreference,
            "A billing preference is required.");

        if (string.IsNullOrWhiteSpace(individual.Email))
        {
            failures.Add(new ValidationFailure($"{prefix}.email", "Email Address is required."));
        }
        else if (!IsEmail(individual.Email))
        {
            failures.Add(new ValidationFailure($"{prefix}.email", "Email is not a valid email address."));
        }

        // Billing NAMES are no longer required, because the form no longer asks for them: the invoice for this
        // person's return is addressed to this person.
        RequireName(failures, $"{prefix}.billingFirstName", individual.BillingFirstName, "Billing first name");
        RequireName(failures, $"{prefix}.billingLastName", individual.BillingLastName, "Billing last name");
    }

    /// <summary>
    /// A required role must carry a first name, a last name and a valid email, and a phone number where
    /// the entity type asks for one (<see cref="RequiresContactPhone"/>).
    /// </summary>
    private static void RequireRole(
        List<ValidationFailure> failures, string prefix, RemsRolePayload? role, bool requirePhone = false)
    {
        if (role is null || !role.HasAny)
        {
            failures.Add(new ValidationFailure(
                prefix, requirePhone ? "This contact is required (name, email and phone)." : "This contact is required (name and email)."));
            return;
        }

        ValidateRoleFields(failures, prefix, role, requirePhone);
    }

    /// <summary>
    /// An optional role is unvalidated when omitted, but must be complete once the client starts
    /// filling it in.
    /// </summary>
    private static void OptionalRole(
        List<ValidationFailure> failures, string prefix, RemsRolePayload? role, bool requirePhone = false)
    {
        if (role is not null && role.HasAny)
        {
            ValidateRoleFields(failures, prefix, role, requirePhone);
        }
    }

    /// <summary>A contact is a first name, a last name and a valid email — and a phone, where asked.</summary>
    private static void ValidateRoleFields(
        List<ValidationFailure> failures, string prefix, RemsRolePayload role, bool requirePhone)
    {
        if (requirePhone)
        {
            RequireField(failures, $"{prefix}.phone", role.Phone, "Phone number is required.");
        }

        var preSplit = string.IsNullOrWhiteSpace(role.FirstName)
            && string.IsNullOrWhiteSpace(role.LastName)
            && !string.IsNullOrWhiteSpace(role.Name);
        if (!preSplit)
        {
            RequireField(failures, $"{prefix}.firstName", role.FirstName, "First name is required.");
            RequireField(failures, $"{prefix}.lastName", role.LastName, "Last name is required.");
            RequireName(failures, $"{prefix}.firstName", role.FirstName, "First name");
            RequireName(failures, $"{prefix}.lastName", role.LastName, "Last name");
        }
        LimitSuffix(failures, $"{prefix}.suffix", role.Suffix);

        if (string.IsNullOrWhiteSpace(role.Email))
        {
            failures.Add(new ValidationFailure($"{prefix}.email", "Email is required."));
        }
        else if (!IsEmail(role.Email))
        {
            failures.Add(new ValidationFailure($"{prefix}.email", "Email is not a valid email address."));
        }
    }

    private static void RequireField(List<ValidationFailure> failures, string property, string? value, string message)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            failures.Add(new ValidationFailure(property, message));
        }
    }

    /// <summary>The end of a date pair may not precede its start; either end blank is nothing to check.</summary>
    private static void RequireOrdered(
        List<ValidationFailure> failures, string property, DateOnly? start, DateOnly? end, string message)
    {
        if (start is { } from && end is { } to && to < from)
        {
            failures.Add(new ValidationFailure(property, message));
        }
    }

    /// <summary>The value must read as a person's name where one was given.</summary>
    private static void RequireName(List<ValidationFailure> failures, string property, string? value, string label)
    {
        if (PersonNames.Issue(value, label) is { } issue)
        {
            failures.Add(new ValidationFailure(property, issue));
        }
    }

    /// <summary>A suffix, when one is given, fits its column. Never required: most people have none.</summary>
    private static void LimitSuffix(List<ValidationFailure> failures, string property, string? value)
    {
        if (value is not null && value.Trim().Length > PersonNames.MaxSuffixLength)
        {
            failures.Add(new ValidationFailure(property, $"A suffix is at most {PersonNames.MaxSuffixLength} characters."));
        }
    }

    private static bool IsEmail(string value) => MailAddress.TryCreate(value.Trim(), out _);
}
