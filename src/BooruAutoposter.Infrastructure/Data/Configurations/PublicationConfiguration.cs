using Venera.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Venera.Infrastructure.Data.Configurations;

public class PublicationConfiguration : IEntityTypeConfiguration<Publication>
{
    public void Configure(EntityTypeBuilder<Publication> builder)
    {
        builder.ToTable("publication");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.ScheduledAt).HasColumnType("timestamptz");
        builder.Property(x => x.ClaimedAt).HasColumnType("timestamptz");
        builder.Property(x => x.ClaimedBy).HasMaxLength(128);
        builder.Property(x => x.LeaseUntil).HasColumnType("timestamptz");
        builder.Property(x => x.PublishedAt).HasColumnType("timestamptz");
        builder.Property(x => x.TelegramChatId).HasMaxLength(64);
        builder.Property(x => x.TelegramMessageId).HasMaxLength(64);
        builder.Property(x => x.NextAttemptAt).HasColumnType("timestamptz");
        builder.Property(x => x.LastErrorCode).HasMaxLength(128);
        builder.Property(x => x.LastErrorMessage).HasMaxLength(4000);
        builder.Property(x => x.CreatedAt).HasColumnType("timestamptz");
        builder.Property(x => x.UpdatedAt).HasColumnType("timestamptz");

        builder.HasIndex(x => new { x.ConfigId, x.CandidateId }).IsUnique();
        builder.HasIndex(x => new { x.Status, x.ScheduledAt });
        builder.HasIndex(x => new { x.Status, x.NextAttemptAt });
        builder.HasIndex(x => new { x.ConfigId, x.Status });
        builder.HasIndex(x => new { x.ClaimedBy, x.LeaseUntil });

        builder.HasMany(x => x.Attempts)
            .WithOne(x => x.Publication)
            .HasForeignKey(x => x.PublicationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
