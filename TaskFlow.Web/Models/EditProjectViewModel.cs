using System.ComponentModel.DataAnnotations;

namespace TaskFlow.Web.Models;

public sealed class EditProjectViewModel : IValidatableObject
{
    // Set from the route by the controller, never trusted from the form.
    public Guid Id { get; set; }

    [Required]
    [StringLength(200)]
    [Display(Name = "Project name")]
    public string Name { get; set; } = string.Empty;

    [StringLength(2000)]
    public string? Description { get; set; }

    [DataType(DataType.Date)]
    [Display(Name = "Start date")]
    public DateTime? StartDate { get; set; }

    [DataType(DataType.Date)]
    [Display(Name = "End date")]
    public DateTime? EndDate { get; set; }

    [Display(Name = "Private project")]
    public bool IsPrivate { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (StartDate.HasValue && EndDate.HasValue && EndDate.Value < StartDate.Value)
        {
            yield return new ValidationResult(
                "End date cannot be before the start date.",
                new[] { nameof(EndDate) });
        }
    }
}