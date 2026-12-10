namespace TaskFlow.Data.Entities;

// A private productivity note. Every note belongs to exactly one user and
// is never shared with workspaces, teams, projects or other members.
public class PersonalNote
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string UserId { get; set; } = string.Empty;

    // Optional: a note can be content-only and still be valid.
    public string Title { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;

    public bool IsPinned { get; set; }

    public bool IsArchived { get; set; }

    // A short colour token (sand, sun, coral...) rather than a raw colour,
    // so the palette stays consistent with the rest of the product.
    public string? Color { get; set; }

    public string? Category { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ApplicationUser User { get; set; } = null!;
}
