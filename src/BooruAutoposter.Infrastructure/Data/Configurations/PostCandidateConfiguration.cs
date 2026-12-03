using Venera.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Venera.Infrastructure.Data.Configurations;

public class PostCandidateConfiguration : IEntityTypeConfiguration<PostCandidate>
{
    public void Configure(EntityTypeBuilder<PostCandidate> builder)
    {
        builder.ToTable("post_candidate");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ProviderKey).HasMaxLength(64).IsRequired();
        builder.Property(x => x.ExternalPostId).HasMaxLength(128).IsRequired();
        builder.Property(x => x.FileUrl).HasMaxLength(2048);
        builder.Property(x => x.PreviewUrl).HasMaxLength(2048);
        builder.Property(x => x.SampleUrl).HasMaxLength(2048);
        builder.Property(x => x.MatoiFileUrl).HasMaxLength(2048);
        builder.Property(x => x.SourceUrl).HasMaxLength(2048);
        builder.Property(x => x.FileName).HasMaxLength(512);
        builder.Property(x => x.RatingRaw).HasMaxLength(64);
        builder.Property(x => x.RatingNormalized).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.Tags).HasColumnType("text[]");
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.MetadataJson).HasColumnType("jsonb");
        builder.Property(x => x.FirstSeenAt).HasColumnType("timestamptz");
        builder.Property(x => x.LastSeenAt).HasColumnType("timestamptz");

        builder.HasIndex(x => new { x.ProviderKey, x.ExternalPostId }).IsUnique();
        builder.HasIndex(x => x.Status);
        builder.HasMany(x => x.Publications)
            .WithOne(x => x.Candidate)
            .HasForeignKey(x => x.CandidateId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
