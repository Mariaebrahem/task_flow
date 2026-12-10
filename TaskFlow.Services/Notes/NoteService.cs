using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data.Context;
using NoteEntity = TaskFlow.Data.Entities.PersonalNote;

namespace TaskFlow.Services.Notes;

public sealed class NoteService : INoteService
{
    private const int MaxTitleLength = 200;
    private const int MaxContentLength = 20000;
    private const int MaxCategoryLength = 50;
    private const int PreviewLength = 180;
    private const int MaxPerSection = 200;
    private const int MaxPinned = 100;

    private readonly ApplicationDbContext _dbContext;

    public NoteService(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    // The projection never returns the full content: cards only need an
    // excerpt, and the editor loads a single note separately.
    private static readonly Expression<Func<NoteEntity, NoteListItem>> ListProjection =
        note => new NoteListItem
        {
            Id = note.Id,
            Title = note.Title,
            Preview = note.Content.Length > PreviewLength
                ? note.Content.Substring(0, PreviewLength)
                : note.Content,
            Category = note.Category,
            Color = note.Color,
            IsPinned = note.IsPinned,
            IsArchived = note.IsArchived,
            CreatedAt = note.CreatedAt,
            UpdatedAt = note.UpdatedAt
        };

    // Every read and write starts here, so a note id owned by someone else
    // simply does not exist for the current user.
    private IQueryable<NoteEntity> Mine(string userId) =>
        _dbContext.PersonalNotes.Where(note => note.UserId == userId);

    public async Task<NoteBoard> GetBoardAsync(
        string userId,
        string? search,
        string? category,
        bool archived,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return new NoteBoard();
        }

        var query = Mine(userId).AsNoTracking();

        var term = search?.Trim();
        if (!string.IsNullOrEmpty(term))
        {
            query = query.Where(note =>
                note.Title.Contains(term) ||
                note.Content.Contains(term));
        }

        var normalizedCategory = category?.Trim();
        if (!string.IsNullOrEmpty(normalizedCategory))
        {
            query = query.Where(note => note.Category == normalizedCategory);
        }

        var categories = await _dbContext.PersonalNotes
            .AsNoTracking()
            .Where(note =>
                note.UserId == userId &&
                note.Category != null &&
                note.Category != string.Empty)
            .Select(note => note.Category!)
            .Distinct()
            .OrderBy(name => name)
            .ToListAsync(cancellationToken);

        var activeCount = await query.CountAsync(
            note => !note.IsArchived, cancellationToken);
        var archivedCount = await query.CountAsync(
            note => note.IsArchived, cancellationToken);

        IReadOnlyList<NoteListItem> pinned = Array.Empty<NoteListItem>();
        IReadOnlyList<NoteListItem> active = Array.Empty<NoteListItem>();
        IReadOnlyList<NoteListItem> archivedItems = Array.Empty<NoteListItem>();
        var activeCapped = false;
        var archivedCapped = false;

        if (archived)
        {
            var items = await query
                .Where(note => note.IsArchived)
                .OrderByDescending(note => note.UpdatedAt)
                .Take(MaxPerSection + 1)
                .Select(ListProjection)
                .ToListAsync(cancellationToken);

            archivedCapped = items.Count > MaxPerSection;
            if (archivedCapped)
            {
                items.RemoveAt(items.Count - 1);
            }

            archivedItems = items;
        }
        else
        {
            pinned = await query
                .Where(note => !note.IsArchived && note.IsPinned)
                .OrderByDescending(note => note.UpdatedAt)
                .Take(MaxPinned)
                .Select(ListProjection)
                .ToListAsync(cancellationToken);

            var items = await query
                .Where(note => !note.IsArchived && !note.IsPinned)
                .OrderByDescending(note => note.UpdatedAt)
                .Take(MaxPerSection + 1)
                .Select(ListProjection)
                .ToListAsync(cancellationToken);

            activeCapped = items.Count > MaxPerSection;
            if (activeCapped)
            {
                items.RemoveAt(items.Count - 1);
            }

            active = items;
        }

        return new NoteBoard
        {
            Pinned = pinned,
            Active = active,
            Archived = archivedItems,
            Categories = categories,
            ActiveCount = activeCount,
            ArchivedCount = archivedCount,
            ActiveCapped = activeCapped,
            ArchivedCapped = archivedCapped
        };
    }

    public async Task<NoteDetails?> GetNoteAsync(
        string userId,
        Guid noteId,
        CancellationToken cancellationToken = default)
    {
        if (noteId == Guid.Empty || string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        return await Mine(userId)
            .AsNoTracking()
            .Where(note => note.Id == noteId)
            .Select(note => new NoteDetails
            {
                Id = note.Id,
                Title = note.Title,
                Content = note.Content,
                Category = note.Category,
                Color = note.Color,
                IsPinned = note.IsPinned,
                IsArchived = note.IsArchived,
                CreatedAt = note.CreatedAt,
                UpdatedAt = note.UpdatedAt
            })
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<NoteResult> CreateAsync(
        string userId,
        string? title,
        string? content,
        string? color,
        string? category,
        bool pinned = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return NoteResult.NotFound();
        }

        var error = NormalizeFields(
            title,
            content,
            color,
            category,
            out var normalizedTitle,
            out var normalizedContent,
            out var normalizedColor,
            out var normalizedCategory);

        if (error is not null)
        {
            return NoteResult.Invalid(error);
        }

        var now = DateTime.UtcNow;

        var note = new NoteEntity
        {
            UserId = userId,
            Title = normalizedTitle,
            Content = normalizedContent,
            Color = normalizedColor,
            Category = normalizedCategory,
            IsPinned = pinned,
            CreatedAt = now,
            UpdatedAt = now
        };

        _dbContext.PersonalNotes.Add(note);

        return await SaveChangesAsync(note.Id, cancellationToken);
    }

    public async Task<NoteResult> UpdateAsync(
        string userId,
        Guid noteId,
        string? title,
        string? content,
        string? color,
        string? category,
        bool? pinned = null,
        CancellationToken cancellationToken = default)
    {
        if (noteId == Guid.Empty || string.IsNullOrWhiteSpace(userId))
        {
            return NoteResult.NotFound();
        }

        var error = NormalizeFields(
            title,
            content,
            color,
            category,
            out var normalizedTitle,
            out var normalizedContent,
            out var normalizedColor,
            out var normalizedCategory);

        if (error is not null)
        {
            return NoteResult.Invalid(error);
        }

        var note = await Mine(userId)
            .SingleOrDefaultAsync(note => note.Id == noteId, cancellationToken);

        if (note is null)
        {
            return NoteResult.NotFound();
        }

        note.Title = normalizedTitle;
        note.Content = normalizedContent;
        note.Color = normalizedColor;
        note.Category = normalizedCategory;

        if (pinned.HasValue)
        {
            note.IsPinned = pinned.Value;
        }

        note.UpdatedAt = DateTime.UtcNow;

        return await SaveChangesAsync(note.Id, cancellationToken);
    }

    public async Task<NoteResult> SetPinnedAsync(
        string userId,
        Guid noteId,
        bool pinned,
        CancellationToken cancellationToken = default)
    {
        if (noteId == Guid.Empty || string.IsNullOrWhiteSpace(userId))
        {
            return NoteResult.NotFound();
        }

        var note = await Mine(userId)
            .SingleOrDefaultAsync(note => note.Id == noteId, cancellationToken);

        if (note is null)
        {
            return NoteResult.NotFound();
        }

        if (note.IsPinned == pinned)
        {
            return NoteResult.Success(note.Id);
        }

        note.IsPinned = pinned;
        note.UpdatedAt = DateTime.UtcNow;

        return await SaveChangesAsync(note.Id, cancellationToken);
    }

    public async Task<NoteResult> SetArchivedAsync(
        string userId,
        Guid noteId,
        bool archived,
        CancellationToken cancellationToken = default)
    {
        if (noteId == Guid.Empty || string.IsNullOrWhiteSpace(userId))
        {
            return NoteResult.NotFound();
        }

        var note = await Mine(userId)
            .SingleOrDefaultAsync(note => note.Id == noteId, cancellationToken);

        if (note is null)
        {
            return NoteResult.NotFound();
        }

        if (note.IsArchived == archived)
        {
            return NoteResult.Success(note.Id);
        }

        note.IsArchived = archived;
        note.UpdatedAt = DateTime.UtcNow;

        return await SaveChangesAsync(note.Id, cancellationToken);
    }

    public async Task<NoteResult> DeleteAsync(
        string userId,
        Guid noteId,
        CancellationToken cancellationToken = default)
    {
        if (noteId == Guid.Empty || string.IsNullOrWhiteSpace(userId))
        {
            return NoteResult.NotFound();
        }

        var note = await Mine(userId)
            .SingleOrDefaultAsync(note => note.Id == noteId, cancellationToken);

        if (note is null)
        {
            return NoteResult.NotFound();
        }

        _dbContext.PersonalNotes.Remove(note);

        return await SaveChangesAsync(note.Id, cancellationToken);
    }

    private static string? NormalizeFields(
        string? title,
        string? content,
        string? color,
        string? category,
        out string normalizedTitle,
        out string normalizedContent,
        out string? normalizedColor,
        out string? normalizedCategory)
    {
        normalizedTitle = title?.Trim() ?? string.Empty;
        normalizedContent = content ?? string.Empty;
        normalizedCategory = string.IsNullOrWhiteSpace(category)
            ? null
            : category.Trim();
        normalizedColor = NoteColors.Normalize(color);

        if (normalizedTitle.Length > MaxTitleLength)
        {
            return $"A note title can be at most {MaxTitleLength} characters.";
        }

        if (normalizedContent.Length > MaxContentLength)
        {
            return $"A note can be at most {MaxContentLength:N0} characters.";
        }

        if (normalizedCategory?.Length > MaxCategoryLength)
        {
            return $"A category can be at most {MaxCategoryLength} characters.";
        }

        if (!NoteColors.IsValid(color))
        {
            return "That note colour is not available.";
        }

        if (normalizedTitle.Length == 0 &&
            string.IsNullOrWhiteSpace(normalizedContent))
        {
            return "Add a title or some content before saving.";
        }

        return null;
    }

    private async Task<NoteResult> SaveChangesAsync(
        Guid noteId,
        CancellationToken cancellationToken)
    {
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            return NoteResult.Success(noteId);
        }
        catch (DbUpdateException)
        {
            return NoteResult.Failed(
                "The note could not be saved. Please try again.");
        }
    }
}
