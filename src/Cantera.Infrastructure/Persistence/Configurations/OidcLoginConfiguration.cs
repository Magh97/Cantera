using Cantera.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

internal sealed class OidcLoginConfiguration : IEntityTypeConfiguration<OidcLogin>
{
    public void Configure(EntityTypeBuilder<OidcLogin> builder)
    {
        builder.ToTable("oidc_login");
        builder.HasKey(login => login.Id);

        builder.Property(login => login.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(login => login.TenantId).HasColumnName("tenant_id");
        builder.Property(login => login.CodeVerifier).HasColumnName("code_verifier");
        builder.Property(login => login.Nonce).HasColumnName("nonce");
        builder.Property(login => login.RedirectUri).HasColumnName("redirect_uri");
        builder.Property(login => login.CreatedAt).HasColumnName("created_at");
        builder.Property(login => login.ExpiresAt).HasColumnName("expires_at");
        builder.Property(login => login.CallbackAt).HasColumnName("callback_at");
        builder.Property(login => login.UserId).HasColumnName("user_id");
        builder.Property(login => login.Ticket).HasColumnName("ticket");
        builder.Property(login => login.ConsumedAt).HasColumnName("consumed_at");

        builder.HasIndex(login => login.Ticket).IsUnique();
        builder.HasIndex(login => login.ExpiresAt);

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(login => login.TenantId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
