using System.ComponentModel.DataAnnotations;

namespace TaskFlow.Web.Models;

public sealed class EditWorkspaceViewModel
{
    // Set from the route by the controller, never trusted from the form.
    public Guid Id { get; set; }

    [Required]
    [StringLength(150)]
    [Display(Name = "Workspace name")]
    public string Name { get; set; } = string.Empty;

    [StringLength(1000)]
    public string? Description { get; set; }
}