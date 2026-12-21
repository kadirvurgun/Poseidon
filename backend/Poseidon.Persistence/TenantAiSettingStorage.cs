using Microsoft.EntityFrameworkCore;

namespace Poseidon.Persistence;

// UXF-02: the tenant's AI feature switches (Poseidon.Domain.AiTranslationPolicy). One row per tenant, written only by the audited
// SaveChanges path of AiTranslationEndpoints. No row = the product default (on while an AI service is configured on the server).
public sealed class TenantAiSetting : ITenantEntity
{
    public Guid TenantId { get; set; }
    public bool TranslationEnabled { get; set; }
    // QA PR #82: "Yapay zekâ asistanı (sohbet)" (ai.chat.enabled). Null = the product default (on while an AI service is configured).
    public bool? ChatEnabled { get; set; }
    public Guid UpdatedBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public uint Version { get; set; }
}

public static class TenantAiSettingStorage
{
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<TenantAiSetting>(b =>
        {
            b.ToTable("TenantAiSettings", "core");
            b.HasKey(x => x.TenantId);
            b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).HasConstraintName("FK_TenantAiSettings_Tenant").OnDelete(DeleteBehavior.Restrict);
        });
    }
}
