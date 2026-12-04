using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;
using AllTech.Merchants.Implementation.DTOs;
using AllTech.Merchants.Implementation.Interfaces;
using AllTech.Merchants.Implementation.Services;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;
using AllTech.Shared.Routing;

namespace AllTech.Merchants.Api.Controllers;

/// <summary>
/// Admin read, review, and onboarding decision APIs (MR-01 to MR-08).
/// Protected by fine-grained permissions ("merchants.view", "merchants.approve", "merchants.edit").
/// </summary>
[Route(ApiRoutes.AdminMerchants)]
public class AdminMerchantsController(
    IMerchantAdminService adminService, IMerchantService merchantService,
    MerchantRegistrationEventHub registrationEventHub) : BaseApiController
{
    private static readonly JsonSerializerOptions EventJsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// MR-01: Search and list merchants with multi-attribute filtering, sorting and cursor/offset paging.
    /// </summary>
    [HttpGet]
    [RequiresPermission("merchants.view")]
    public async Task<ActionResult<ApiResponse<AdminPagedResult<AdminMerchantListItemDto>>>> List(
        [FromQuery] AdminMerchantListQuery query,
        CancellationToken cancellationToken)
    {
        var result = await adminService.ListMerchantsAsync(query, cancellationToken);
        return Ok(ApiResponse<AdminPagedResult<AdminMerchantListItemDto>>.Ok(result));
    }

    [HttpGet("notifications/stream")]
    [RequiresPermission("merchants.view")]
    public async Task StreamRegistrationNotifications(CancellationToken cancellationToken)
    {
        Response.StatusCode = StatusCodes.Status200OK;
        Response.ContentType = "text/event-stream";
        Response.Headers.CacheControl = "no-cache, no-store";
        Response.Headers.Append("X-Accel-Buffering", "no");
        var (subscriptionId, reader) = registrationEventHub.Subscribe();
        try
        {
            await Response.StartAsync(cancellationToken);
            var nextEvent = reader.WaitToReadAsync(cancellationToken).AsTask();
            while (!cancellationToken.IsCancellationRequested)
            {
                using var heartbeatCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                var heartbeat = Task.Delay(TimeSpan.FromSeconds(15), heartbeatCancellation.Token);
                var completed = await Task.WhenAny(nextEvent, heartbeat);
                if (completed == heartbeat)
                {
                    await Response.WriteAsync(": keep-alive\n\n", cancellationToken);
                    await Response.Body.FlushAsync(cancellationToken);
                    continue;
                }

                heartbeatCancellation.Cancel();
                if (!await nextEvent)
                {
                    break;
                }

                while (reader.TryRead(out var registrationEvent))
                {
                    var data = JsonSerializer.Serialize(registrationEvent, EventJsonOptions);
                    await Response.WriteAsync($"event: merchant-registered\ndata: {data}\n\n", cancellationToken);
                }

                await Response.Body.FlushAsync(cancellationToken);
                nextEvent = reader.WaitToReadAsync(cancellationToken).AsTask();
            }
        }
        finally
        {
            registrationEventHub.Unsubscribe(subscriptionId);
        }
    }

    /// <summary>
    /// MR-02: Retrieves merchant profile, status, risk tier, hierarchy, and masked contacts.
    /// </summary>
    [HttpGet("{id:guid}")]
    [RequiresPermission("merchants.view")]
    public async Task<ActionResult<ApiResponse<AdminMerchantProfileDto>>> GetProfile(
        Guid id,
        CancellationToken cancellationToken)
    {
        var result = await adminService.GetMerchantProfileAsync(id, cancellationToken);
        return Ok(ApiResponse<AdminMerchantProfileDto>.Ok(result));
    }

    /// <summary>
    /// MR-03: Consolidated review aggregate: business info, owners, beneficial owners, representatives, masked settlement account, checklist, and notes.
    /// </summary>
    [HttpGet("{id:guid}/review")]
    [RequiresPermission("merchants.view")]
    public async Task<ActionResult<ApiResponse<AdminMerchantReviewDetailDto>>> GetReview(
        Guid id,
        CancellationToken cancellationToken)
    {
        var result = await adminService.GetMerchantReviewAsync(id, cancellationToken);
        return Ok(ApiResponse<AdminMerchantReviewDetailDto>.Ok(result));
    }

    /// <summary>
    /// MR-04: Lists compliance document metadata (type, status, scanStatus, expiry, uploadedAt).
    /// </summary>
    [HttpGet("{id:guid}/documents")]
    [RequiresPermission("merchants.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminMerchantDocumentDto>>>> ListDocuments(
        Guid id,
        CancellationToken cancellationToken)
    {
        var result = await adminService.ListMerchantDocumentsAsync(id, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<AdminMerchantDocumentDto>>.Ok(result));
    }

    /// <summary>
    /// MR-05: Generates a 5-minute single-use, HMAC-signed temporary access link for secure document viewing.
    /// </summary>
    [HttpPost("{id:guid}/documents/{docId:guid}/access-links")]
    [RequiresPermission("merchants.view")]
    public async Task<ActionResult<ApiResponse<AdminDocumentAccessLinkDto>>> CreateAccessLink(
        Guid id,
        Guid docId,
        CancellationToken cancellationToken)
    {
        var actorId = CurrentActor?.UserId ?? Guid.Empty;
        var actorEmail = CurrentActor?.Email;
        var result = await adminService.CreateDocumentAccessLinkAsync(id, docId, actorId, actorEmail, RemoteIpAddress, cancellationToken);
        return Ok(ApiResponse<AdminDocumentAccessLinkDto>.Ok(result));
    }

    /// <summary>
    /// MR-05 Download: Secure file stream endpoint guarded by HMAC cryptographic signature and expiration check.
    /// Supports passing the token in the query (?token=) or in the header (X-Document-Token or Authorization: Bearer).
    /// </summary>
    [HttpGet("{id:guid}/documents/{docId:guid}/file")]
    [AllowAnonymous]
    public async Task<IActionResult> DownloadFile(
        Guid id,
        Guid docId,
        [FromQuery] string? token,
        CancellationToken cancellationToken)
    {
        var resolvedToken = token;
        if (string.IsNullOrWhiteSpace(resolvedToken))
        {
            if (Request.Headers.TryGetValue("X-Document-Token", out var headerToken) && !string.IsNullOrWhiteSpace(headerToken))
            {
                resolvedToken = headerToken.ToString();
            }
            else if (Request.Headers.TryGetValue("Authorization", out var authHeader))
            {
                var authStr = authHeader.ToString();
                if (authStr.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                {
                    resolvedToken = authStr["Bearer ".Length..].Trim();
                }
            }
        }

        var (stream, contentType, fileName) = await adminService.DownloadDocumentWithTokenAsync(
            id, docId, resolvedToken ?? string.Empty, RemoteIpAddress, cancellationToken);

        return File(stream, contentType, fileName);
    }

    /// <summary>
    /// MR-06: Compliance reviewer verdict on document (verified/rejected with mandatory reason).
    /// </summary>
    [HttpPut("{id:guid}/documents/{docId:guid}/verification")]
    [RequiresPermission("merchants.approve")]
    public async Task<ActionResult<ApiResponse<AdminMerchantDocumentDto>>> VerifyDocument(
        Guid id,
        Guid docId,
        [FromBody] AdminVerifyDocumentRequest request,
        CancellationToken cancellationToken)
    {
        var reviewerUserId = CurrentActor?.UserId ?? Guid.Empty;
        var reviewerEmail = CurrentActor?.Email;
        var result = await adminService.VerifyDocumentAsync(id, docId, request, reviewerUserId, reviewerEmail, RemoteIpAddress, cancellationToken);
        return Ok(ApiResponse<AdminMerchantDocumentDto>.Ok(result));
    }

    /// <summary>
    /// MR-07: Adds an immutable, insert-only review note by compliance staff.
    /// </summary>
    [HttpPost("{id:guid}/review-notes")]
    [RequiresPermission("merchants.edit")]
    public async Task<ActionResult<ApiResponse<AdminReviewNoteDto>>> AddReviewNote(
        Guid id,
        [FromBody] AdminAddReviewNoteRequest request,
        CancellationToken cancellationToken)
    {
        var reviewerUserId = CurrentActor?.UserId ?? Guid.Empty;
        var reviewerEmail = CurrentActor?.Email;
        var result = await adminService.AddReviewNoteAsync(id, request, reviewerUserId, reviewerEmail, RemoteIpAddress, cancellationToken);
        return Ok(ApiResponse<AdminReviewNoteDto>.Ok(result));
    }

    /// <summary>
    /// MR-08: Decision action - Transitions application from Submitted to UnderReview.
    /// </summary>
    [HttpPost("{id:guid}/start-review")]
    [RequiresPermission("merchants.approve")]
    public async Task<ActionResult<ApiResponse<AdminMerchantDecisionResultDto>>> StartReview(
        Guid id,
        CancellationToken cancellationToken)
    {
        var reviewerUserId = CurrentActor?.UserId ?? Guid.Empty;
        var reviewerEmail = CurrentActor?.Email;
        var result = await adminService.StartReviewAsync(id, reviewerUserId, reviewerEmail, RemoteIpAddress, cancellationToken);
        return Ok(ApiResponse<AdminMerchantDecisionResultDto>.Ok(result));
    }

    /// <summary>
    /// MR-08: Decision action - Transitions application from UnderReview to Remediation with mandatory reason.
    /// </summary>
    [HttpPost("{id:guid}/request-information")]
    [RequiresPermission("merchants.approve")]
    public async Task<ActionResult<ApiResponse<AdminMerchantDecisionResultDto>>> RequestInformation(
        Guid id,
        [FromBody] AdminReviewDecisionRequest request,
        CancellationToken cancellationToken)
    {
        var reviewerUserId = CurrentActor?.UserId ?? Guid.Empty;
        var reviewerEmail = CurrentActor?.Email;
        var result = await adminService.RequestInformationAsync(id, request, reviewerUserId, reviewerEmail, RemoteIpAddress, cancellationToken);
        return Ok(ApiResponse<AdminMerchantDecisionResultDto>.Ok(result));
    }

    /// <summary>
    /// MR-08: Decision action - Approves merchant application and activates the merchant.
    /// </summary>
    [HttpPost("{id:guid}/approve")]
    [RequiresPermission("merchants.approve")]
    public async Task<ActionResult<ApiResponse<AdminMerchantDecisionResultDto>>> Approve(
        Guid id,
        [FromBody] AdminReviewDecisionRequest? request,
        CancellationToken cancellationToken)
    {
        var reviewerUserId = CurrentActor?.UserId ?? Guid.Empty;
        var reviewerEmail = CurrentActor?.Email;
        var result = await adminService.ApproveApplicationAsync(id, request, reviewerUserId, reviewerEmail, RemoteIpAddress, cancellationToken);
        return Ok(ApiResponse<AdminMerchantDecisionResultDto>.Ok(result));
    }

    /// <summary>
    /// MR-08: Decision action - Rejects merchant application with mandatory justification.
    /// </summary>
    [HttpPost("{id:guid}/reject")]
    [RequiresPermission("merchants.approve")]
    public async Task<ActionResult<ApiResponse<AdminMerchantDecisionResultDto>>> Reject(
        Guid id,
        [FromBody] AdminReviewDecisionRequest request,
        CancellationToken cancellationToken)
    {
        var reviewerUserId = CurrentActor?.UserId ?? Guid.Empty;
        var reviewerEmail = CurrentActor?.Email;
        var result = await adminService.RejectApplicationAsync(id, request, reviewerUserId, reviewerEmail, RemoteIpAddress, cancellationToken);
        return Ok(ApiResponse<AdminMerchantDecisionResultDto>.Ok(result));
    }

    /// <summary>
    /// Phase 2 A: Returns authorized staff view of users associated with the specified merchant.
    /// </summary>
    [HttpGet("{id:guid}/users")]
    [RequiresPermission("merchants.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminStaffMerchantUserDto>>>> GetUsers(
        Guid id,
        CancellationToken cancellationToken)
    {
        var result = await adminService.GetMerchantUsersAsync(id, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<AdminStaffMerchantUserDto>>.Ok(result));
    }

    /// <summary>
    /// Phase 2 E: Suspends merchant account operations.
    /// </summary>
    [HttpPost("{id:guid}/suspend")]
    [RequiresPermission("merchants.edit")]
    public async Task<ActionResult<ApiResponse<AdminMerchantDecisionResultDto>>> Suspend(
        Guid id,
        [FromBody] AdminReviewDecisionRequest? request,
        CancellationToken cancellationToken)
    {
        var reviewerUserId = CurrentActor?.UserId ?? Guid.Empty;
        var reviewerEmail = CurrentActor?.Email;
        var result = await adminService.SuspendMerchantAsync(id, request, reviewerUserId, reviewerEmail, RemoteIpAddress, cancellationToken);
        return Ok(ApiResponse<AdminMerchantDecisionResultDto>.Ok(result));
    }

    /// <summary>
    /// Phase 2 E: Reinstates suspended/restricted merchant account to active status.
    /// </summary>
    [HttpPost("{id:guid}/reinstate")]
    [RequiresPermission("merchants.edit")]
    public async Task<ActionResult<ApiResponse<AdminMerchantDecisionResultDto>>> Reinstate(
        Guid id,
        [FromBody] AdminReviewDecisionRequest? request,
        CancellationToken cancellationToken)
    {
        var reviewerUserId = CurrentActor?.UserId ?? Guid.Empty;
        var reviewerEmail = CurrentActor?.Email;
        var result = await adminService.ReinstateMerchantAsync(id, request, reviewerUserId, reviewerEmail, RemoteIpAddress, cancellationToken);
        return Ok(ApiResponse<AdminMerchantDecisionResultDto>.Ok(result));
    }

    /// <summary>
    /// Phase 2 E: Restricts merchant account operations.
    /// </summary>
    [HttpPost("{id:guid}/restrict")]
    [RequiresPermission("merchants.edit")]
    public async Task<ActionResult<ApiResponse<AdminMerchantDecisionResultDto>>> Restrict(
        Guid id,
        [FromBody] AdminReviewDecisionRequest? request,
        CancellationToken cancellationToken)
    {
        var reviewerUserId = CurrentActor?.UserId ?? Guid.Empty;
        var reviewerEmail = CurrentActor?.Email;
        var result = await adminService.RestrictMerchantAsync(id, request, reviewerUserId, reviewerEmail, RemoteIpAddress, cancellationToken);
        return Ok(ApiResponse<AdminMerchantDecisionResultDto>.Ok(result));
    }

    /// <summary>
    /// Phase 2 E: Permanently closes merchant account.
    /// </summary>
    [HttpPost("{id:guid}/close")]
    [RequiresPermission("merchants.edit")]
    public async Task<ActionResult<ApiResponse<AdminMerchantDecisionResultDto>>> Close(
        Guid id,
        [FromBody] AdminReviewDecisionRequest? request,
        CancellationToken cancellationToken)
    {
        var reviewerUserId = CurrentActor?.UserId ?? Guid.Empty;
        var reviewerEmail = CurrentActor?.Email;
        var result = await adminService.CloseMerchantAsync(id, request, reviewerUserId, reviewerEmail, RemoteIpAddress, cancellationToken);
        return Ok(ApiResponse<AdminMerchantDecisionResultDto>.Ok(result));
    }
}