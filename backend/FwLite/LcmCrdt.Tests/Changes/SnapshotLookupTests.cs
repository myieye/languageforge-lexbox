using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace LcmCrdt.Tests.Changes;

/// <summary>
/// Finding what refers to an entry without naming the types goes through every snapshot of the project, so an edit that does it gets
/// slower with every word and every edit made before. Harmony's WriteQueryPlanTests check that naming them doesn't.
/// </summary>
public partial class SnapshotLookupTests : IAsyncLifetime
{
    private readonly LookupRecorder _lookups = new();
    private readonly MiniLcmApiFixture _fixture;
    private IMiniLcmApi Api => _fixture.Api;

    public SnapshotLookupTests()
    {
        _fixture = MiniLcmApiFixture.Create(configureServices: services =>
            services.ConfigureDbContext<LcmCrdtDbContext>(options => options.AddInterceptors(_lookups)));
    }

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    private Task<Entry> NewEntry(string headword) => Api.CreateEntry(new Entry { LexemeForm = { ["en"] = headword } });

    [Fact]
    public async Task EverydayEdits_DontGoThroughEverySnapshot()
    {
        await NewEntry("lead");
        var word = await NewEntry("read");
        var complexForm = await NewEntry("read out");
        var variant = await NewEntry("redd");

        await ShouldNameTheTypes("a new homograph", () => NewEntry("lead"));
        await ShouldNameTheTypes("a component", () => Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, word)));
        await ShouldNameTheTypes("a variant", () => Api.CreateVariant(Variant.FromEntries(variant, word)));
        await ShouldNameTheTypes("another headword for a linked word", async () =>
        {
            var before = (await Api.GetEntry(word.Id))!;
            var after = before.Copy();
            after.LexemeForm["en"] = "lead";
            await Api.UpdateEntry(before, after);
        });

        var linked = (await Api.GetEntry(word.Id))!;
        linked.HomographNumber.Should().Be(3);
        linked.ComplexForms.Should().ContainSingle().Which.ComponentHeadword.Should().Be("lead");
        linked.Variants.Should().ContainSingle().Which.MainHeadword.Should().Be("lead");
    }

    private async Task ShouldNameTheTypes(string edit, Func<Task> action)
    {
        _lookups.Clear();
        await action();
        _lookups.Statements.Should().NotBeEmpty($"{edit} looks for references, or this test means nothing")
            .And.OnlyContain(sql => NamesTypes().IsMatch(sql), edit);
    }

    [GeneratedRegex("""WHERE "TypeName" IN \(SELECT "value" FROM json_each\([^)]+\)\) AND instr\("References",""")]
    private static partial Regex NamesTypes();

    private sealed class LookupRecorder : DbCommandInterceptor
    {
        private readonly List<string> _statements = [];
        public IReadOnlyList<string> Statements => _statements;
        public void Clear() => _statements.Clear();

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("instr(\"References\"")) _statements.Add(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
