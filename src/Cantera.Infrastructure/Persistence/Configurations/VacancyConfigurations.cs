using Cantera.Domain.Vacancies;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using System.Text.Json;

namespace Cantera.Infrastructure.Persistence.Configurations;

/// <summary>The words the schema declares, resolved through methods because switches cannot live in expression trees.</summary>
internal static class VacancyWords
{
    public static string ToDatabase(VacancyStatus status) => status switch
    {
        VacancyStatus.Open => "open",
        VacancyStatus.Paused => "paused",
        VacancyStatus.ClosedFilled => "closed_filled",
        _ => "closed_abandoned",
    };

    public static VacancyStatus FromDatabase(string value) => value switch
    {
        "open" => VacancyStatus.Open,
        "paused" => VacancyStatus.Paused,
        "closed_filled" => VacancyStatus.ClosedFilled,
        _ => VacancyStatus.ClosedAbandoned,
    };

    public static string ToDatabase(VacancyVisibility visibility) =>
        visibility == VacancyVisibility.Internal ? "internal" : "external";

    public static VacancyVisibility VisibilityFromDatabase(string value) =>
        value == "internal" ? VacancyVisibility.Internal : VacancyVisibility.External;

    public static string ToDatabase(PublicationStatus status) => status switch
    {
        PublicationStatus.Published => "published",
        PublicationStatus.Paused => "paused",
        _ => "closed",
    };

    public static PublicationStatus PublicationFromDatabase(string value) => value switch
    {
        "published" => PublicationStatus.Published,
        "paused" => PublicationStatus.Paused,
        _ => PublicationStatus.Closed,
    };
}

internal sealed class VacancyConfiguration : IEntityTypeConfiguration<Vacancy>
{
    /// <summary>The snapshot is written with web defaults so its JSON reads like the API's.</summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Configure(EntityTypeBuilder<Vacancy> builder)
    {
        builder.ToTable("vacancy");
        builder.HasKey(vacancy => vacancy.Id);

        builder.Property(vacancy => vacancy.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(vacancy => vacancy.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(vacancy => vacancy.Folio).HasColumnName("folio").HasMaxLength(32).IsRequired();
        builder.HasIndex(vacancy => new { vacancy.TenantId, vacancy.Folio }).IsUnique();
        builder.Property(vacancy => vacancy.RequestId).HasColumnName("request_id").IsRequired();
        builder.Property(vacancy => vacancy.TemplateId).HasColumnName("template_id").IsRequired();
        builder.Property(vacancy => vacancy.TemplateVersion).HasColumnName("template_version").IsRequired();
        builder.Property(vacancy => vacancy.UnitId).HasColumnName("unit_id").IsRequired();
        builder.Property(vacancy => vacancy.PositionId).HasColumnName("position_id").IsRequired();
        builder.Property(vacancy => vacancy.Openings).HasColumnName("openings").IsRequired();
        builder.Property(vacancy => vacancy.FilledCount).HasColumnName("filled_count").HasDefaultValue((short)0);
        builder.Property(vacancy => vacancy.TargetDate).HasColumnName("target_date");
        builder.Property(vacancy => vacancy.ClosedReason).HasColumnName("closed_reason");
        builder.Property(vacancy => vacancy.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("now()").ValueGeneratedOnAdd();

        builder.Property(vacancy => vacancy.Status)
            .HasColumnName("status")
            .HasConversion(
                status => VacancyWords.ToDatabase(status),
                value => VacancyWords.FromDatabase(value))
            .HasDefaultValue(VacancyStatus.Open);

        builder.Property(vacancy => vacancy.Visibility)
            .HasColumnName("visibility")
            .HasConversion(
                visibility => VacancyWords.ToDatabase(visibility),
                value => VacancyWords.VisibilityFromDatabase(value))
            .HasDefaultValue(VacancyVisibility.External);

        // JOB-02. The frozen copy, as jsonb: the database reads and writes it without pretending it
        // is a set of tables, and no later edit of the template can reach inside it.
        builder.Property(vacancy => vacancy.TemplateSnapshot)
            .HasColumnName("template_snapshot")
            .HasColumnType("jsonb")
            .HasConversion(
                snapshot => JsonSerializer.Serialize(snapshot, Json),
                json => JsonSerializer.Deserialize<VacancySnapshot>(json, Json) ?? VacancySnapshot.Empty)
            .IsRequired();

        builder.HasIndex(vacancy => new { vacancy.TenantId, vacancy.Status, vacancy.CreatedAt })
            .HasDatabaseName("vacancy_open");

        // One request becomes one vacancy (REQ-09): a second conversion is a mistake, and this is the
        // index that turns it into one instead of two openings nobody reconciles.
        builder.HasIndex(vacancy => vacancy.RequestId).IsUnique();

        builder.ToTable(table =>
        {
            table.HasCheckConstraint("vacancy_openings_check", "openings >= 0");
            table.HasCheckConstraint(
                "vacancy_status_check",
                "status in ('open','paused','closed_filled','closed_abandoned')");
            table.HasCheckConstraint("vacancy_visibility_check", "visibility in ('internal','external')");
        });

        builder.HasOne<Domain.Requests.HeadcountRequest>()
            .WithMany()
            .HasForeignKey(vacancy => vacancy.RequestId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Domain.Catalogs.JobTemplate>()
            .WithMany()
            .HasForeignKey(vacancy => vacancy.TemplateId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Domain.Org.OrgUnit>()
            .WithMany()
            .HasForeignKey(vacancy => vacancy.UnitId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Domain.Org.Position>()
            .WithMany()
            .HasForeignKey(vacancy => vacancy.PositionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(vacancy => vacancy.Channels)
            .WithOne()
            .HasForeignKey(channel => channel.VacancyId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class VacancyChannelConfiguration : IEntityTypeConfiguration<VacancyChannel>
{
    public void Configure(EntityTypeBuilder<VacancyChannel> builder)
    {
        builder.ToTable("vacancy_channel");
        builder.HasKey(channel => channel.Id);

        builder.Property(channel => channel.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(channel => channel.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(channel => channel.VacancyId).HasColumnName("vacancy_id").IsRequired();
        builder.Property(channel => channel.ChannelId).HasColumnName("channel_id").IsRequired();
        builder.Property(channel => channel.PublicationTemplateId).HasColumnName("publication_template_id").IsRequired();

        builder.HasIndex(channel => new { channel.VacancyId, channel.ChannelId }).IsUnique();
        builder.HasIndex(channel => new { channel.TenantId, channel.ChannelId });

        builder.HasOne<Domain.Catalogs.PublicationChannel>()
            .WithMany()
            .HasForeignKey(channel => channel.ChannelId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Domain.Catalogs.PublicationTemplate>()
            .WithMany()
            .HasForeignKey(channel => channel.PublicationTemplateId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(channel => channel.Publications)
            .WithOne()
            .HasForeignKey(record => record.VacancyChannelId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PublicationRecordConfiguration : IEntityTypeConfiguration<PublicationRecord>
{
    public void Configure(EntityTypeBuilder<PublicationRecord> builder)
    {
        builder.ToTable("publication_record");
        builder.HasKey(record => record.Id);

        builder.Property(record => record.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(record => record.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(record => record.VacancyChannelId).HasColumnName("vacancy_channel_id").IsRequired();
        builder.Property(record => record.PublishedAt).HasColumnName("published_at").IsRequired();
        builder.Property(record => record.Url).HasColumnName("url");
        builder.Property(record => record.Cost).HasColumnName("cost").HasColumnType("numeric(19,4)").HasDefaultValue(0m);
        builder.Property(record => record.RecordedBy).HasColumnName("recorded_by").IsRequired();

        builder.Property(record => record.Status)
            .HasColumnName("status")
            .HasConversion(
                status => VacancyWords.ToDatabase(status),
                value => VacancyWords.PublicationFromDatabase(value));

        builder.HasIndex(record => new { record.TenantId, record.VacancyChannelId });

        builder.ToTable(table =>
        {
            table.HasCheckConstraint("publication_record_status_check", "status in ('published','paused','closed')");
            // JOB-04. Published without a URL is a publication nobody can find.
            table.HasCheckConstraint("publication_record_url_check", "status <> 'published' or url is not null");
        });

        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(record => record.RecordedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
