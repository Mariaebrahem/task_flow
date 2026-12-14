using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskFlow.Services.Tasks;
using TaskFlow.Services.Tasks.Models;
using TaskFlow.Services.Boards;
using TaskFlow.Web.Models.Tasks;
using System.Security.Claims;
using TaskFlow.Services.Tasks.Assignments;
using TaskFlow.Web.Models.Task;
using TaskFlow.Services.Tasks.Comments;
using TaskFlow.Services.Tasks.Subtasks;
using TaskFlow.Services.Tasks.Checklists;
using TaskFlow.Services.Tasks.Labels;
using TaskFlow.Services.Tasks.TimeTracking;
using TaskFlow.Services.Tasks.Assignments.Models;
using TaskFlow.Services.Projects;

namespace TaskFlow.Web.Controllers;

[Authorize]
public class TaskController : Controller
{
    private readonly ITaskService _taskService;
    private readonly IBoardService _boardService;
    private readonly IProjectService _projectService;
    private readonly ITaskAssignmentService _taskAssignmentService;
    private readonly ITaskCommentService _taskCommentService;
    private readonly IChecklistService _checklistService;
    private readonly ISubtaskService _subtaskService;
    private readonly ILabelService _labelService;
    private readonly ITimeTrackingService _timeService;

    public TaskController(
        ITaskService taskService,
        IBoardService boardService,
        IProjectService projectService,
        ITaskAssignmentService taskAssignmentService,
        ITaskCommentService taskCommentService,
        IChecklistService checklistService,
        ISubtaskService subtaskService,
        ILabelService labelService,
        ITimeTrackingService timeService)
    {
        _taskService = taskService;
        _boardService = boardService;
        _projectService = projectService;
        _taskAssignmentService = taskAssignmentService;
        _taskCommentService = taskCommentService;
        _checklistService = checklistService;
        _subtaskService = subtaskService;
        _labelService = labelService;
        _timeService = timeService;
    }

    private string? GetCurrentUserId()
    {
        return User.FindFirstValue(ClaimTypes.NameIdentifier);
    }

    // GET: /Task/Index?boardColumnId=...
    public async Task<IActionResult> Index(Guid boardColumnId)
    {
        var userId = GetCurrentUserId();

        if (string.IsNullOrEmpty(userId))
            return Challenge();

        var tasks = await _taskService.GetTasksAsync(boardColumnId, userId);

        var canCreateTasks = await _taskService.CanCreateTasksAsync(
            boardColumnId,
            userId);

        return View(new TaskListViewModel
        {
            BoardColumnId = boardColumnId,
            CanCreateTasks = canCreateTasks,
            Tasks = tasks
        });
    }

    // GET: /Task/Details/{id}
    public async Task<IActionResult> Details(Guid id, int commentPage = 1, bool modal = false)
    {
        var userId = GetCurrentUserId();

        if (string.IsNullOrEmpty(userId))
            return Challenge();

        var task = await _taskService.GetTaskAsync(id, null, userId);

        if (task == null)
            return NotFound();

        var assignmentDetails =
            await _taskAssignmentService.GetAssignmentDetailsAsync(id, userId);

        if (assignmentDetails == null)
            return NotFound();

        ViewBag.AssignmentDetails = assignmentDetails;
        ViewBag.Comments = await _taskCommentService.GetCommentsAsync(id, userId, commentPage);
        ViewBag.Checklist = await _checklistService.GetAsync(id, userId);
        ViewBag.Subtasks = await _subtaskService.GetAsync(id, userId);
        ViewBag.Labels = await _labelService.GetForTaskAsync(id, userId);
        ViewBag.Time = await _timeService.GetTaskTimeAsync(id, userId);
        ViewBag.IsModal = modal;
        if (modal)
        {
            var board = await _boardService.GetBoardAsync(task.BoardId, task.ProjectId, userId);
            ViewBag.BoardColumns = board?.Columns ?? Array.Empty<TaskFlow.Services.Boards.Models.BoardColumnItem>();
        }

        return modal
            ? PartialView("_TaskDetailsModal", task)
            : View(task);
    }

    // GET: /Task/Create?boardColumnId=... or /Task/Create?projectId=...
    // A project is enough: the default board and its first writable column are
    // chosen automatically, and the form lets the user switch columns.
    [HttpGet]
    public async Task<IActionResult> Create(Guid? boardColumnId, Guid? projectId)
    {
        var userId = GetCurrentUserId();

        if (string.IsNullOrEmpty(userId))
            return Challenge();

        var columnId = boardColumnId.GetValueOrDefault();

        if (columnId == Guid.Empty && projectId.HasValue)
        {
            columnId = await ResolveDefaultColumnAsync(projectId.Value, userId)
                ?? Guid.Empty;

            if (columnId == Guid.Empty)
            {
                // Nothing writable in this project; fall back to the guided
                // picker so the user can see the available boards.
                var project = await _projectService.GetProjectAsync(
                    projectId.Value,
                    null,
                    userId);

                return RedirectToAction("Index", "Dashboard", new
                {
                    setup = "task",
                    workspaceId = project?.WorkspaceId,
                    projectId
                });
            }
        }

        if (columnId == Guid.Empty)
            return RedirectToAction("Index", "Dashboard", new { setup = "task" });

        if (!await _taskService.CanCreateTasksAsync(columnId, userId))
            return Forbid();

        var model = new CreateTaskViewModel
        {
            BoardColumnId = columnId,
            ColumnGroups = await GetColumnGroupsForColumnAsync(columnId, userId)
        };

        return View(model);
    }

    // Finds the first column the user can write to, preferring the project's
    // default board.
    private async Task<Guid?> ResolveDefaultColumnAsync(Guid projectId, string userId)
    {
        var project = await _projectService.GetProjectAsync(projectId, null, userId);

        if (project is null)
            return null;

        var boards = await _boardService.GetBoardsAsync(
            projectId,
            project.TeamId,
            userId);

        foreach (var board in boards
            .OrderByDescending(item => item.IsDefault)
            .ThenBy(item => item.Name))
        {
            var details = await _boardService.GetBoardAsync(
                board.Id,
                projectId,
                userId);

            if (details is null)
                continue;

            foreach (var column in details.Columns.OrderBy(item => item.Position))
            {
                if (await _taskService.CanCreateTasksAsync(column.Id, userId))
                    return column.Id;
            }
        }

        return null;
    }

    private async Task<IReadOnlyList<TaskColumnGroup>> GetColumnGroupsForColumnAsync(
        Guid columnId,
        string userId)
    {
        var context = await _taskService.GetColumnContextAsync(columnId, userId);

        if (context is null)
            return Array.Empty<TaskColumnGroup>();

        return await GetColumnGroupsAsync(context.ProjectId, userId);
    }

    private async Task<IReadOnlyList<TaskColumnGroup>> GetColumnGroupsAsync(
        Guid projectId,
        string userId)
    {
        var project = await _projectService.GetProjectAsync(projectId, null, userId);

        if (project is null)
            return Array.Empty<TaskColumnGroup>();

        var boards = await _boardService.GetBoardsAsync(
            projectId,
            project.TeamId,
            userId);

        var groups = new List<TaskColumnGroup>();

        foreach (var board in boards
            .OrderByDescending(item => item.IsDefault)
            .ThenBy(item => item.Name))
        {
            var details = await _boardService.GetBoardAsync(
                board.Id,
                projectId,
                userId);

            if (details is null)
                continue;

            var columns = new List<TaskColumnOption>();

            foreach (var column in details.Columns.OrderBy(item => item.Position))
            {
                if (await _taskService.CanCreateTasksAsync(column.Id, userId))
                    columns.Add(new TaskColumnOption(column.Id, column.Name));
            }

            if (columns.Count > 0)
                groups.Add(new TaskColumnGroup(board.Name, columns));
        }

        return groups;
    }

    // POST: /Task/Create
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateTaskViewModel model)
    {
        var userId = GetCurrentUserId();

        if (string.IsNullOrEmpty(userId))
            return Challenge();

        if (!ModelState.IsValid)
        {
            model.ColumnGroups = await GetColumnGroupsForColumnAsync(
                model.BoardColumnId,
                userId);

            return View(model);
        }

        var result = await _taskService.CreateTaskAsync(
            model.BoardColumnId,
            userId,
            model.Title,
            model.Description,
            model.Priority,
            model.StartDate,
            model.DueDate,
            model.EstimatedMinutes
        );

        if (!result.Succeeded || !result.TaskId.HasValue)
        {
            ModelState.AddModelError(
                string.Empty,
                result.ErrorMessage ?? "Unable to create the task."
            );

            model.ColumnGroups = await GetColumnGroupsForColumnAsync(
                model.BoardColumnId,
                userId);

            return View(model);
        }

        TempData["SuccessMessage"] = "Task created successfully.";

        var createdTask = await _taskService.GetTaskAsync(
            result.TaskId.Value,
            null,
            userId
        );

        if (createdTask == null)
        {
            return RedirectToAction(
                nameof(Index),
                new { boardColumnId = model.BoardColumnId }
            );
        }

        return RedirectToAction(
            "Details",
            "Board",
            new { id = createdTask.BoardId }
        );
    }

    // GET: /Task/Edit/{id}
    [HttpGet]
    public async Task<IActionResult> Edit(Guid id)
    {
        var userId = GetCurrentUserId();

        if (string.IsNullOrEmpty(userId))
            return Challenge();

        var task = await _taskService.GetTaskAsync(id, null, userId);

        if (task == null)
            return NotFound();

        if (!task.CanEdit)
            return Forbid();

        var model = new EditTaskViewModel
        {
            Id = task.Id,
            BoardColumnId = task.BoardColumnId,
            Title = task.Title,
            Description = task.Description,
            Priority = task.Priority,
            StartDate = task.StartDate,
            DueDate = task.DueDate,
            EstimatedMinutes = task.EstimatedMinutes,
            RowVersionBase64 = Convert.ToBase64String(task.RowVersion)
        };

        return View(model);
    }

    // POST: /Task/Edit
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(EditTaskViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var userId = GetCurrentUserId();

        if (string.IsNullOrEmpty(userId))
            return Challenge();

        byte[]? rowVersion = null;
        if (!string.IsNullOrWhiteSpace(model.RowVersionBase64))
        {
            try
            {
                rowVersion = Convert.FromBase64String(model.RowVersionBase64);
            }
            catch (FormatException)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Invalid form state. Please refresh the page and try again.");
                return View(model);
            }
        }

        var result = await _taskService.UpdateTaskAsync(
            model.Id,
            userId,
            model.Title,
            model.Description,
            model.Priority,
            model.StartDate,
            model.DueDate,
            model.EstimatedMinutes,
            rowVersion
        );

        if (!result.Succeeded)
        {
            if (result.Reason == TaskFailureReason.NotFound)
                return NotFound();

            ModelState.AddModelError(
                string.Empty,
                result.ErrorMessage ?? "The task could not be updated.");

            return View(model);
        }

        TempData["SuccessMessage"] = "Task updated successfully.";

        var updatedTask = await _taskService.GetTaskAsync(
            model.Id,
            null,
            userId
        );

        if (updatedTask == null)
        {
            return RedirectToAction(
                nameof(Index),
                new { boardColumnId = model.BoardColumnId }
            );
        }

        return RedirectToAction(
            "Details",
            "Board",
            new { id = updatedTask.BoardId }
        );
    }

    // POST: /Task/Archive/{id}
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Archive(Guid id)
    {
        var userId = GetCurrentUserId();

        if (string.IsNullOrEmpty(userId))
            return Challenge();

        var task = await _taskService.GetTaskAsync(id, null, userId);

        if (task == null)
            return NotFound();

        var succeeded = await _taskService.ArchiveTaskAsync(id, userId);

        if (!succeeded)
        {
            TempData["ErrorMessage"] =
                "The task could not be archived. You may not have permission to change it.";

            return RedirectToAction(
                "Details",
                "Board",
                new { id = task.BoardId }
            );
        }

        TempData["SuccessMessage"] = "Task archived successfully.";

        return RedirectToAction(
            "Details",
            "Board",
            new { id = task.BoardId }
        );
    }

    // POST: /Task/Delete/{id}
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        var userId = GetCurrentUserId();

        if (string.IsNullOrEmpty(userId))
            return Challenge();

        var task = await _taskService.GetTaskAsync(id, null, userId);

        if (task == null)
            return NotFound();

        var succeeded = await _taskService.DeleteTaskAsync(id, userId);

        if (!succeeded)
        {
            TempData["ErrorMessage"] =
                "The task could not be deleted. You may not have permission to change it.";

            return RedirectToAction(
                "Details",
                "Board",
                new { id = task.BoardId }
            );
        }

        TempData["SuccessMessage"] = "Task deleted successfully.";

        return RedirectToAction(
            "Details",
            "Board",
            new { id = task.BoardId }
        );
    }

    // POST: /Task/UpdateAssignees
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateAssignees(
        UpdateTaskAssigneesViewModel model)
    {
        var userId = GetCurrentUserId();

        if (string.IsNullOrEmpty(userId))
            return Challenge();

        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Invalid assignment information.";

            return RedirectToAction(
                nameof(Details),
                new { id = model.TaskId }
            );
        }

        var success = await _taskAssignmentService.UpdateAssigneesAsync(
            model.TaskId,
            userId,
            model.SelectedUserIds);

        if (!success)
        {
            TempData["Error"] =
                "Unable to update assignments. You may not have permission, or one or more selected users are not eligible.";
        }
        else
        {
            TempData["Success"] =
                "Task assignments updated successfully.";
        }

        return RedirectToAction(
            nameof(Details),
            new { id = model.TaskId }
        );
    }
}