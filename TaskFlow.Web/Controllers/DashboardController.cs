using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskFlow.Services.Dashboard;
using TaskFlow.Web.Models;

namespace TaskFlow.Web.Controllers;

[Authorize]
public class DashboardController : Controller
{
    private readonly IDashboardService _dashboardService;

    public DashboardController(IDashboardService dashboardService)
    {
        _dashboardService = dashboardService;
    }

    // GET: /Dashboard
    public async Task<IActionResult> Index()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId))
        {
            return Challenge();
        }

        // Sequential by design: every call uses the same scoped DbContext.
        var summary = await _dashboardService.GetSummaryAsync(userId);
        var myTasks = await _dashboardService.GetMyTasksAsync(userId);
        var projects = await _dashboardService.GetProjectProgressAsync(userId);

        return View(new DashboardViewModel
        {
            Summary = summary,
            MyTasks = myTasks,
            Projects = projects
        });
    }

    // GET: /Dashboard/ProjectReport/{id}
    public async Task<IActionResult> ProjectReport(Guid id)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId))
        {
            return Challenge();
        }

        var report = await _dashboardService.GetProjectReportAsync(id, userId);

        // Missing, archived and unreadable projects are indistinguishable
        // from the outside.
        if (report is null)
        {
            return NotFound();
        }

        return View(report);
    }
}