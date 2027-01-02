using LexCore.Entities;
using LexData;
using Microsoft.EntityFrameworkCore;

namespace Testing.FwHeadless;

/// <summary>Lexbox's database in a file, for tests that need no Postgres</summary>
internal static class SqliteLexBoxDb
{
    public static string ConnectionString(string file) => $"Data Source={file};Pooling=False";

    /// <summary>Leaves out what only Postgres can do</summary>
    public static ConfigureDbModel Model { get; } = new(b =>
    {
        b.Entity<User>().Ignore(u => u.FeatureFlags);
        foreach (var property in b.Model.GetEntityTypes().SelectMany(t => t.GetProperties())) property.SetCollation(null);
    });
}
