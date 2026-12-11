using System.Security.Claims;
using EmsPortal.Application.Abstractions.Persistence;
using EmsPortal.Domain.Entities;
using EmsPortal.Shared.Security;

namespace EmsPortal.Api.Security;

/// <summary>
/// Who may read and who may WORK a request's engagement setup — the CSE/industry group on its form
/// and every field of the engagement itself.
/// </summary>
internal static class RemsSetupAccess
{
    /// <summary>
    /// A Super Admin or Tenant Admin, who are exempt from the stage rules so an assignment can be
    /// worked around in an emergency.
    /// </summary>
    public static bool IsElevated(ClaimsPrincipal user)
        => user.IsSuperAdmin() || user.GetRoles().Any(r => string.Equals(r, Roles.TenantAdmin, StringComparison.Ordinal));

    /// <summary>A REMS Admin (or a Super Admin): the operational role that runs the firm's pipeline.</summary>
    public static bool IsRemsAdmin(ClaimsPrincipal user)
        => user.IsSuperAdmin() || user.GetRoles().Any(r => string.Equals(r, Roles.Admin, StringComparison.Ordinal));

    /// <summary>Whose request this is: the person who raised it, or the principal they raised it for.</summary>
    public static bool IsInitiator(RemsRequest rems, Guid me)
        => rems.CreatedById == me || rems.OnBehalfOfUserId == me;

    /// <summary>
    /// WHOSE work this request is, for the purpose of asking what they have delegated: the principal
    /// it was raised for where a delegate raised it, and the person who raised it otherwise.
    /// </summary>
    public static Guid? PrincipalOf(RemsRequest rems) => rems.OnBehalfOfUserId ?? rems.CreatedById;

    /// <summary>Everyone named on the request: its initiator, the CSE on it, and the admin reviewing it.</summary>
    public static bool IsParticipant(RemsRequest rems, Guid me)
        => IsInitiator(rems, me) || rems.Client?.CSEId == me || rems.AdminAssignedToId == me;

    /// <summary>
    /// May complete the intake form for a client who has it and has not answered: the initiator, the CSE
    /// on the request, the REMS Admins and the elevated roles. Corrections after that are the admins'.
    /// </summary>
    public static bool CanCompleteIntake(ClaimsPrincipal user, RemsRequest rems, Guid me)
        => IsElevated(user) || IsRemsAdmin(user) || IsInitiator(rems, me) || rems.Client?.CSEId == me;

    /// <summary>
    /// May READ the setup: the people on the request and the admin roles. By role and not by
    /// rems.engagements.manage, which everybody holds.
    /// </summary>
    public static bool CanRead(ClaimsPrincipal user, RemsRequest rems, Guid me)
        => IsElevated(user) || IsRemsAdmin(user) || IsParticipant(rems, me);

    /// <summary>
    /// Nobody reviews their own request: whoever raised it, or had it raised for them, neither picks it up
    /// nor works it while it is in review. No role is exempt.
    /// </summary>
    public static bool MayReview(RemsRequest rems, Guid me) => !IsInitiator(rems, me);

    /// <summary>The refusal that goes with a failed <see cref="MayReview"/>.</summary>
    public const string OwnRequestReason =
        "You raised this request, so its review is somebody else's. Another user has to pick it up and send it for approval.";

    /// <summary>
    /// May CORRECT a client's submitted intake: the reviewer holding the request, or an admin role — never
    /// the person who raised it while it is in review.
    /// </summary>
    public static bool CanCorrectIntake(ClaimsPrincipal user, RemsRequest rems, Guid me)
    {
        var admin = IsElevated(user) || IsRemsAdmin(user);
        return RemsRequestStatuses.IsWithAdmin(rems.Status!.Value)
            ? MayReview(rems, me) && (admin || rems.AdminAssignedToId == me)
            : admin;
    }

    /// <summary>
    /// May VIEW the request on the read-only page, which is the firm's: open to every signed-in user once
    /// the request has left its draft, and to the setup's readers while it is one.
    /// </summary>
    public static bool CanView(ClaimsPrincipal user, RemsRequest rems, Guid me)
        => !IsDraft(rems) || CanRead(user, rems, me);

    /// <summary>
    /// Whether the reader sees the money on the setup: the fee estimate, the engagement fee, the
    /// realization, the purchase-order amount and the rate card. Everyone with a hand in the request does
    /// (the people named on it, the REMS Admins, the elevated roles), and so does its Department Director,
    /// the one approver the packet shows them to (AC-REMS-019.10). Anyone else reads the setup without them.
    /// </summary>
    public static bool MaySeeFinancials(ClaimsPrincipal user, RemsRequest rems, Guid me)
        => CanRead(user, rems, me) || rems.DepartmentDirectorId == me;

    private static bool IsDraft(RemsRequest rems)
        => rems.Status is null || rems.Status.Value == RemsRequestStatuses.Draft;

    /// <summary>May WRITE the setup: whoever the request is with at this stage.</summary>
    /// <param name="initiatorHasCover"> Whether <see cref="PrincipalOf"/> has any REMS delegation in force today (<c>IRemsDelegationRepository.HasActiveDelegateAsync</c>). Passed in rather than looked up here so this stays a pure rule; a caller with no CSE in play may pass false without querying. </param>
    public static bool CanWork(ClaimsPrincipal user, RemsRequest rems, Guid me, bool initiatorHasCover)
    {
        // In review the initiator stands aside, whatever they hold and whatever role they have.
        if (RemsRequestStatuses.IsWithAdmin(rems.Status!.Value) && !MayReview(rems, me))
        {
            return false;
        }

        if (IsElevated(user))
        {
            return true;
        }

        if (RemsRequestStatuses.IsWithInitiator(rems.Status!.Value))
        {
            return IsInitiator(rems, me)
                || (rems.Client?.CSEId == me && (initiatorHasCover || !RemsRequestStatuses.IsRework(rems.Status!.Value)))
                || (IsRemsAdmin(user) && (rems.Status!.Value == RemsRequestStatuses.Draft || RemsRequestStatuses.IsRework(rems.Status!.Value)));
        }

        return rems.AdminAssignedToId is { } admin && admin == me;
    }

    /// <summary>
    /// Whether this request's initiator has any REMS delegation in force today — "have they arranged
    /// cover?".
    /// </summary>
    public static async Task<bool> InitiatorHasCoverAsync(
        IRemsDelegationRepository delegations, RemsRequest rems, CancellationToken cancellationToken)
        => PrincipalOf(rems) is { } principal
            && await delegations.HasActiveDelegateAsync(
                principal, DateOnly.FromDateTime(DateTime.UtcNow), cancellationToken);

    /// <summary>
    /// The cover flag for a <see cref="CanWork"/> call, skipping the lookup wherever it cannot change
    /// the answer.
    /// </summary>
    public static Task<bool> CoverForWorkAsync(
        IRemsDelegationRepository delegations, RemsRequest rems, Guid me, CancellationToken cancellationToken)
        => rems.Client?.CSEId == me && RemsRequestStatuses.IsRework(rems.Status!.Value)
            ? InitiatorHasCoverAsync(delegations, rems, cancellationToken)
            : Task.FromResult(false);

    /// <summary>The refusal that goes with a failed <see cref="CanWork"/>, worded for the stage it failed at.</summary>
    public static string WorkDeniedReason(RemsRequest rems, Guid? me = null)
        => RemsRequestStatuses.IsRework(rems.Status!.Value)
            ? "This request has been returned to the person who raised it. Only they, or a COP Admin, can work its engagement setup — the CSE can take it on only where the initiator has named a delegate."
            : RemsRequestStatuses.IsWithInitiator(rems.Status!.Value)
            ? "This request is with the person who raised it; only they (or the CSE named on it), or a COP Admin, can work its engagement setup."
            : me is { } caller && !MayReview(rems, caller)
                ? OwnRequestReason
            : rems.AdminAssignedToId is null
                ? "This request is waiting for pickup. Pick it up from COP Review to work its engagement setup."
                : "This request is being reviewed by somebody else; only they can work its engagement setup.";
}
