using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using TaskFlow.Services.Notifications;

namespace TaskFlow.Web.ViewComponents;

public class NotificationBadgeViewComponent : ViewComponent
{
    private readonly INotificationService _notificationService;

    public NotificationBadgeViewComponent(
        INotificationService notificationService)
    {
        _notificationService = notificationService;
    }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var userId = UserClaimsPrincipal
            .FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId))
        {
            return View(0);
        }

        var unread = await _notificationService.GetUnreadCountAsync(userId);

        return View(unread);
    }
}