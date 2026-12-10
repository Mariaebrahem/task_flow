using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskFlow.Services.Notes;
using TaskFlow.Web.Models;

namespace TaskFlow.Web.Controllers;

// Personal Notes are private. The controller never accepts a user id from
// the client; every action derives it from the authenticated identity and
// the service scopes all reads and writes to that owner.
[Authorize]
public sealed class NoteController : Controller
{
    private readonly INoteService _noteService;

    public NoteController(INoteService noteService)
    {
        _noteService = noteService;
    }

    private string? GetCurrentUserId() =>
        User.FindFirstValue(ClaimTypes.NameIdentifier);

    // GET: /Note
    [HttpGet]
    public async Task<IActionResult> Index(
        string? search,
        string? category,
        bool archived = false)
    {
        var userId = GetCurrentUserId();

        if (string.IsNullOrEmpty(userId))
        {
            return Challenge();
        }

        var model = await BuildPageAsync(userId, search, category, archived);

        return View(model);
    }

    // GET: /Note/Board
    // The AJAX list refresh. Returns the same partial the page renders
    // initially, so search and filters never duplicate markup.
    [HttpGet]
    public async Task<IActionResult> Board(
        string? search,
        string? category,
        bool archived = false)
    {
        var userId = GetCurrentUserId();

        if (string.IsNullOrEmpty(userId))
        {
            return Challenge();
        }

        var model = await BuildPageAsync(userId, search, category, archived);

        return PartialView("_NotesBoard", model);
    }

    // GET: /Note/Get/{id}
    // Loads the full note for the editor. Another user's id returns 404 and
    // reveals nothing about the note.
    [HttpGet]
    public async Task<IActionResult> Get(Guid id)
    {
        var userId = GetCurrentUserId();

        if (string.IsNullOrEmpty(userId))
        {
            return Challenge();
        }

        var note = await _noteService.GetNoteAsync(userId, id);

        if (note is null)
        {
            return NotFound();
        }

        return Json(new
        {
            id = note.Id,
            title = note.Title,
            content = note.Content,
            color = note.Color,
            category = note.Category,
            isPinned = note.IsPinned,
            isArchived = note.IsArchived
        });
    }

    // POST: /Note/Save
    // Creates a note when id is empty, updates it otherwise. Validation and
    // ownership live in the service.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(
        Guid? id,
        string? title,
        string? content,
        string? color,
        string? category,
        bool? pinned)
    {
        var userId = GetCurrentUserId();

        if (string.IsNullOrEmpty(userId))
        {
            return Challenge();
        }

        var result = id is { } noteId && noteId != Guid.Empty
            ? await _noteService.UpdateAsync(
                userId, noteId, title, content, color, category, pinned)
            : await _noteService.CreateAsync(
                userId, title, content, color, category, pinned ?? false);

        return Finish(result);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Pin(Guid id, bool pinned = true)
    {
        var userId = GetCurrentUserId();

        if (string.IsNullOrEmpty(userId))
        {
            return Challenge();
        }

        return Finish(await _noteService.SetPinnedAsync(userId, id, pinned));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Archive(Guid id, bool archived = true)
    {
        var userId = GetCurrentUserId();

        if (string.IsNullOrEmpty(userId))
        {
            return Challenge();
        }

        return Finish(await _noteService.SetArchivedAsync(userId, id, archived));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        var userId = GetCurrentUserId();

        if (string.IsNullOrEmpty(userId))
        {
            return Challenge();
        }

        return Finish(await _noteService.DeleteAsync(userId, id));
    }

    private async Task<NotesPageViewModel> BuildPageAsync(
        string userId,
        string? search,
        string? category,
        bool archived)
    {
        var board = await _noteService.GetBoardAsync(
            userId, search, category, archived);

        return new NotesPageViewModel
        {
            Board = board,
            Search = search?.Trim(),
            Category = category?.Trim(),
            ShowArchived = archived
        };
    }

    private IActionResult Finish(NoteResult result)
    {
        if (result.Succeeded)
        {
            return Json(new
            {
                success = true,
                id = result.Id,
                message = "Note saved."
            });
        }

        if (result.Reason == NoteFailureReason.NotFound)
        {
            return NotFound(new
            {
                success = false,
                message = result.Error ?? "The note could not be found."
            });
        }

        if (result.Reason == NoteFailureReason.Invalid)
        {
            return BadRequest(new
            {
                success = false,
                message = result.Error
            });
        }

        return StatusCode(
            StatusCodes.Status500InternalServerError,
            new
            {
                success = false,
                message = result.Error ?? "The note could not be saved."
            });
    }
}
