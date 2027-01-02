using FwDataMiniLcmBridge;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using FwLiteProjectSync.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Models;
using SIL.Harmony.Config;

namespace FwLiteProjectSync.Tests;

public class ProjectSnapshotSerializationTests
{
    private const string LiveSnapshotName = "sena-3-live_snapshot.verified.txt";

    private readonly ProjectSnapshotService snapshotService;
    private readonly HarmonyConfig harmonyConfig;

    public ProjectSnapshotSerializationTests()
    {
        var crdtServices = new ServiceCollection()
            .AddSyncServices(nameof(ProjectSnapshotSerializationTests));
        var services = crdtServices.BuildServiceProvider();
        snapshotService = services.GetRequiredService<ProjectSnapshotService>();
        harmonyConfig = services.GetRequiredService<IOptions<HarmonyConfig>>().Value;
    }

    public static IEnumerable<object[]> GetFrozenSena3SnapshotNames()
    {
        return Directory.GetFiles(RelativePath("Snapshots"), "sena-3_snapshot.*.verified.txt")
            .Select(file => new object[] { Path.GetFileName(file) });
    }

    // The dated files are frozen: old on-disk formats that must keep loading. Never edit them.
    [Theory]
    [MemberData(nameof(GetFrozenSena3SnapshotNames))]
    public async Task FrozenSena3SnapshotsDeserialize(string sourceSnapshotName)
    {
        var fwDataProject = CopySnapshotToProject(Path.Combine("Snapshots", sourceSnapshotName));

        var snapshot = await snapshotService.GetProjectSnapshot(fwDataProject)
            ?? throw new InvalidOperationException("Failed to load verified snapshot");

        snapshot.Entries.Single(e => e.Id == Guid.Parse("cd045907-e8fc-46a3-8f8d-f71bd956275f"))
            .Senses.Single().ExampleSentences.Single().Translations.Single().Text.Should().NotBeEmpty();
    }

    [Fact]
    [Trait("Category", "Verified")]
    public async Task LiveSena3SnapshotRoundTrips()
    {
        var fwDataProject = CopySnapshotToProject(LiveSnapshotName);
        var snapshotPath = ProjectSnapshotService.SnapshotPath(fwDataProject);
        var original = await ReadIndentedJson(snapshotPath);

        var snapshot = await snapshotService.GetProjectSnapshot(fwDataProject)
            ?? throw new InvalidOperationException("Failed to load verified snapshot");
        await ProjectSnapshotService.SaveProjectSnapshot(fwDataProject, snapshot);

        var roundTripped = await ReadIndentedJson(snapshotPath);
        // not Should().Be(): on a mismatch it prints both 4 MB strings
        if (roundTripped != original)
        {
            Assert.Fail(
                $"Loading and saving {LiveSnapshotName} changed it. {FirstDifference(original, roundTripped)}. " +
                $"If the model changed, update the file with {nameof(Sena3SyncTests)}.{nameof(Sena3SyncTests.LiveSena3Sync)}. " +
                "If a property was renamed, moved or retyped, first freeze the old format (backend/FwLite/AGENTS.md, Verify snapshots).");
        }
    }

    /// <summary>As <see cref="ProjectSnapshot"/> was before it had <see cref="ProjectSnapshot.LexemeForms"/></summary>
    private record OldProjectSnapshot(Entry[] Entries, WritingSystems WritingSystems);

    [Fact]
    public async Task AnOlderVersionReadsASnapshotWithLexemeForms_AndWritesOneThatWeRead()
    {
        var project = new FwDataProject(nameof(AnOlderVersionReadsASnapshotWithLexemeForms_AndWritesOneThatWeRead), Path.Combine(".", nameof(ProjectSnapshotSerializationTests)));
        var path = ProjectSnapshotService.SnapshotPath(project);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var (entry, form, oldForm, commit) = (new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "sang" } }, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var record = new LexemeFormRecord(new() { [entry.Id] = form }, [oldForm],
            new() { [entry.Id] = new([new(oldForm, null), new(form, commit)], new() { [oldForm] = new() { ["en"] = "sing" } }, [commit]) });
        await ProjectSnapshotService.SaveProjectSnapshot(project, ProjectSnapshot.Empty with { Entries = [entry], LexemeForms = record });
        (await snapshotService.GetProjectSnapshot(project))!.LexemeForms.Should().BeEquivalentTo(record);

        var old = JsonSerializer.Deserialize<OldProjectSnapshot>(await File.ReadAllTextAsync(path), harmonyConfig.JsonSerializerOptions)!;
        old.Entries.Should().ContainSingle().Which.LexemeForm["en"].Should().Be("sang");

        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(old));
        (await snapshotService.GetProjectSnapshot(project))!.LexemeForms.Should().BeNull();
    }

    private static FwDataProject CopySnapshotToProject(string relativeSourcePath, [CallerMemberName] string fwDataProjectName = "")
    {
        var fwDataProject = new FwDataProject(
            fwDataProjectName,
            Path.Combine(".", nameof(ProjectSnapshotSerializationTests)));
        var snapshotPath = ProjectSnapshotService.SnapshotPath(fwDataProject);
        Directory.CreateDirectory(Path.GetDirectoryName(snapshotPath)!);
        File.Copy(RelativePath(relativeSourcePath), snapshotPath, overwrite: true);
        return fwDataProject;
    }

    private static async Task<string> ReadIndentedJson(string path)
    {
        await using var stream = File.OpenRead(path);
        var node = await JsonNode.ParseAsync(stream) ?? throw new InvalidOperationException("Could not parse json node");
        return node.ToJsonString(IndentedDefaultJsonOptions);
    }

    private static string FirstDifference(string expected, string actual)
    {
        var expectedLines = expected.Split('\n');
        var actualLines = actual.Split('\n');
        var line = 0;
        while (line < expectedLines.Length && line < actualLines.Length && expectedLines[line] == actualLines[line]) line++;
        return $"First difference at line {line + 1}: expected '{expectedLines.ElementAtOrDefault(line)?.Trim()}', got '{actualLines.ElementAtOrDefault(line)?.Trim()}'";
    }

    private static readonly JsonSerializerOptions IndentedDefaultJsonOptions = new()
    {
        WriteIndented = true,
    };

    private static string RelativePath(string name, [CallerFilePath] string sourceFile = "")
    {
        return Path.Combine(
            Path.GetDirectoryName(sourceFile) ??
            throw new InvalidOperationException("Could not get directory of source file"),
            name);
    }
}
