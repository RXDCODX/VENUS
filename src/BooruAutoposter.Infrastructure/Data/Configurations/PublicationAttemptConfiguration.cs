using Venera.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Venera.Infrastructure.Data.Configurations;

public class PublicationAttemptConfiguration : IEntityTypeConfiguration<PublicationAttempt>
{
    public void Configure(EntityTypeBuilder<PublicationAttempt> builder)
    {
        builder.ToTable("publication_attempt");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.StartedAt).HasColumnType("timestamptz");
        builder.Property(x => x.FinishedAt).HasColumnType("timestamptz");
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.TelegramErrorCode).HasMaxLength(128);
        builder.Property(x => x.ErrorMessage).HasMaxLength(4000);
        builder.Property(x => x.TelegramMessageId).HasMaxLength(64);
        builder.Property(x => x.RequestId).HasMaxLength(128);
        builder.HasIndex(x => new { x.PublicationId, x.AttemptNumber }).IsUnique();
    }
}
