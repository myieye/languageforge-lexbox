using LinqToDB.Internal.Linq;
using Microsoft.Extensions.DependencyInjection;

namespace LcmCrdt.Tests;

/// <summary>Not beside other tests, because linq2db counts compiled queries for the whole process</summary>
[Collection("Performance")]
public class CompiledQueriesTests : IAsyncLifetime
{
    private readonly int _maxProjects = CompiledQueries.MaxProjects;
    private readonly List<MiniLcmApiFixture> _fixtures = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        CompiledQueries.MaxProjects = _maxProjects;
        foreach (var fixture in _fixtures) await fixture.DisposeAsync();
    }

    [Fact]
    public async Task ManyProjects_DoNotFillTheCache()
    {
        var first = await OpenProject();
        await CountCompiled(first);
        (await CountCompiled(first)).Should().Be(0, "the queries of an open project are kept");

        await OpenProject();
        (await CountCompiled(first)).Should().Be(0, "two projects are not too many");

        CompiledQueries.MaxProjects = 1;
        await OpenProject();
        (await CountCompiled(first)).Should().BeGreaterThan(0, "the cache was emptied for the new project");
        (await CountCompiled(first)).Should().Be(0, "it's emptied once, not for every query");
    }

    private async Task<MiniLcmApiFixture> OpenProject()
    {
        var fixture = new MiniLcmApiFixture();
        _fixtures.Add(fixture);
        await fixture.InitializeAsync();
        return fixture;
    }

    private static async Task<long> CountCompiled(MiniLcmApiFixture fixture)
    {
        var before = Query<Entry>.CacheMissCount;
        await fixture.Api.GetEntries().ToArrayAsync();
        return Query<Entry>.CacheMissCount - before;
    }
}
