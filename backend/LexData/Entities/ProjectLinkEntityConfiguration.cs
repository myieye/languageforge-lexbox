using LexCore.Entities;
using LexData.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexData.Entities;

public class ProjectLinkEntityConfiguration : EntityBaseConfiguration<ProjectLink>
{
    public override void Configure(EntityTypeBuilder<ProjectLink> builder)
    {
        base.Configure(builder);
        builder.ToTable("ProjectLinks");
        builder.HasOne(l => l.Project).WithMany().HasForeignKey(l => l.ProjectId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(l => l.CreatedBy).WithMany().HasForeignKey(l => l.CreatedById).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(l => l.ProjectId).IsUnique().HasFilter($"\"{nameof(ProjectLink.ReplacedAt)}\" IS NULL");
        builder.HasQueryFilter(l => l.Project!.DeletedDate == null);
    }
}

public class ProjectLinkUseEntityConfiguration : EntityBaseConfiguration<ProjectLinkUse>
{
    public override void Configure(EntityTypeBuilder<ProjectLinkUse> builder)
    {
        base.Configure(builder);
        builder.ToTable("ProjectLinkUses");
        builder.Property(u => u.Id).HasDefaultValueSql("gen_random_uuid()");
        // no navigation properties, the query filter of links doesn't apply here
        builder.HasOne<ProjectLink>().WithMany().HasForeignKey(u => u.LinkId).IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(u => u.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(u => new { u.LinkId, u.UserId }).IsUnique();
    }
}

public class RemovedProjectMemberEntityConfiguration : EntityBaseConfiguration<RemovedProjectMember>
{
    public override void Configure(EntityTypeBuilder<RemovedProjectMember> builder)
    {
        base.Configure(builder);
        builder.ToTable("RemovedProjectMembers");
        builder.Property(r => r.Id).HasDefaultValueSql("gen_random_uuid()");
        builder.HasOne<Project>().WithMany().HasForeignKey(r => r.ProjectId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(r => new { r.ProjectId, r.UserId }).IsUnique();
    }
}
