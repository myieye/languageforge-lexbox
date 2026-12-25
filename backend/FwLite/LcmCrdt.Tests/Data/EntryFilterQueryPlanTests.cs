using Gridify;
using LinqToDB;
using LinqToDB.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LcmCrdt.Tests.Data;

/// <summary>
/// A bad plan only shows in a large project, so these check the plan instead of the time.
/// </summary>
public class EntryFilterQueryPlanTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = new();

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    [Fact]
    public async Task FilterByPartOfSpeech_LooksUpTheSensesOfEachEntry()
    {
        var plan = await QueryPlan($"Senses.PartOfSpeechId={Guid.NewGuid()}");

        // The index on part of speech finds every sense that has it, again for each entry
        plan.Should().ContainSingle(step => step.Contains("IX_Sense_"))
            .Which.Should().Contain("IX_Sense_EntryId");
    }

    private async Task<List<string>> QueryPlan(string filter)
    {
        await using var db = _fixture.DbContext.CreateLinqToDBContext();
        var query = db.GetTable<Entry>().ApplyFiltering(filter, new LcmCrdtConfig().Mapper).ToSqlQuery();
        await _fixture.DbContext.Database.OpenConnectionAsync();
        await using var command = _fixture.DbContext.Database.GetDbConnection().CreateCommand();
        command.CommandText = "EXPLAIN QUERY PLAN " + query.Sql;
        foreach (var parameter in query.Parameters) command.Parameters.Add(new SqliteParameter(parameter.Name, parameter.Value ?? DBNull.Value));
        await using var reader = await command.ExecuteReaderAsync();
        var plan = new List<string>();
        while (await reader.ReadAsync()) plan.Add(reader.GetString(3));
        return plan;
    }
}
