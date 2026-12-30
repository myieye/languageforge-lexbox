using LexCore.Entities;
using LexData;
using LexData.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony.Core;

namespace SyncChecks.Simulator;

/// <summary>The part of Lexbox's database that FwHeadless uses, on SQLite. The whole of it needs Postgres.</summary>
public class LexboxDb(DbContextOptions<LexBoxDbContext> options) : LexBoxDbContext(options, [])
{
    /// <summary>Creates the database for one project in a file, or opens the one that is there.</summary>
    /// <param name="hasCommits">Whether Lexbox already has Harmony commits of the project, which is all that FwHeadless asks about them</param>
    public static async Task<DbContextOptions<LexBoxDbContext>> Create(string file, Guid projectId, string code, bool hasCommits)
    {
        var options = new DbContextOptionsBuilder<LexBoxDbContext>()
            .UseSqlite(new SqliteConnectionStringBuilder { DataSource = file, ForeignKeys = false }.ToString())
            .Options;
        await using var db = new LexboxDb(options);
        if (await db.Database.EnsureCreatedAsync())
        {
            db.Projects.Add(new Project
            {
                Id = projectId, Code = code, Name = code, Description = null, Type = ProjectType.FLEx, RetentionPolicy = RetentionPolicy.Dev,
                IsConfidential = null, LastCommit = null, Organizations = [], Users = [],
            });
        }
        if (hasCommits && !await db.Set<ServerCommit>().AnyAsync()) db.Add(new ServerCommit(Guid.NewGuid()) { ProjectId = projectId, ClientId = Guid.NewGuid(), HybridDateTime = new(DateTimeOffset.UnixEpoch, 0) });
        await db.SaveChangesAsync();
        return options;
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        foreach (var set in typeof(LexBoxDbContext).GetProperties().Where(p => p.PropertyType.IsGenericType && p.Name is not (nameof(Files) or nameof(Projects))))
            modelBuilder.Ignore(set.PropertyType.GetGenericArguments()[0]);
        modelBuilder.Entity<Project>(project =>
        {
            foreach (var property in typeof(Project).GetProperties().Where(p => p.Name is not (nameof(Project.Id) or nameof(Project.Code) or nameof(Project.Name) or nameof(Project.ResetStatus))))
                project.Ignore(property.Name);
        });
        new MediaFileEntityConfiguration().Configure(modelBuilder.Entity<MediaFile>());
        modelBuilder.Entity<ServerCommit>(commit =>
        {
            commit.Ignore(c => c.ChangeEntities);
            commit.Ignore(c => c.Metadata);
            commit.ComplexProperty(c => c.HybridDateTime);
        });
    }
}
