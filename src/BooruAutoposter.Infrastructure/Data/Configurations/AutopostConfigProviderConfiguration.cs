using Venera.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Venera.Infrastructure.Data.Configurations;

public class AutopostConfigProviderConfiguration : IEntityTypeConfiguration<AutopostConfigProvider>
{
    public void Configure(EntityTypeBuilder<AutopostConfigProvider> builder)
    {
        builder.ToTable("autopost_config_provider");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ProviderKey).HasMaxLength(64).IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnType("timestamptz");
        builder.HasIndex(x => new { x.ConfigId, x.ProviderKey }).IsUnique();
        builder.HasIndex(x => new { x.ConfigId, x.Priority });
    }
}
