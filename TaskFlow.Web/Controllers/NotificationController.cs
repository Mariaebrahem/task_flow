using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskFlow.Services.Notifications;
using TaskFlow.Web.Models;

namespace TaskFlow.Web.Controllers;

[Authorize]
public class NotificationController : Controller
{
    private readonly INotificationService _notificationService;

    public NotificationController(INotificationService notificationService)
    {
        _notificationService = notificationService;
    }

    private string? GetCurrentUserId()
    {
        return User.FindFirstValue(ClaimTypes.NameIdentifier);
    }

    // GET: /Notification
    public async Task<IActionResult> Index()
    {
        var userId = GetCurrentUserId();

        if (string.IsNullOrEmpty(userId))
        {
            return Challenge();
        }

        var items = await _notificationService.GetNotificationsAsync(userId, 100);

        return View(new NotificationListViewModel
        {
            Items = items,
            UnreadCount = items.Count(item => !item.IsRead)
        });
    }

    // POST: /Notification/MarkRead/{id}
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkRead(Guid id)
    {
        var userId = GetCurrentUserId();

        if (string.IsNullOrEmpty(userId))
        {
            return Challenge();
        }

        // The service scopes the update to this user, so another user's
        // notification id is silently ignored.
        await _notificationService.MarkAsReadAsync(id, userId);

        return RedirectToAction(nameof(Index));
    }

    // POST: /Notification/MarkAllRead
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllRead()
    {
        var userId = GetCurrentUserId();

        if (string.IsNullOrEmpty(userId))
        {
            return Challenge();
        }

        await _notificationService.MarkAllAsReadAsync(userId);

        return RedirectToAction(nameof(Index));
    }
}