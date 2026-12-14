
using System.ComponentModel.DataAnnotations;
using TaskFlow.Data.Enums;

namespace TaskFlow.Web.Models.Tasks;

public class CreateTaskViewModel
{
    public Guid BoardColumnId { get; set; }

    // Boards and columns the current user can create tasks in. Populated on
    // GET and re-populated when the form is returned with validation errors.
    public IReadOnlyList<TaskColumnGroup> ColumnGroups { get; set; }
        = Array.Empty<TaskColumnGroup>();

    [Required]
    [StringLength(200, MinimumLength = 1)]
    public string Title { get; set; } = string.Empty;

    [StringLength(5000)]
    public string? Description { get; set; }

    public TaskPriority Priority { get; set; } = TaskPriority.Medium;

    public DateTime? StartDate { get; set; }

    public DateTime? DueDate { get; set; }

    [Range(1, int.MaxValue)]
    public int? EstimatedMinutes { get; set; }
}
