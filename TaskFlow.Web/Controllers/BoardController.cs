
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskFlow.Services.Boards;
using TaskFlow.Services.Projects;
using TaskFlow.Web.Models.Boards;
using TaskFlow.Services.Tasks;
using TaskFlow.Services.Tasks.Assignments;
using TaskFlow.Services.Boards.Models;
namespace TaskFlow.Web.Controllers;

[Authorize]
public sealed class BoardController : Controller
{
    private readonly IBoardService _boardService;
    private readonly ITaskService _taskService;
    private readonly IProjectService _projectService;
    private readonly ITaskAssignmentService _taskAssignmentService;

    public BoardController(
     IBoardService boardService,
     IProjectService projectService,
     ITaskService taskService,
     ITaskAssignmentService taskAssignmentService)
    {
        _boardService = boardService;
        _projectService = projectService;
        _taskService = taskService;
        _taskAssignmentService = taskAssignmentService;
    }

    // ---------------------------------------------------------
    // List boards
    // ---------------------------------------------------------

    [HttpGet]
    public async Task<IActionResult> Index(
        Guid projectId,
        Guid? teamId = null)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
        {
            return Challenge();
        }

        var project = await _projectService.GetProjectAsync(
            projectId,
            teamId,
            userId);

        if (project is null)
        {
            return NotFound();
        }

        var boards = await _boardService.GetBoardsAsync(
            project.Id,
            project.TeamId,
            userId);

        return View(new BoardListViewModel
        {
            ProjectId = project.Id,
            TeamId = project.TeamId,
            ProjectName = project.Name,
            Boards = boards
        });
    }

    // ---------------------------------------------------------
    // Create board - GET
    // ---------------------------------------------------------

    [HttpGet]
    public async Task<IActionResult> Create(
        Guid projectId,
        Guid? teamId = null)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
        {
            return Challenge();
        }

        var project = await _projectService.GetProjectAsync(
            projectId,
            teamId,
            userId);

        if (project is null)
        {
            return NotFound();
        }

        var canManage = await _boardService
            .CanManageProjectBoardsAsync(project.Id, userId);

        if (!canManage)
        {
            return Forbid();
        }

        return View(new CreateBoardViewModel
        {
            ProjectId = project.Id,
            TeamId = project.TeamId
        });
    }

    // ---------------------------------------------------------
    // Create board - POST
    // ---------------------------------------------------------

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        Guid projectId,
        CreateBoardViewModel model,
        Guid? teamId = null)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
        {
            return Challenge();
        }

        var project = await _projectService.GetProjectAsync(
            projectId,
            teamId,
            userId);

        if (project is null)
        {
            return NotFound();
        }

        var canManage = await _boardService
            .CanManageProjectBoardsAsync(project.Id, userId);

        if (!canManage)
        {
            return Forbid();
        }

        if (!ModelState.IsValid)
        {
            model.ProjectId = project.Id;
            model.TeamId = project.TeamId;
            return View(model);
        }

        var result = await _boardService.CreateBoardAsync(
            project.Id,
            project.TeamId,
            userId,
            model.Name,
            model.Description,
            model.IsDefault);

        if (!result.Succeeded || result.BoardId is null)
        {
            ModelState.AddModelError(
                string.Empty,
                result.ErrorMessage ?? "The board could not be created.");

            model.ProjectId = project.Id;
            model.TeamId = project.TeamId;

            return View(model);
        }

        return RedirectToAction(
            nameof(Details),
            new
            {
                id = result.BoardId.Value,
                projectId = project.Id
            });
    }

    // ---------------------------------------------------------
    // Board details
    // ---------------------------------------------------------

    [HttpGet]
    public async Task<IActionResult> Details(
        Guid id,
        Guid? projectId = null)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
        {
            return Challenge();
        }

        var board = await _boardService.GetBoardAsync(
            id,
            projectId,
            userId);

        if (board is null)
        {
            return NotFound();
        }

        var project = await _projectService.GetProjectAsync(
            board.ProjectId,
            null,
            userId);

        if (project is null)
        {
            return NotFound();
        }

        var canManage = await _boardService
            .CanManageProjectBoardsAsync(project.Id, userId);

        var assignmentOptions = await _taskAssignmentService
            .GetBoardAssignmentOptionsAsync(board.Id, userId);

        if (assignmentOptions is null)
        {
            return NotFound();
        }

        var archivedColumns = canManage
            ? await _boardService.GetArchivedColumnsAsync(board.Id, userId)
            : Array.Empty<BoardColumnItem>();

        var tasksByColumn = new Dictionary<Guid, IReadOnlyList<TaskFlow.Services.Tasks.Models.TaskListItem>>();

        var columnsOpenToNewTasks = new HashSet<Guid>();

        foreach (var column in board.Columns)
        {
            var tasks = await _taskService.GetTasksAsync(
                column.Id,
                userId);

            tasksByColumn[column.Id] = tasks;

            if (await _taskService.CanCreateTasksAsync(column.Id, userId))
            {
                columnsOpenToNewTasks.Add(column.Id);
            }
        }

        return View(new BoardDetailsViewModel
        {
            Id = board.Id,
            ProjectId = project.Id,
            TeamId = project.TeamId,
            ProjectName = project.Name,
            Name = board.Name,
            Description = board.Description,
            IsDefault = board.IsDefault,
            CanManage = canManage,
            Columns = board.Columns,
            ArchivedColumns = archivedColumns,
            TasksByColumn = tasksByColumn,
            ColumnsOpenToNewTasks = columnsOpenToNewTasks,
            CanManageAssignments = assignmentOptions.CanManageAssignments,
            AssignmentMembers = assignmentOptions.Members,
            AssigneeIdsByTask = assignmentOptions.AssigneeIdsByTask
        });
    }

    // ---------------------------------------------------------
    // Inline assignment from a board card
    //
    // The service enforces every permission and writes the activity log
    // and notifications in the same transaction.
    // ---------------------------------------------------------

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateTaskAssignees(
        Guid boardId,
        Guid taskId,
        [FromForm] List<string>? selectedUserIds = null)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
        {
            return Challenge();
        }

        var board = await _boardService.GetBoardAsync(boardId, null, userId);

        if (board is null)
        {
            return NotFound();
        }

        var succeeded = await _taskAssignmentService.UpdateAssigneesAsync(
            taskId,
            userId,
            selectedUserIds ?? new List<string>());

        TempData[succeeded ? "SuccessMessage" : "ErrorMessage"] =
            succeeded
                ? "Assignments updated."
                : "You cannot change assignments for this task.";

        return RedirectToAction(nameof(Details), new { id = boardId });
    }

    // ---------------------------------------------------------
    // Archived tasks
    // ---------------------------------------------------------

    [HttpGet]
    public async Task<IActionResult> ArchivedTasks(
        Guid boardId,
        Guid? boardColumnId = null)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
        {
            return Challenge();
        }

        var board = await _boardService.GetBoardAsync(boardId, null, userId);

        if (board is null)
        {
            return NotFound();
        }

        var tasks = await _taskService.GetArchivedTasksAsync(
            boardId,
            boardColumnId,
            userId);

        var columnName = boardColumnId.HasValue
            ? board.Columns
                .FirstOrDefault(column => column.Id == boardColumnId.Value)?.Name
            : null;

        return View(new ArchivedTaskListViewModel
        {
            BoardId = board.Id,
            BoardName = board.Name,
            ProjectId = board.ProjectId,
            BoardColumnId = boardColumnId,
            ColumnName = columnName,
            Tasks = tasks
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RestoreTask(
        Guid id,
        Guid boardId,
        Guid? boardColumnId = null)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
        {
            return Challenge();
        }

        var board = await _boardService.GetBoardAsync(boardId, null, userId);

        if (board is null)
        {
            return NotFound();
        }

        var succeeded = await _taskService.UnarchiveTaskAsync(id, userId);

        TempData[succeeded ? "SuccessMessage" : "ErrorMessage"] = succeeded
            ? "Task restored successfully."
            : "The task could not be restored. You may not have permission to change it.";

        return RedirectToAction(
            nameof(ArchivedTasks),
            new { boardId, boardColumnId });
    }

    // ---------------------------------------------------------
    // Create column
    // ---------------------------------------------------------

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateColumn(
        Guid boardId,
        CreateBoardColumnViewModel model)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
        {
            return Challenge();
        }

        var board = await _boardService.GetBoardAsync(
            boardId,
            null,
            userId);

        if (board is null)
        {
            return NotFound();
        }

        if (!await _boardService.CanManageProjectBoardsAsync(
                board.ProjectId, userId))
        {
            return Forbid();
        }

        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] =
                "Please provide valid column information.";

            return RedirectToAction(
                nameof(Details),
                new { id = boardId });
        }

        var result = await _boardService.CreateColumnAsync(
            boardId,
            userId,
            model.Name,
            model.Description,
            model.WipLimit,
            model.IsCompleted);

        TempData[result.Succeeded ? "SuccessMessage" : "ErrorMessage"] =
            result.Succeeded
                ? "Column created successfully."
                : result.ErrorMessage ?? "The column could not be created.";

        return RedirectToAction(
            nameof(Details),
            new { id = boardId });
    }

    // ---------------------------------------------------------
    // Update column
    // ---------------------------------------------------------

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateColumn(
        Guid boardId,
        UpdateBoardColumnViewModel model)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
        {
            return Challenge();
        }

        var board = await _boardService.GetBoardAsync(
            boardId,
            null,
            userId);

        if (board is null)
        {
            return NotFound();
        }

        if (!board.Columns.Any(column => column.Id == model.ColumnId))
        {
            return NotFound();
        }

        if (!await _boardService.CanManageProjectBoardsAsync(
                board.ProjectId, userId))
        {
            return Forbid();
        }

        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] =
                "Please provide valid column information.";

            return RedirectToAction(
                nameof(Details),
                new { id = boardId });
        }

        var succeeded = await _boardService.UpdateColumnAsync(
            model.ColumnId,
            userId,
            model.Name,
            model.Description,
            model.WipLimit,
            model.IsCompleted);

        TempData[succeeded ? "SuccessMessage" : "ErrorMessage"] =
            succeeded
                ? "Column updated successfully."
                : "The column could not be updated.";

        return RedirectToAction(
            nameof(Details),
            new { id = boardId });
    }

    // ---------------------------------------------------------
    // Reorder columns
    // ---------------------------------------------------------

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReorderColumns(
        Guid boardId,
        [FromForm] List<Guid> orderedColumnIds)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
        {
            return Challenge();
        }

        var board = await _boardService.GetBoardAsync(
            boardId,
            null,
            userId);

        if (board is null)
        {
            return NotFound();
        }

        if (!await _boardService.CanManageProjectBoardsAsync(
                board.ProjectId, userId))
        {
            return Forbid();
        }

        var succeeded = await _boardService.ReorderColumnsAsync(
            boardId,
            userId,
            orderedColumnIds);

        TempData[succeeded ? "SuccessMessage" : "ErrorMessage"] =
            succeeded
                ? "Columns reordered successfully."
                : "The column order could not be updated.";

        return RedirectToAction(
            nameof(Details),
            new { id = boardId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ArchiveColumn(Guid boardId, Guid columnId)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return Challenge();
        }

        var succeeded = await _boardService.ArchiveColumnAsync(columnId, userId);
        TempData[succeeded ? "SuccessMessage" : "ErrorMessage"] =
            succeeded
                ? "Column archived successfully."
                : "The column could not be archived.";

        return RedirectToAction(nameof(Details), new { id = boardId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UnarchiveColumn(Guid boardId, Guid columnId)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return Challenge();
        }

        var succeeded = await _boardService.UnarchiveColumnAsync(columnId, userId);
        TempData[succeeded ? "SuccessMessage" : "ErrorMessage"] =
            succeeded
                ? "Column restored successfully."
                : "The column could not be restored.";

        return RedirectToAction(nameof(Details), new { id = boardId });
    }

    // ---------------------------------------------------------
    // Edit, archive and restore a board
    //
    // The service enforces every permission. GET Edit also checks access
    // so someone who may not manage boards gets the 403 page.
    // ---------------------------------------------------------

    [HttpGet]
    public async Task<IActionResult> Edit(Guid id)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
        {
            return Challenge();
        }

        var board = await _boardService.GetBoardAsync(id, null, userId);

        if (board is null)
        {
            return NotFound();
        }

        if (!await _boardService.CanManageProjectBoardsAsync(
                board.ProjectId, userId))
        {
            return Forbid();
        }

        return View(new EditBoardViewModel
        {
            Id = board.Id,
            Name = board.Name,
            Description = board.Description
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, EditBoardViewModel model)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
        {
            return Challenge();
        }

        // The route decides which board is edited, not the form.
        model.Id = id;

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await _boardService.UpdateBoardAsync(
            id,
            userId,
            model.Name,
            model.Description);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(
                string.Empty,
                result.Error ?? "The board could not be updated.");

            return View(model);
        }

        TempData["SuccessMessage"] = "Board updated successfully.";

        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Archive(
        Guid id,
        Guid projectId,
        Guid? teamId = null)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
        {
            return Challenge();
        }

        var result = await _boardService.ArchiveBoardAsync(id, userId);

        TempData[result.Succeeded ? "SuccessMessage" : "ErrorMessage"] =
            result.Succeeded
                ? "Board archived. You can restore it from Archived boards."
                : result.Error ?? "Unable to archive the board.";

        return RedirectToAction(nameof(Index), new { projectId, teamId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Unarchive(
        Guid id,
        Guid projectId,
        Guid? teamId = null)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
        {
            return Challenge();
        }

        var result = await _boardService.UnarchiveBoardAsync(id, userId);

        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] =
                result.Error ?? "Unable to restore the board.";

            return RedirectToAction(
                nameof(Archived),
                new { projectId, teamId });
        }

        TempData["SuccessMessage"] = "Board restored successfully.";

        return RedirectToAction(nameof(Details), new { id, projectId });
    }

    [HttpGet]
    public async Task<IActionResult> Archived(
        Guid projectId,
        Guid? teamId = null)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
        {
            return Challenge();
        }

        var project = await _projectService.GetProjectAsync(
            projectId,
            teamId,
            userId);

        if (project is null)
        {
            return NotFound();
        }

        // The service only returns boards this user is allowed to restore.
        var boards = await _boardService.GetArchivedBoardsAsync(
            project.Id,
            userId);

        return View(new ArchivedBoardListViewModel
        {
            ProjectId = project.Id,
            TeamId = project.TeamId,
            ProjectName = project.Name,
            Boards = boards
        });
    }


    // ---------------------------------------------------------
    // Current user
    // ---------------------------------------------------------

    // ---------------------------------------------------------
    // Move a task (called by kanban.js with fetch)
    //
    // The anti-forgery token travels in the RequestVerificationToken
    // header. All checks, including the WIP limit, happen in the service.
    // ---------------------------------------------------------

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MoveTask(
        [FromBody] MoveTaskRequest request)
    {
        var userId = GetCurrentUserId();

        if (userId is null)
        {
            return Unauthorized();
        }

        if (request is null)
        {
            return BadRequest(new { error = "The move request was empty." });
        }

        var result = await _boardService.MoveTaskAsync(
            request.TaskId,
            userId,
            request.TargetColumnId,
            request.TargetIndex);

        if (!result.Succeeded)
        {
            return BadRequest(new
            {
                error = result.Error ?? "The task could not be moved."
            });
        }

        return Ok(new { success = true });
    }

    private string? GetCurrentUserId()
    {
        return User.FindFirstValue(ClaimTypes.NameIdentifier);
    }
}
