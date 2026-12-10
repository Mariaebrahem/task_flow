using TaskFlow.Services.Notes;

namespace TaskFlow.Web.Models;

public sealed class NotesPageViewModel
{
    public NoteBoard Board { get; init; } = new();

    public string? Search { get; init; }

    public string? Category { get; init; }

    public bool ShowArchived { get; init; }

    public IReadOnlyList<string> Categories => Board.Categories;

    public bool IsFiltered =>
        !string.IsNullOrWhiteSpace(Search) ||
        !string.IsNullOrWhiteSpace(Category);
}
