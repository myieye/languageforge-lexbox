using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using MiniLcm.Exceptions;
using MiniLcm.SyncHelpers;

namespace MiniLcm.Tests;

/// <summary>
/// The viewer has a comparison of its own (merge-edit.ts), to tell which text wasn't saved. If it finds nothing to tell
/// where the backend refuses a save, a text is lost without a word. So both run this fixture: here, and in
/// same-text.fixture.test.ts (vitest). "refused" is the backend's answer; "viewerDiffers" says why the viewer's is another one.
/// </summary>
public class SameTextFixtureTests
{
    public record Case(string Name, Entry Before, Entry After, Entry Current, bool Refused, string? ViewerDiffers = null)
    {
        public override string ToString() => Name;
    }

    private static string FixturePath([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(
        Path.GetDirectoryName(here)!, "../../../frontend/viewer/src/lib/entry-editor/same-text.fixture.json"));

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public static IEnumerable<object[]> Cases() => JsonSerializer
        .Deserialize<Case[]>(File.ReadAllText(FixturePath()), Options)!.Select(c => new object[] { c });

    [Theory]
    [MemberData(nameof(Cases))]
    public void BackendAgreesWithFixture(Case c)
    {
        var refuse = () => ReplacedValues.ThrowIfAny(c.Before, c.After, c.Before, c.Current);
        if (c.Refused) refuse.Should().Throw<ChangedMeanwhileException>();
        else refuse.Should().NotThrow();
    }
}
