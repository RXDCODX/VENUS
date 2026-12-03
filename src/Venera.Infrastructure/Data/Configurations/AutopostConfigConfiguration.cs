using Venera.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Venera.Infrastructure.Data.Configurations;

public class AutopostConfigConfiguration : IEntityTypeConfiguration<AutopostConfig>
{
    public void Configure(EntityTypeBuilder<AutopostConfig> builder)
    {
        builder.ToTable("autopost_config");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
        builder.Property(x => x.TelegramChatId).HasMaxLength(64).IsRequired();
        builder.Property(x => x.TelegramChatTitle).HasMaxLength(256);
        builder.Property(x => x.TelegramChatUsername).HasMaxLength(256);
        builder.Property(x => x.CronExpression).HasMaxLength(128).IsRequired();
        builder.Property(x => x.TimeZoneId).HasMaxLength(64).IsRequired();
        builder.Property(x => x.TagsQuery).HasMaxLength(2000).IsRequired();
        builder.Property(x => x.AllowedRatings).HasColumnType("text[]");
        builder.Property(x => x.UnknownRatingPolicy).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.ProviderStrategy).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.LastErrorCode).HasMaxLength(128);
        builder.Property(x => x.LastErrorMessage).HasMaxLength(4000);
        builder.Property(x => x.CreatedAt).HasColumnType("timestamptz");
        builder.Property(x => x.UpdatedAt).HasColumnType("timestamptz");
        builder.Property(x => x.ArchivedAt).HasColumnType("timestamptz");
        builder.Property(x => x.LastSearchAt).HasColumnType("timestamptz");
        builder.Property(x => x.LastPublishAt).HasColumnType("timestamptz");

        builder.HasIndex(x => x.TelegramChatId)
            .IsUnique()
            .HasFilter("\"enabled\" = true")
            .HasDatabaseName("ix_autopost_config_active_telegram_chat");

        builder.HasMany(x => x.Providers)
            .WithOne(x => x.Config)
            .HasForeignKey(x => x.ConfigId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(x => x.Publications)
            .WithOne(x => x.Config)
            .HasForeignKey(x => x.ConfigId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
