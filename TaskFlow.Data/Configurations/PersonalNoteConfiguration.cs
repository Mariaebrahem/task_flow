using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskFlow.Data.Entities;

namespace TaskFlow.Data.Configurations;

public class PersonalNoteConfiguration : IEntityTypeConfiguration<PersonalNote>
{
    public void Configure(EntityTypeBuilder<PersonalNote> builder)
    {
        builder.ToTable("PersonalNotes");
        builder.HasKey(note => note.Id);

        builder.Property(note => note.UserId).IsRequired();
        builder.Property(note => note.Title).IsRequired().HasMaxLength(200);
        builder.Property(note => note.Content).IsRequired().HasColumnType("nvarchar(max)");
        builder.Property(note => note.Color).HasMaxLength(20);
        builder.Property(note => note.Category).HasMaxLength(50);
        builder.Property(note => note.IsPinned).IsRequired();
        builder.Property(note => note.IsArchived).IsRequired();
        builder.Property(note => note.CreatedAt).IsRequired();
        builder.Property(note => note.UpdatedAt).IsRequired();

        // Notes are private data, so they go away with their owner instead of
        // blocking account deletion like shared records do.
        builder.HasOne(note => note.User)
            .WithMany(user => user.PersonalNotes)
            .HasForeignKey(note => note.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        // The page always filters by owner first, then by archived/pinned
        // state and sorts by the last update.
        builder.HasIndex(note => new
        {
            note.UserId,
            note.IsArchived,
            note.IsPinned,
            note.UpdatedAt
        });

        builder.HasIndex(note => new { note.UserId, note.UpdatedAt });
        builder.HasIndex(note => new { note.UserId, note.Category });
    }
}
