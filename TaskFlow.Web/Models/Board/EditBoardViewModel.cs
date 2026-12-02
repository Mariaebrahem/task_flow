using System.ComponentModel.DataAnnotations;

namespace TaskFlow.Web.Models.Boards;

public sealed class EditBoardViewModel
{
    // Set from the route by the controller, never trusted from the form.
    public Guid Id { get; set; }

    [Required]
    [StringLength(150)]
    [Display(Name = "Board name")]
    public string Name { get; set; } = string.Empty;

    [StringLength(1000)]
    public string? Description { get; set; }
}