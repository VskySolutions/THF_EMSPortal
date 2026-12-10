using EmsPortal.Api.Models.OptionSets;
using EmsPortal.Api.Security;
using EmsPortal.Application.Abstractions.Integrations.Maconomy;
using EmsPortal.Application.Abstractions.OptionSets;
using EmsPortal.Shared.Contracts;
using EmsPortal.Shared.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmsPortal.Api.Controllers;

/// <summary>
/// An option list fed from Maconomy: where it is read from, a Test that changes nothing, and Sync now.
/// For whoever manages the tenant's Maconomy connection (Super Admin and Tenant Admin), always on the
/// caller's own tenant: it is that tenant's connection that reads the values.
/// </summary>
[ApiController]
[Authorize]
[RequirePermission(Permissions.IntegrationsMaconomyManage)]
[Route("/api/option-sets/{id:guid}/maconomy")]
[Produces("application/json")]
[Tags("Option Sets")]
[ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
[ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
public sealed class OptionSetMaconomyController : ControllerBase
{
    private readonly IMaconomyOptionSetSyncService _sync;

    public OptionSetMaconomyController(IMaconomyOptionSetSyncService sync) => _sync = sync;

    /// <summary>Saves the source and whether the list is fed. Switching it on reads Maconomy first and is refused unless values come back.</summary>
    [HttpPut]
    [ProducesResponseType<ApiResponse<OptionSetMaconomyResponse>>(StatusCodes.Status200OK)]
    public Task<IActionResult> Save(Guid id, [FromBody] SaveOptionSetMaconomyRequest body, CancellationToken cancellationToken)
        => RunAsync(async tenant =>
        {
            var set = await _sync.SaveSourceAsync(tenant, id, ToInput(body), cancellationToken);
            return set is null
                ? NotFoundList()
                : Ok(ApiResponseFactory.Success(OptionSetMaconomyResponse.From(set, tenant), "Maconomy source saved."));
        });

    /// <summary>The rows Maconomy returns for the source in the body, and what a sync would do with them. Saves nothing.</summary>
    [HttpPost("test")]
    [ProducesResponseType<ApiResponse<OptionSetMaconomyTestResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status502BadGateway)]
    public Task<IActionResult> Test(Guid id, [FromBody] SaveOptionSetMaconomyRequest body, CancellationToken cancellationToken)
        => RunAsync(async tenant =>
        {
            var preview = await _sync.PreviewAsync(tenant, id, ToInput(body), cancellationToken);
            return preview is null
                ? NotFoundList()
                : Ok(ApiResponseFactory.Success(
                    new OptionSetMaconomyTestResponse(preview.Rows, preview.ToDeactivate, preview.Problem), "Maconomy values read."));
        });

    /// <summary>Brings the list in step now. A failed read changes no value; the answer says so and the list records it.</summary>
    [HttpPost("sync")]
    [ProducesResponseType<ApiResponse<OptionSetMaconomySyncResponse>>(StatusCodes.Status200OK)]
    public Task<IActionResult> Sync(Guid id, CancellationToken cancellationToken)
        => RunAsync(async tenant =>
        {
            var result = await _sync.SyncAsync(tenant, id, scheduled: false, cancellationToken);
            return result is null
                ? NotFoundList()
                : Ok(ApiResponseFactory.Success(
                    new OptionSetMaconomySyncResponse(
                        result.Succeeded, result.Changed, result.Summary, result.Changes,
                        OptionSetMaconomyResponse.From(result.Set, tenant)),
                    result.Succeeded ? "List synced from Maconomy." : "The list was not synced."));
        });

    private async Task<IActionResult> RunAsync(Func<Guid, Task<IActionResult>> action)
    {
        if (User.GetActiveTenantId() is not { } tenant)
        {
            return StatusCode(StatusCodes.Status403Forbidden, ApiResponseFactory.Forbidden("No active tenant for the caller."));
        }
        try
        {
            return await action(tenant);
        }
        catch (OptionSetException ex)
        {
            return BadRequest(ApiResponseFactory.Error(ApiErrorCodes.ValidationFailed, ex.Code, ex.Message));
        }
        catch (MaconomyException ex)
        {
            return ex.Failure == MaconomyFailure.NotConfigured
                ? Conflict(ApiResponseFactory.Error(ApiErrorCodes.MaconomyNotConfigured, "Maconomy is not connected.", ex.Message))
                : StatusCode(StatusCodes.Status502BadGateway, ApiResponseFactory.Error(
                    ex.Failure is MaconomyFailure.AuthFailed or MaconomyFailure.TokenRejected
                        ? ApiErrorCodes.MaconomyAuthFailed
                        : ApiErrorCodes.MaconomyUnavailable,
                    "Maconomy did not answer the request.", ex.Message));
        }
    }

    private static MaconomyOptionSourceInput ToInput(SaveOptionSetMaconomyRequest body)
        => new(body.IsMaconomyOption, body.Container, body.ValueField, body.TextField, body.Restriction);

    private NotFoundObjectResult NotFoundList() => NotFound(ApiResponseFactory.NotFound("Option list not found."));
}
