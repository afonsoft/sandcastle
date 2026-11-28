using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Sandcastle.Infrastructure.Persistence.Configurations;

/// <summary>Table/index mappings for the control-plane entities.</summary>
public sealed class SecretConfiguration : IEntityTypeConfiguration<SecretRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SecretRecord> b)
    {
        b.ToTable("secrets");
        b.HasKey(e => new { e.Scope, e.OwnerId, e.Name });
    }
}

/// <inheritdoc />
public sealed class McpServerConfiguration : IEntityTypeConfiguration<McpServerRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<McpServerRecord> b)
    {
        b.ToTable("mcp_servers");
        b.HasKey(e => new { e.OwnerId, e.Name });
    }
}

/// <inheritdoc />
public sealed class SkillConfiguration : IEntityTypeConfiguration<SkillRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SkillRecord> b)
    {
        b.ToTable("skills");
        b.HasKey(e => e.Id);
        b.HasIndex(e => new { e.OwnerId, e.Name });
    }
}

/// <inheritdoc />
public sealed class ModelStatsConfiguration
    : IEntityTypeConfiguration<ModelStatsRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ModelStatsRecord> b)
    {
        b.ToTable("model_stats");
        b.HasKey(e => e.Id);
        b.HasIndex(e => new { e.Role, e.Provider, e.Model }).IsUnique();
        b.Property(e => e.Role).HasMaxLength(40);
        b.Property(e => e.Provider).HasMaxLength(80);
        b.Property(e => e.Model).HasMaxLength(160);
    }
}

/// <inheritdoc />
public sealed class InstalledSkillConfiguration
    : IEntityTypeConfiguration<InstalledSkillRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<InstalledSkillRecord> b)
    {
        b.ToTable("installed_skills");
        b.HasKey(e => e.Id);
        b.Property(e => e.Scope).HasMaxLength(10);
        b.Property(e => e.ScopeId).HasMaxLength(64);
        b.Property(e => e.EntryId).HasMaxLength(64);
        b.Property(e => e.Version).HasMaxLength(32);
        b.Property(e => e.InstalledBy).HasMaxLength(64);
        b.HasIndex(e => new { e.Scope, e.ScopeId, e.EntryId }).IsUnique();
    }
}

/// <inheritdoc />
public sealed class ConversationSkillConfiguration
    : IEntityTypeConfiguration<ConversationSkillRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ConversationSkillRecord> b)
    {
        b.ToTable("conversation_skills");
        b.HasKey(e => new { e.ConversationId, e.SkillId });
    }
}

/// <inheritdoc />
public sealed class HookConfigConfiguration : IEntityTypeConfiguration<HookConfigRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<HookConfigRecord> b)
    {
        b.ToTable("hook_configs");
        b.HasKey(e => e.Id);
        b.HasIndex(e => new { e.OwnerId, e.Event });
    }
}

/// <inheritdoc />
public sealed class WebhookRegistrationConfiguration
    : IEntityTypeConfiguration<WebhookRegistrationRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<WebhookRegistrationRecord> b)
    {
        b.ToTable("webhook_registrations");
        b.HasKey(e => e.Id);
        b.HasIndex(e => e.OwnerId);
        b.HasIndex(e => e.ConversationId);
    }
}

/// <inheritdoc />
public sealed class UserConfiguration : IEntityTypeConfiguration<UserRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<UserRecord> b)
    {
        b.ToTable("users");
        b.HasKey(e => e.Id);
        b.HasIndex(e => e.Email).IsUnique();
    }
}

/// <inheritdoc />
public sealed class ApiKeyConfiguration : IEntityTypeConfiguration<ApiKeyRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ApiKeyRecord> b)
    {
        b.ToTable("api_keys");
        b.HasKey(e => e.Id);
        b.HasIndex(e => e.Prefix);
        b.HasIndex(e => e.UserId);
        b.HasIndex(e => e.OrgId);
    }
}

/// <inheritdoc />
public sealed class OrganizationConfiguration : IEntityTypeConfiguration<OrganizationRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<OrganizationRecord> b)
    {
        b.ToTable("organizations");
        b.HasKey(e => e.Id);
        b.HasIndex(e => e.Slug).IsUnique();
    }
}

/// <inheritdoc />
public sealed class OrgMemberConfiguration : IEntityTypeConfiguration<OrgMemberRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<OrgMemberRecord> b)
    {
        b.ToTable("org_members");
        b.HasKey(e => new { e.OrgId, e.UserId });
        b.HasIndex(e => e.UserId);
    }
}

/// <inheritdoc />
public sealed class OrgInvitationConfiguration : IEntityTypeConfiguration<OrgInvitationRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<OrgInvitationRecord> b)
    {
        b.ToTable("org_invitations");
        b.HasKey(e => e.Id);
        b.HasIndex(e => e.Token).IsUnique();
        b.HasIndex(e => new { e.OrgId, e.Email });
    }
}

/// <inheritdoc />
public sealed class AuditEventConfiguration : IEntityTypeConfiguration<AuditEventRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AuditEventRecord> b)
    {
        b.ToTable("audit_events");
        b.HasKey(e => e.Id);
        b.HasIndex(e => new { e.OrgId, e.Timestamp });
        b.HasIndex(e => new { e.UserId, e.Timestamp });
        b.HasIndex(e => e.Action);
    }
}

/// <inheritdoc />
public sealed class MemoryConfiguration : IEntityTypeConfiguration<MemoryRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<MemoryRecord> b)
    {
        b.ToTable("memory_records");
        b.HasKey(e => e.Id);
        b.Property(e => e.Key).HasMaxLength(200);
        b.HasIndex(e => new { e.OrgId, e.Key });
        b.HasIndex(e => e.UpdatedAt);
    }
}

/// <inheritdoc />
public sealed class DeviceCodeConfiguration : IEntityTypeConfiguration<DeviceCodeRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DeviceCodeRecord> b)
    {
        b.ToTable("device_codes");
        b.HasKey(e => e.Id);
        b.HasIndex(e => e.DeviceCodeHash).IsUnique();
        b.HasIndex(e => e.UserCode).IsUnique();
        b.HasIndex(e => e.ExpiresAt);
    }
}

/// <inheritdoc />
public sealed class FeatureFlagConfiguration : IEntityTypeConfiguration<FeatureFlagRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<FeatureFlagRecord> b)
    {
        b.ToTable("feature_flags");
        b.HasKey(e => e.Name);
    }
}

/// <inheritdoc />
public sealed class PlanConfiguration : IEntityTypeConfiguration<PlanRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<PlanRecord> b) => b.ToTable("plans");
}

/// <inheritdoc />
public sealed class SubscriptionConfiguration : IEntityTypeConfiguration<SubscriptionRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SubscriptionRecord> b)
    {
        b.ToTable("subscriptions");
        b.HasIndex(e => e.OrgId);
    }
}

/// <inheritdoc />
public sealed class UsageRecordConfiguration : IEntityTypeConfiguration<UsageRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<UsageRecord> b)
    {
        b.ToTable("usage_records");
        b.HasIndex(e => new { e.OrgId, e.Period });
    }
}

/// <inheritdoc />
public sealed class ByorKeyConfiguration : IEntityTypeConfiguration<ByorKeyRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ByorKeyRecord> b)
    {
        b.ToTable("byor_keys");
        b.HasKey(e => e.Id);
        b.HasIndex(e => e.UserId)
            .IsUnique()
            .HasFilter("revoked_at IS NULL");
        b.HasIndex(e => e.KeyId);
    }
}

/// <inheritdoc />
public sealed class RepoIndexConfiguration : IEntityTypeConfiguration<RepoIndexRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<RepoIndexRecord> b)
    {
        b.ToTable("repo_indexes");
        b.HasKey(e => e.Id);
        b.HasIndex(e => new { e.OrgId, e.Repository, e.Branch });
    }
}

/// <inheritdoc />
public sealed class CodeUnitConfiguration : IEntityTypeConfiguration<CodeUnitRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CodeUnitRecord> b)
    {
        b.ToTable("code_units");
        b.HasKey(e => e.Id);
        b.HasIndex(e => e.RepoIndexId);
        b.HasIndex(e => new { e.RepoIndexId, e.Path });
    }
}

/// <inheritdoc />
public sealed class SessionInsightConfiguration : IEntityTypeConfiguration<SessionInsightRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SessionInsightRecord> b)
    {
        b.ToTable("session_insights");
        b.HasKey(e => e.Id);
        b.HasIndex(e => e.ConversationId).IsUnique();
        b.HasIndex(e => new { e.OrgId, e.Outcome });
    }
}

/// <inheritdoc />
public sealed class InsightReportConfiguration : IEntityTypeConfiguration<InsightReportRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<InsightReportRecord> b)
    {
        b.ToTable("insight_reports");
        b.HasKey(e => e.Id);
        b.HasIndex(e => e.OrgId);
    }
}
/// <inheritdoc />
public sealed class ConversationContextNoteConfiguration
    : IEntityTypeConfiguration<ConversationContextNoteRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ConversationContextNoteRecord> b)
    {
        b.ToTable("context_notes");
        b.HasKey(e => e.Id);
        b.Property(e => e.Title).HasMaxLength(200);
        b.HasIndex(e => new { e.ConversationId, e.CreatedAt });
    }
}

/// <inheritdoc />
public sealed class ConversationMemoryConfiguration
    : IEntityTypeConfiguration<ConversationMemoryRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ConversationMemoryRecord> b)
    {
        b.ToTable("conversation_memories");
        b.HasKey(e => new { e.ConversationId, e.Key });
        b.Property(e => e.Key).HasMaxLength(200);
        b.HasIndex(e => e.UpdatedAt);
    }
}

/// <inheritdoc />
public sealed class ProviderConnectionConfiguration
    : IEntityTypeConfiguration<ProviderConnectionRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ProviderConnectionRecord> b)
    {
        b.ToTable("provider_connections");
        b.HasKey(e => e.Id);
        b.Property(e => e.Scope).HasMaxLength(20);
        b.Property(e => e.OwnerId).HasMaxLength(64);
        b.Property(e => e.Name).HasMaxLength(200);
        b.Property(e => e.Provider).HasMaxLength(40);
        b.Property(e => e.SecretRef).HasMaxLength(200);
        b.HasIndex(e => new { e.OwnerId, e.Provider });
        b.HasIndex(e => new { e.OrgId, e.Provider });
    }
}

/// <inheritdoc />
public sealed class LlmProfileConfiguration : IEntityTypeConfiguration<LlmProfileRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<LlmProfileRecord> b)
    {
        b.ToTable("llm_profiles");
        b.HasKey(e => e.Id);
        b.Property(e => e.Scope).HasMaxLength(20);
        b.Property(e => e.OwnerId).HasMaxLength(64);
        b.Property(e => e.Name).HasMaxLength(200);
        b.Property(e => e.Provider).HasMaxLength(40);
        b.Property(e => e.Model).HasMaxLength(200);
        b.HasIndex(e => new { e.OwnerId, e.Name });
        b.HasIndex(e => new { e.OrgId, e.Name });
    }
}

/// <inheritdoc />
public sealed class AgentProfileConfiguration : IEntityTypeConfiguration<AgentProfileRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AgentProfileRecord> b)
    {
        b.ToTable("agent_profiles");
        b.HasKey(e => e.Id);
        b.Property(e => e.Scope).HasMaxLength(20);
        b.Property(e => e.OwnerId).HasMaxLength(64);
        b.Property(e => e.Name).HasMaxLength(200);
        b.Property(e => e.AgentType).HasMaxLength(40);
        b.Property(e => e.Mode).HasMaxLength(20);
        b.Property(e => e.RuntimeProfile).HasMaxLength(40);
        b.HasIndex(e => new { e.OwnerId, e.Name });
        b.HasIndex(e => new { e.OrgId, e.Name });
    }
}

/// <inheritdoc />
public sealed class UserLlmKeyConfiguration : IEntityTypeConfiguration<UserLlmKeyRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<UserLlmKeyRecord> b)
    {
        b.ToTable("user_llm_keys");
        b.HasKey(e => new { e.UserId, e.Provider });
    }
}

/// <inheritdoc />
public sealed class WorkspaceItemConfiguration
    : IEntityTypeConfiguration<WorkspaceItemRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<WorkspaceItemRecord> b)
    {
        b.ToTable("workspace_items");
        b.HasKey(e => e.Id);
        b.Property(e => e.Kind).HasMaxLength(20);
        b.Property(e => e.OwnerId).HasMaxLength(64);
        b.Property(e => e.Name).HasMaxLength(200);
        b.HasIndex(e => new { e.OwnerId, e.Kind });
        b.HasIndex(e => new { e.OrgId, e.Kind });
    }
}

/// <inheritdoc />
public sealed class PersonalAccessTokenConfiguration
    : IEntityTypeConfiguration<PersonalAccessTokenRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<PersonalAccessTokenRecord> b)
    {
        b.ToTable("personal_access_tokens");
        b.HasKey(e => e.Id);
        b.Property(e => e.Name).HasMaxLength(120);
        b.Property(e => e.Prefix).HasMaxLength(16);
        b.Property(e => e.TokenHash).HasMaxLength(64);
        b.HasIndex(e => e.TokenHash).IsUnique();
        b.HasIndex(e => e.UserId);
    }
}
/// <inheritdoc />
public sealed class ConversationPlanArtifactConfiguration
    : IEntityTypeConfiguration<ConversationPlanArtifactRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ConversationPlanArtifactRecord> b)
    {
        b.ToTable("conversation_plan_artifacts");
        b.HasKey(e => e.Id);
        b.HasIndex(e => e.ConversationId).IsUnique();
        b.HasMany(e => e.Items).WithOne().HasForeignKey(e => e.PlanId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

/// <inheritdoc />
public sealed class ConversationPlanItemConfiguration
    : IEntityTypeConfiguration<ConversationPlanItemRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ConversationPlanItemRecord> b)
    {
        b.ToTable("conversation_plan_items");
        b.HasKey(e => e.Id);
        b.HasIndex(e => e.PlanId);
    }
}
/// <inheritdoc />
public sealed class AgentDefinitionConfiguration
    : IEntityTypeConfiguration<AgentDefinitionRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AgentDefinitionRecord> b)
    {
        b.ToTable("agent_definitions");
        b.HasKey(e => e.Id);
        b.HasIndex(e => new { e.Scope, e.OwnerId, e.OrgId, e.Name });
        b.Property(e => e.Scope).HasMaxLength(10);
        b.Property(e => e.Name).HasMaxLength(80);
        b.Property(e => e.ModelProfile).HasMaxLength(120);
        b.Property(e => e.Mode).HasMaxLength(20);
        b.Property(e => e.PermissionPreset).HasMaxLength(80);
    }
}

/// <inheritdoc />
public sealed class PromptPackConfiguration
    : IEntityTypeConfiguration<PromptPackRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<PromptPackRecord> b)
    {
        b.ToTable("prompt_packs");
        b.HasKey(e => e.Id);
        b.HasIndex(e => new { e.PackId, e.Version }).IsUnique();
        b.HasIndex(e => new { e.Scope, e.OwnerId, e.OrgId, e.Name, e.Active });
        b.Property(e => e.Scope).HasMaxLength(10);
        b.Property(e => e.Name).HasMaxLength(80);
    }
}

/// <inheritdoc />
public sealed class ProjectConfiguration : IEntityTypeConfiguration<ProjectRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ProjectRecord> b)
    {
        b.ToTable("projects");
        b.HasKey(e => e.Id);
        b.Property(e => e.OwnerId).HasMaxLength(64);
        b.Property(e => e.Name).HasMaxLength(200);
        b.Property(e => e.Description).HasMaxLength(4000);
        b.Property(e => e.Status).HasMaxLength(20);
        b.HasIndex(e => e.OwnerId);
        b.HasIndex(e => e.OrgId);
        b.HasIndex(e => e.CoordinatorConversationId);
    }
}

/// <inheritdoc />
public sealed class ProjectWorkerConfiguration : IEntityTypeConfiguration<ProjectWorkerRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ProjectWorkerRecord> b)
    {
        b.ToTable("project_workers");
        b.HasKey(e => e.Id);
        b.HasIndex(e => new { e.ProjectId, e.ConversationId }).IsUnique();
        b.HasIndex(e => e.ConversationId);
    }
}

/// <inheritdoc />
public sealed class ProjectMemoryConfiguration : IEntityTypeConfiguration<ProjectMemoryRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ProjectMemoryRecord> b)
    {
        b.ToTable("project_memories");
        b.HasKey(e => e.Id);
        b.Property(e => e.Key).HasMaxLength(200);
        b.Property(e => e.Value).HasMaxLength(8192);
        b.HasIndex(e => new { e.ProjectId, e.Key }).IsUnique();
    }
}

/// <inheritdoc />
public sealed class ProjectFileConfiguration : IEntityTypeConfiguration<ProjectFileRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ProjectFileRecord> b)
    {
        b.ToTable("project_files");
        b.HasKey(e => e.Id);
        b.Property(e => e.Path).HasMaxLength(500);
        b.Property(e => e.ContentType).HasMaxLength(100);
        b.HasIndex(e => new { e.ProjectId, e.Path }).IsUnique();
    }
}
public sealed class RunEvidenceConfiguration : IEntityTypeConfiguration<RunEvidenceRecord>
{
    public void Configure(EntityTypeBuilder<RunEvidenceRecord> b)
    {
        b.ToTable("run_evidence");
        b.HasKey(e => e.Id);
        b.Property(e => e.Kind).HasMaxLength(20);
        b.Property(e => e.Name).HasMaxLength(240);
        b.Property(e => e.ContentType).HasMaxLength(120);
        b.Property(e => e.Provenance).HasMaxLength(400);
        b.Property(e => e.CreatedByUserId).HasMaxLength(64);
        b.HasIndex(e => e.ConversationId);
    }
}