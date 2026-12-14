namespace TaskFlow.Web.Models.Tasks;

// One selectable column inside a board group on the create-task form.
public sealed record TaskColumnOption(Guid Id, string Name);

// A board and the columns the current user may add tasks to.
public sealed record TaskColumnGroup(
    string BoardName,
    IReadOnlyList<TaskColumnOption> Columns);
