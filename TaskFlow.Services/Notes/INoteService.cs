namespace TaskFlow.Services.Notes;

// Every method is scoped to the authenticated owner. There is deliberately
// no overload that looks a note up by id alone.
public interface INoteService
{
    Task<NoteBoard> GetBoardAsync(
        string userId,
        string? search,
        string? category,
        bool archived,
        CancellationToken cancellationToken = default);

    Task<NoteDetails?> GetNoteAsync(
        string userId,
        Guid noteId,
        CancellationToken cancellationToken = default);

    Task<NoteResult> CreateAsync(
        string userId,
        string? title,
        string? content,
        string? color,
        string? category,
        bool pinned = false,
        CancellationToken cancellationToken = default);

    Task<NoteResult> UpdateAsync(
        string userId,
        Guid noteId,
        string? title,
        string? content,
        string? color,
        string? category,
        bool? pinned = null,
        CancellationToken cancellationToken = default);

    Task<NoteResult> SetPinnedAsync(
        string userId,
        Guid noteId,
        bool pinned,
        CancellationToken cancellationToken = default);

    Task<NoteResult> SetArchivedAsync(
        string userId,
        Guid noteId,
        bool archived,
        CancellationToken cancellationToken = default);

    Task<NoteResult> DeleteAsync(
        string userId,
        Guid noteId,
        CancellationToken cancellationToken = default);
}
