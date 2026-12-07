using Cantera.Domain.Clients;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

internal sealed class PlacementConfiguration : IEntityTypeConfiguration<Placement>
{
    public void Configure(EntityTypeBuilder<Placement> builder)
    {
        builder.ToTable("placement");
        builder.HasKey(placement => placement.Id);

        builder.Property(placement => placement.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(placement => placement.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(placement => placement.ApplicationId).HasColumnName("application_id").IsRequired();
        builder.Property(placement => placement.SubmissionId).HasColumnName("submission_id").IsRequired();
        builder.Property(placement => placement.OrganizationId).HasColumnName("organization_id").IsRequired();
        builder.Property(placement => placement.CandidateId).HasColumnName("candidate_id").IsRequired();
        builder.Property(placement => placement.VacancyId).HasColumnName("vacancy_id").IsRequired();
        builder.Property(placement => placement.StartDate).HasColumnName("start_date").IsRequired();
        builder.Property(placement => placement.SalaryMonthly).HasColumnName("salary_monthly").HasColumnType("numeric(19,4)").IsRequired();
        builder.Property(placement => placement.FeePercentage).HasColumnName("fee_percentage").HasColumnType("numeric(5,2)").IsRequired();
        builder.Property(placement => placement.FeeAmount).HasColumnName("fee_amount").HasColumnType("numeric(19,4)").IsRequired();
        builder.Property(placement => placement.FeeStatus).HasColumnName("fee_status").IsRequired();
        builder.Property(placement => placement.CreatedAt).HasColumnName("created_at").IsRequired();

        builder.HasIndex(placement => placement.ApplicationId)
            .IsUnique()
            .HasDatabaseName("placement_application");

        builder.ToTable(table =>
        {
            table.HasCheckConstraint("placement_fee_status_check", "fee_status in ('pending','paid')");
            table.HasCheckConstraint("placement_percentage_check", "fee_percentage between 0 and 100");
        });

        builder.HasOne<Domain.Pipeline.CandidateApplication>()
            .WithMany()
            .HasForeignKey(placement => placement.ApplicationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<ClientSubmission>()
            .WithMany()
            .HasForeignKey(placement => placement.SubmissionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Domain.Org.Organization>()
            .WithMany()
            .HasForeignKey(placement => placement.OrganizationId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ClientProfileConfiguration : IEntityTypeConfiguration<ClientProfile>
{
    public void Configure(EntityTypeBuilder<ClientProfile> builder)
    {
        builder.ToTable("client_profile");
        builder.HasKey(profile => profile.Id);

        builder.Property(profile => profile.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(profile => profile.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(profile => profile.OrganizationId).HasColumnName("organization_id").IsRequired();
        builder.Property(profile => profile.FeePercentage).HasColumnName("fee_percentage").HasColumnType("numeric(5,2)").HasDefaultValue(15m);
        builder.Property(profile => profile.ContactName).HasColumnName("contact_name");
        builder.Property(profile => profile.ContactEmail).HasColumnName("contact_email");
        builder.Property(profile => profile.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder.HasIndex(profile => profile.OrganizationId)
            .IsUnique()
            .HasDatabaseName("client_profile_organization");

        builder.ToTable(table =>
        {
            table.HasCheckConstraint("client_profile_percentage_check", "fee_percentage between 0 and 100");
        });

        builder.HasOne<Domain.Org.Organization>()
            .WithMany()
            .HasForeignKey(profile => profile.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
