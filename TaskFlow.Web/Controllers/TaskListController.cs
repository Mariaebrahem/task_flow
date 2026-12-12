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
    private readonly ISavedFilterService _savedFilters;

    public TaskListController(
        ITaskSearchService searchService,
        ISavedFilterService savedFilters)
    {
        _searchService = searchService;
        _savedFilters = savedFilters;
    }

    // GET: /TaskList?projectId=...  (savedId applies a saved filter;
    // with no filters at all the default one is applied unless noDefault=true)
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
        Guid? savedId,
        bool noDefault = false,
        int page = 1,
        Guid? boardId = null)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return Challenge();

        TaskSearchFilter? filter = null;

        if (!boardId.HasValue && savedId.HasValue)
        {
            filter = await _savedFilters.GetAsync(projectId, savedId.Value, userId);
        }
        else if (!noDefault && !Request.Query.Keys.Any(k =>
                     !string.Equals(k, "projectId", StringComparison.OrdinalIgnoreCase)))
        {
            filter = await _savedFilters.GetDefaultAsync(projectId, userId);
        }

        filter ??= new TaskSearchFilter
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
            Descending = desc
        };

        filter.Page = page;

        var result = await _searchService.SearchAsync(projectId, userId, filter, boardId);

        if (result is null) return NotFound();

        ViewBag.Filter = filter;
        if (!boardId.HasValue)
            ViewBag.Saved = await _savedFilters.ListAsync(projectId, userId)
                ?? (IReadOnlyList<SavedFilterView>)Array.Empty<SavedFilterView>();

        return View(result);
    }
}
