using System.ComponentModel.DataAnnotations;

namespace TaskFlow.Web.Models;

public sealed class EditTeamViewModel
{
    // Set from the route by the controller, never trusted from the form.
    public Guid Id { get; set; }

    [Required]
    [StringLength(150)]
    [Display(Name = "Team name")]
    public string Name { get; set; } = string.Empty;

    [StringLength(1000)]
    public string? Description { get; set; }

    [Display(Name = "Private team")]
    public bool IsPrivate { get; set; }
}