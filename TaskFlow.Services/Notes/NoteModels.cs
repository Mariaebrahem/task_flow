namespace TaskFlow.Services.Notes;

public sealed class NoteListItem
{
    public Guid Id { get; init; }

    public string Title { get; init; } = string.Empty;

    // A short, plain-text excerpt. The full content is only loaded when the
    // editor is opened.
    public string Preview { get; init; } = string.Empty;

    public string? Category { get; init; }

    public string? Color { get; init; }

    public bool IsPinned { get; init; }

    public bool IsArchived { get; init; }

    public DateTime CreatedAt { get; init; }

    public DateTime UpdatedAt { get; init; }
}

public sealed class NoteDetails
{
    public Guid Id { get; init; }

    public string Title { get; init; } = string.Empty;

    public string Content { get; init; } = string.Empty;

    public string? Category { get; init; }

    public string? Color { get; init; }

    public bool IsPinned { get; init; }

    public bool IsArchived { get; init; }

    public DateTime CreatedAt { get; init; }

    public DateTime UpdatedAt { get; init; }
}

// Everything the notes page needs in one round trip.
public sealed class NoteBoard
{
    public IReadOnlyList<NoteListItem> Pinned { get; init; }
        = Array.Empty<NoteListItem>();

    public IReadOnlyList<NoteListItem> Active { get; init; }
        = Array.Empty<NoteListItem>();

    public IReadOnlyList<NoteListItem> Archived { get; init; }
        = Array.Empty<NoteListItem>();

    public IReadOnlyList<string> Categories { get; init; }
        = Array.Empty<string>();

    // Totals ignore the display cap, so the tabs stay truthful.
    public int ActiveCount { get; init; }

    public int ArchivedCount { get; init; }

    public bool ActiveCapped { get; init; }

    public bool ArchivedCapped { get; init; }
}

public enum NoteFailureReason
{
    NotFound,
    Invalid,
    Failed
}

public sealed class NoteResult
{
    public bool Succeeded { get; init; }

    public NoteFailureReason Reason { get; init; }

    public string? Error { get; init; }

    public Guid? Id { get; init; }

    public static NoteResult Success(Guid id) => new()
    {
        Succeeded = true,
        Id = id
    };

    public static NoteResult NotFound() => new()
    {
        Reason = NoteFailureReason.NotFound,
        Error = "The note could not be found."
    };

    public static NoteResult Invalid(string message) => new()
    {
        Reason = NoteFailureReason.Invalid,
        Error = message
    };

    public static NoteResult Failed(string message) => new()
    {
        Reason = NoteFailureReason.Failed,
        Error = message
    };
}
