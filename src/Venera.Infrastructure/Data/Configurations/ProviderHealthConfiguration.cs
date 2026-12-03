using Venera.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Venera.Infrastructure.Data.Configurations;

public class ProviderHealthConfiguration : IEntityTypeConfiguration<ProviderHealth>
{
    public void Configure(EntityTypeBuilder<ProviderHealth> builder)
    {
        builder.ToTable("provider_health");
        builder.HasKey(x => x.ProviderKey);
        builder.Property(x => x.ProviderKey).HasMaxLength(64);
        builder.Property(x => x.LastSuccessAt).HasColumnType("timestamptz");
        builder.Property(x => x.LastFailureAt).HasColumnType("timestamptz");
        builder.Property(x => x.CooldownUntil).HasColumnType("timestamptz");
        builder.Property(x => x.LastErrorCode).HasMaxLength(128);
        builder.Property(x => x.LastErrorMessage).HasMaxLength(4000);
    }
}
