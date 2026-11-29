using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskFlow.Data.Enums;
using TaskFlow.Services.Tasks.Search;

namespace TaskFlow.Web.Controllers;

[Authorize]
public class TaskListController : Controller
{
    private readonly ITaskSearchService _searchService;

    public TaskListController(ITaskSearchService searchService)
    {
        _searchService = searchService;
    }

    // GET: /TaskList?projectId=...&text=...&priority=...
    [HttpGet]
    public async Task<IActionResult> Index(
        Guid projectId,
        string? text,
        AssigneeMode assignee,
        string? assigneeUserId,
        TaskPriority? priority,
        Guid? labelId,
        DueFilter due,
        StateFilter state,
        Guid? columnId,
        TaskSort sort,
        bool desc,
        int page = 1)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return Challenge();

        var filter = new TaskSearchFilter
        {
            Text = text,
            Assignee = assignee,
            AssigneeUserId = assigneeUserId,
            Priority = priority,
            LabelId = labelId,
            Due = due,
            State = state,
            ColumnId = columnId,
            Sort = sort,
            Descending = desc,
            Page = page
        };

        var result = await _searchService.SearchAsync(projectId, userId, filter);

        if (result is null) return NotFound();

        ViewBag.Filter = filter;

        return View(result);
    }
}