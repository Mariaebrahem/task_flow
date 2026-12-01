using TaskFlow.Services.Boards.Models;

namespace TaskFlow.Web.Models.Boards;

public sealed class ArchivedBoardListViewModel
{
    public Guid ProjectId { get; init; }

    public Guid? TeamId { get; init; }

    public string ProjectName { get; init; } = string.Empty;

    public IReadOnlyList<ArchivedBoardItem> Boards { get; init; }
        = Array.Empty<ArchivedBoardItem>();
}