using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskFlow.Data.Entities;

namespace TaskFlow.Data.Configurations;

public sealed class AiChatMessageConfiguration : IEntityTypeConfiguration<AiChatMessage>
{
    public void Configure(EntityTypeBuilder<AiChatMessage> builder)
    {
        builder.HasKey(message => message.Id);
        builder.Property(message => message.Role).IsRequired().HasMaxLength(20);
        builder.Property(message => message.Content).IsRequired();
        builder.Property(message => message.ExecutedActionsJson);
        builder.Property(message => message.AttachmentsJson);
        builder.Property(message => message.CreatedAt).IsRequired();
        builder.HasIndex(message => new { message.SessionId, message.CreatedAt });
        builder.ToTable(table => table.HasCheckConstraint(
            "CK_AiChatMessages_Role",
            "[Role] IN ('user', 'assistant')"));
    }
}
