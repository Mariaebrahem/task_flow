using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskFlow.Data.Enums;
using TaskFlow.Services.Invitations;
using TaskFlow.Services.Invitations.Models;
using TaskFlow.Web.Models;

namespace TaskFlow.Web.Controllers;

[Authorize]
public sealed class InvitationController : Controller
{
    private readonly IInvitationService _invitationService;

    public InvitationController(IInvitationService invitationService)
    {
        _invitationService = invitationService;
    }

    private string? GetCurrentUserId()
    {
        return User.FindFirstValue(ClaimTypes.NameIdentifier);
    }

    // GET: /Invitation
    public async Task<IActionResult> Index()
    {
        var userId = GetCurrentUserId();

        if (string.IsNullOrEmpty(userId))
        {
            return Challenge();
        }

        // Keep the displayed status honest even if the reminder worker has
        // not run yet. This only touches this user's pending rows.
        await _invitationService.ExpireOverdueAsync(userId);

        var invitations = await _invitationService.GetInvitationsAsync(userId);

        return View(new InvitationListViewModel
        {
            Invitations = invitations,
            Pending = invitations
                .Where(invitation =>
                    invitation.IsPending && !invitation.IsExpired)
                .ToList(),
            History = invitations
                .Where(invitation =>
                    !invitation.IsPending || invitation.IsExpired)
                .ToList()
        });
    }

    // POST: /Invitation/Accept/{id}
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Accept(Guid id, string? returnUrl = null)
    {
        var userId = GetCurrentUserId();

        if (string.IsNullOrEmpty(userId))
        {
            return Challenge();
        }

        var result = await _invitationService.AcceptAsync(id, userId);

        if (!result.Succeeded)
        {
            TempData["Error"] = result.Error ?? "Unable to accept the invitation.";

            return RedirectToAction(nameof(Index));
        }

        TempData["Success"] = "Invitation accepted. You now have access.";

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return LocalRedirect(returnUrl);
        }

        return RedirectToResource(result);
    }

    // POST: /Invitation/Decline/{id}
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Decline(Guid id, string? returnUrl = null)
    {
        var userId = GetCurrentUserId();

        if (string.IsNullOrEmpty(userId))
        {
            return Challenge();
        }

        var result = await _invitationService.DeclineAsync(id, userId);

        if (!result.Succeeded)
        {
            TempData["Error"] = result.Error ?? "Unable to decline the invitation.";

            return RedirectToAction(nameof(Index));
        }

        TempData["Success"] = "Invitation declined. No access was granted.";

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return LocalRedirect(returnUrl);
        }

        return RedirectToAction(nameof(Index));
    }

    // POST: /Invitation/Cancel/{id}
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(Guid id, string? returnUrl = null)
    {
        var userId = GetCurrentUserId();

        if (string.IsNullOrEmpty(userId))
        {
            return Challenge();
        }

        var result = await _invitationService.CancelAsync(id, userId);

        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded
            ? "Invitation cancelled."
            : result.Error ?? "Unable to cancel the invitation.";

        return RedirectToLocal(returnUrl, nameof(Index));
    }

    // POST: /Invitation/Resend/{id}
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Resend(Guid id, string? returnUrl = null)
    {
        var userId = GetCurrentUserId();

        if (string.IsNullOrEmpty(userId))
        {
            return Challenge();
        }

        var result = await _invitationService.ResendAsync(id, userId);

        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded
            ? "Invitation resent."
            : result.Error ?? "Unable to resend the invitation.";

        return RedirectToLocal(returnUrl, nameof(Index));
    }

    private IActionResult RedirectToResource(InvitationActionResult result)
    {
        if (result.ResourceType is null || result.ResourceId is null)
        {
            return RedirectToAction(nameof(Index));
        }

        return result.ResourceType switch
        {
            InvitationResourceType.Team => RedirectToAction(
                "Details",
                "Team",
                new { id = result.ResourceId }),
            InvitationResourceType.Project => RedirectToAction(
                "Details",
                "Project",
                new { id = result.ResourceId }),
            _ => RedirectToAction(
                "Details",
                "Workspace",
                new { id = result.ResourceId })
        };
    }

    private IActionResult RedirectToLocal(string? returnUrl, string fallbackAction)
    {
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return LocalRedirect(returnUrl);
        }

        return RedirectToAction(fallbackAction);
    }
}
