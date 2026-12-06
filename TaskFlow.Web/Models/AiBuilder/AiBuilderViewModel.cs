using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;
using TaskFlow.Services.AiBuilder.Models;

namespace TaskFlow.Web.Models.AiBuilder;

public sealed class AiBuilderViewModel
{
    [Display(Name = "وصف المشروع أو الفريق أو الإيميلات")]
    public string? PromptText { get; set; }

    [Display(Name = "صورة الجدول أو قائمة المهام (اختياري)")]
    public IFormFile? ScheduleImage { get; set; }

    public WorkspaceBlueprint? Blueprint { get; set; }
    public string? BlueprintJson { get; set; }
}