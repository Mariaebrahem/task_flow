using TaskFlow.Data.Enums;

namespace TaskFlow.Services.Tasks.Search;

public enum DueFilter { Any = 0, Overdue = 1, Today = 2, ThisWeek = 3, NoDate = 4 }
public enum StateFilter { Open = 0, Done = 1, All = 2 }
public enum AssigneeMode { Any = 0, Me = 1, Unassigned = 2, Person = 3 }
public enum TaskSort { Manual = 0, DueDate = 1, Priority = 2, Created = 3, Title = 4 }

public class TaskSearchFilter
{
    public string? Text { get; set; }
    public AssigneeMode Assignee { get; set; }
    public string? AssigneeUserId { get; set; }
    public TaskPriority? Priority { get; set; }
    public Guid? LabelId { get; set; }
    public DueFilter Due { get; set; }
    public StateFilter State { get; set; } = StateFilter.Open;
    public Guid? ColumnId { get; set; }
    public TaskSort Sort { get; set; }
    public bool Descending { get; set; }
    public int Page { get; set; } = 1;
}

public class TaskSearchRow
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string BoardName { get; set; } = string.Empty;
    public string ColumnName { get; set; } = string.Empty;
    public TaskPriority Priority { get; set; }
    public DateTime? DueDate { get; set; }
    public bool IsCompleted { get; set; }
    public IReadOnlyList<string> Assignees { get; set; } = Array.Empty<string>();
    public IReadOnlyList<(string Name, string Color)> Labels { get; set; }
        = Array.Empty<(string, string)>();
}

public class OptionItem
{
    public string Value { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
}

public class TaskSearchResult
{
    public Guid ProjectId { get; set; }
    public string ProjectName { get; set; } = string.Empty;
    public Guid? BoardId { get; set; }
    public string? BoardName { get; set; }
    public IReadOnlyList<TaskSearchRow> Rows { get; set; } = Array.Empty<TaskSearchRow>();
    public int TotalCount { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalPages => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));

    public IReadOnlyList<OptionItem> People { get; set; } = Array.Empty<OptionItem>();
    public IReadOnlyList<OptionItem> Labels { get; set; } = Array.Empty<OptionItem>();
    public IReadOnlyList<OptionItem> Columns { get; set; } = Array.Empty<OptionItem>();
}
