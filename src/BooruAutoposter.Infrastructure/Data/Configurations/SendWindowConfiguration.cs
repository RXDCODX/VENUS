using Venera.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Venera.Infrastructure.Data.Configurations;

public class SendWindowConfiguration : IEntityTypeConfiguration<SendWindow>
{
    public void Configure(EntityTypeBuilder<SendWindow> builder)
    {
        builder.ToTable("send_window");
        builder.HasKey(x => x.Key);
        builder.Property(x => x.Key).HasMaxLength(128);
        builder.Property(x => x.NextAllowedAt).HasColumnType("timestamptz");
    }
}
