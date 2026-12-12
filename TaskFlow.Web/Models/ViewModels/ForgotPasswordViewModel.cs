using System.ComponentModel.DataAnnotations;

namespace TaskFlow.Web.Models.ViewModels;

public sealed class ForgotPasswordViewModel
{
    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;
}
