using Cantera.Domain.Catalogs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using System.Text.Json;

namespace Cantera.Infrastructure.Persistence.Configurations;

internal sealed class PublicationChannelConfiguration : IEntityTypeConfiguration<PublicationChannel>
{
    public void Configure(EntityTypeBuilder<PublicationChannel> builder)
    {
        builder.ToTable("publication_channel");
        builder.HasKey(channel => channel.Id);

        builder.Property(channel => channel.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(channel => channel.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(channel => channel.Key).HasColumnName("key").IsRequired();
        builder.Property(channel => channel.Name).HasColumnName("name").IsRequired();
        builder.Property(channel => channel.IsBuiltin).HasColumnName("is_builtin").HasDefaultValue(false);
        builder.Property(channel => channel.Active).HasColumnName("active").HasDefaultValue(true);

        builder.HasIndex(channel => new { channel.TenantId, channel.Key }).IsUnique();
    }
}

internal sealed class PublicationTemplateConfiguration : IEntityTypeConfiguration<PublicationTemplate>
{
    public void Configure(EntityTypeBuilder<PublicationTemplate> builder)
    {
        builder.ToTable("publication_template");
        builder.HasKey(template => template.Id);

        builder.Property(template => template.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(template => template.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(template => template.ChannelId).HasColumnName("channel_id").IsRequired();
        builder.Property(template => template.Name).HasColumnName("name").IsRequired();
        builder.Property(template => template.TitlePattern).HasColumnName("title_pattern").IsRequired();
        builder.Property(template => template.BodyTemplate).HasColumnName("body_template").IsRequired();
        builder.Property(template => template.CharacterLimit).HasColumnName("character_limit").IsRequired();
        builder.Property(template => template.Active).HasColumnName("active").HasDefaultValue(true);

        // jsonb with an explicit conversion: the column is a list of names, and the database
        // reads or writes it without the application pretending it is a table.
        builder.Property(template => template.RequiredFields)
            .HasColumnName("required_fields")
            .HasColumnType("jsonb")
            .HasConversion(
                fields => JsonSerializer.Serialize(fields, (JsonSerializerOptions?)null),
                json => JsonSerializer.Deserialize<List<string>>(json, (JsonSerializerOptions?)null) ?? new List<string>())
            .IsRequired();

        builder.HasIndex(template => new { template.TenantId, template.ChannelId });
        builder.HasIndex(template => new { template.TenantId, template.Name });

        builder.HasOne<PublicationChannel>()
            .WithMany()
            .HasForeignKey(template => template.ChannelId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
