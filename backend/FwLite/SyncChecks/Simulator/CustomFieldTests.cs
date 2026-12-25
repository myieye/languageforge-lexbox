using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using Xunit.Abstractions;
using static SyncChecks.Simulator.CustomFieldWorld;

namespace SyncChecks.Simulator;

/// <summary>Custom fields with the real Send/Receive</summary>
public class CustomFieldTests(ITestOutputHelper output)
{
    [Theory, InlineData(SingleText), InlineData(MultiText)]
    public async Task AnEditInFwLite_ReachesEveryone(string field)
    {
        await using var world = await Start(output);
        await world.SetInLite(field, 0, "lite");
        await world.SetInLite(field, 1, null);
        await world.SetInLite(field, 3, "new");
        await world.Lite.Sync();
        (await world.Merge()).Error.Should().BeNull();

        world.FlexText(0, field).Should().Be("en=lite");
        world.FlexText(1, field).Should().BeEmpty();
        world.FlexText(2, field).Should().Be("en=old");
        world.FlexText(3, field).Should().Be("en=new");
        await world.SettleAndCompare();
        world.ServerErrors.Should().BeEmpty();
    }

    /// <summary>The server has the FW Lite edit when the deletion comes, or gets it in the Send/Receive after the merge</summary>
    [Theory, InlineData(SingleText, false), InlineData(SingleText, true), InlineData(MultiText, false), InlineData(MultiText, true)]
    public async Task FlexDeletesAField_WhileFwLiteEditsItsText(string field, bool duringMerge)
    {
        await using var world = await Start(output);
        await world.SetInLite(field, 0, "lite");
        await world.Lite.Sync();
        world.X.Edit(cache => DeleteField(cache, "LexSense", field));
        if (duringMerge) world.Simulation.Server.SendReceives.BeforeNextSendReceive(() => Task.CompletedTask);
        if (duringMerge) world.Simulation.Server.Steps.At(MergeStep.Synced, world.X.SendReceive);
        else await world.X.SendReceive();
        (await world.Merge()).Error.Should().BeNull();

        await world.SettleAndCompare();
        FlexFields(world.X.ReadFiles()).Should().NotContain(f => f.Contains(field));
        world.ServerErrors.Should().BeEmpty();
    }

    [Theory, InlineData(SingleText, true), InlineData(SingleText, false), InlineData(MultiText, true), InlineData(MultiText, false)]
    public async Task OneFlexUserDeletesAField_WhileTheOtherEditsItsText(string field, bool deletionFirst)
    {
        await using var world = await Start(output);
        world.X.Edit(cache => DeleteField(cache, "LexSense", field));
        world.Y.Edit(cache => Set(cache, field, 0, "by y"));
        var (first, second) = deletionFirst ? (world.X, world.Y) : (world.Y, world.X);
        await second.CommitBeforePulling();
        await first.SendReceive();
        await world.SetInLite(field, 1, "lite");
        await world.Lite.Sync();
        (await world.Merge()).Error.Should().BeNull();
        await second.SendReceive();
        output.WriteLine($"after the merge of the two: {string.Join(", ", FlexFields(world.Simulation.ReadHub().Files))}; {world.FlexText(0, field)}");
        (await world.Merge()).Error.Should().BeNull();

        await world.SettleAndCompare();
        output.WriteLine($"at the end: {string.Join(", ", FlexFields(world.X.ReadFiles()))}; {world.FlexText(0, field)}");
        world.ServerErrors.Should().BeEmpty();
    }

    [Theory, InlineData(CellarPropertyType.String), InlineData(CellarPropertyType.MultiUnicode), InlineData(CellarPropertyType.GenDate)]
    public async Task FlexAddsAField_WhileFwLiteSyncs(CellarPropertyType type)
    {
        await using var world = await Start(output);
        await world.SetInLite(SingleText, 0, "lite");
        await world.Lite.Sync();
        world.X.Edit(cache =>
        {
            AddField(cache, "LexSense", "Added", type);
            var field = cache.MetaDataCacheAccessor.GetFieldId("LexSense", "Added", true);
            if (type == CellarPropertyType.String) cache.DomainDataByFlid.SetString(cache.Sense(0, 0).Hvo, field, SIL.LCModel.Core.Text.TsStringUtils.MakeString("added", cache.DefaultAnalWs));
            if (type == CellarPropertyType.MultiUnicode) SetMulti(cache, 0, "added", field: "Added");
        });
        world.Simulation.Server.Steps.At(MergeStep.Synced, world.X.SendReceive);
        (await world.Merge()).Error.Should().BeNull();

        await world.SettleAndCompare();
        world.FlexText(0, SingleText).Should().Be("en=lite");
        FlexFields(world.X.ReadFiles()).Should().Contain(f => f.Contains("Added"));
        if (type != CellarPropertyType.GenDate) (await world.LiteText(0, "Added")).Should().EndWith("=added");
        world.ServerErrors.Should().BeEmpty();
    }

    /// <summary>FLEx Bridge remembers the custom fields of the last project it had</summary>
    [Fact]
    public async Task TheSameFieldNameWithAnotherTypeInAnotherProject()
    {
        await using var texts = await Start(output);
        await using var dates = await Start(output, CellarPropertyType.GenDate);
        for (var i = 0; i < 2; i++)
        {
            await texts.SetInLite(MultiText, 0, $"lite {i}");
            await dates.SetInLite(SingleText, 0, $"lite {i}");
            await texts.Lite.Sync();
            await dates.Lite.Sync();
            texts.X.Edit(cache => SetMulti(cache, 1, $"flex {i}"));
            dates.X.Edit(cache => SetSingle(cache, 1, $"flex {i}"));
            texts.Simulation.Server.Steps.At(MergeStep.Synced, texts.X.SendReceive);
            dates.Simulation.Server.Steps.At(MergeStep.Synced, dates.X.SendReceive);
            // In turn, as in FwHeadless. At the same time, FLEx Bridge checks one project with the fields of the other and takes the commit back
            (await texts.Merge()).Error.Should().BeNull();
            (await dates.Merge()).Error.Should().BeNull();
        }
        await texts.SettleAndCompare();
        await dates.SettleAndCompare();
        texts.FlexText(0, MultiText).Should().Be("en=lite 1");
        texts.FlexText(1, MultiText).Should().Be("en=flex 1");
        dates.FlexText(0, SingleText).Should().Be("en=lite 1");
        dates.FlexText(1, SingleText).Should().Be("en=flex 1");
        texts.ServerErrors.Concat(dates.ServerErrors).Should().BeEmpty();
    }

    [Theory]
    [InlineData(SingleText, "en", false, "en=flex")]
    [InlineData(SingleText, "en", true, "en=lite")]
    [InlineData(SingleText, "pt", false, "en=flex")]
    // FLEx Bridge takes the other one here
    [InlineData(SingleText, "pt", true, "en=flex")]
    [InlineData(MultiText, "en", false, "en=flex")]
    [InlineData(MultiText, "en", true, "en=lite")]
    [InlineData(MultiText, "pt", false, "en=flex, pt=lite")]
    [InlineData(MultiText, "pt", true, "en=flex, pt=lite")]
    public async Task BothEditTheSameText(string field, string liteWs, bool duringMerge, string expected)
    {
        await using var world = await Start(output);
        await world.SetInLite(field, 0, "lite", liteWs);
        await world.Lite.Sync();
        world.X.Edit(cache => Set(cache, field, 0, "flex"));
        if (duringMerge) world.Simulation.Server.Steps.At(MergeStep.Synced, world.X.SendReceive);
        else await world.X.SendReceive();
        (await world.Merge()).Error.Should().BeNull();

        output.WriteLine($"right after the merge: {world.FlexText(0, field)}, notes: {string.Join(", ", world.Simulation.ReadHub().WinnersInNotes(0))}");
        await world.SettleAndCompare();
        world.FlexText(0, field).Should().Be(expected);
        world.ServerErrors.Should().BeEmpty();
    }

    /// <summary>
    /// One FLEx user makes the field again as another type, and the other one edits its old text. FLEx Bridge then leaves texts of the old type in it,
    /// which FieldWorks doesn't show either. (If both make a field with one name and two types, nobody can do a Send/Receive any more, also without FW Lite.)
    /// </summary>
    [Fact]
    public async Task OneFlexUserRemakesAFieldAsAnotherType_WhileTheOtherEditsItsText()
    {
        const string name = "Both";
        await using var world = await Start(output);
        world.X.Edit(cache =>
        {
            AddField(cache, "LexSense", name, CellarPropertyType.MultiUnicode);
            for (var entry = 0; entry < 3; entry++) SetMulti(cache, entry, "old", field: name);
        });
        await world.X.SendReceive();
        await world.Merge();
        await world.Y.SendReceive();
        await world.Lite.Sync();
        await world.SetInLite(name, 2, "lite");
        await world.Lite.Sync();
        world.X.Edit(cache => DeleteField(cache, "LexSense", name));
        world.X.Edit(cache =>
        {
            AddField(cache, "LexSense", name, CellarPropertyType.String);
            var field = cache.MetaDataCacheAccessor.GetFieldId("LexSense", name, true);
            cache.DomainDataByFlid.SetString(cache.Sense(3, 0).Hvo, field, SIL.LCModel.Core.Text.TsStringUtils.MakeString("single", cache.DefaultAnalWs));
        });
        world.Y.Edit(cache => SetMulti(cache, 0, "multi", field: name));
        await world.Y.CommitBeforePulling();
        await world.X.SendReceive();
        (await world.Merge()).Error.Should().BeNull();
        await world.Y.SendReceive();
        output.WriteLine($"after the merge of the two: {string.Join(", ", FlexFields(world.Simulation.ReadHub().Files))}; {world.FlexText(0, name)}");
        (await world.Merge()).Error.Should().BeNull();
        await world.Lite.Sync();
        (await world.LiteText(0, name)).Should().BeEmpty();
        (await world.LiteText(3, name)).Should().EndWith("=single");

        // A new text replaces the old one that nobody sees
        await world.SetInLite(name, 0, "from lite");
        await world.SettleAndCompare();
        world.FlexText(0, name).Should().Be("en=from lite");
        world.ServerErrors.Should().BeEmpty();
    }

    [Theory]
    [InlineData(CrashPoint.Pulled)]
    [InlineData(CrashPoint.PartOfFwLiteWritten)]
    [InlineData(CrashPoint.SyncedButNotWritten)]
    [InlineData(CrashPoint.Synced)]
    [InlineData(CrashPoint.Sent)]
    [InlineData(CrashPoint.Published)]
    [InlineData(CrashPoint.Noted)]
    public async Task TheServerIsKilled(CrashPoint point)
    {
        await using var world = await Start(output);
        await world.SetInLite(SingleText, 0, "lite");
        await world.SetInLite(MultiText, 0, "lite");
        await world.Lite.Sync();
        world.X.Edit(cache =>
        {
            SetSingle(cache, 1, "flex");
            SetMulti(cache, 1, null);
            DeleteField(cache, "LexEntry", "Singular");
            AddField(cache, "LexSense", "Added", CellarPropertyType.MultiUnicode);
            SetMulti(cache, 0, "added", field: "Added");
        });
        await world.X.SendReceive();
        await world.Simulation.CrashDuringMerge(point);
        // Newer edits of the same texts
        await world.SetInLite(SingleText, 0, "lite 2");
        await world.SetInLite(MultiText, 0, null);
        await world.Lite.Sync();
        (await world.Merge()).Error.Should().BeNull();

        await world.SettleAndCompare();
        world.FlexText(0, SingleText).Should().Be("en=lite 2");
        world.FlexText(0, MultiText).Should().BeEmpty();
        world.FlexText(1, SingleText).Should().Be("en=flex");
        world.FlexText(1, MultiText).Should().BeEmpty();
        world.FlexText(0, "Added").Should().Be("en=added");
        FlexFields(world.X.ReadFiles()).Should().NotContain(f => f.Contains("Singular"));
        world.ServerErrors.Should().BeEmpty();
    }

    /// <summary>
    /// The real reset of #214: the repository is replaced by a backup from before a field and a word, and an admin accepts it with the snapshot of that time,
    /// so that the newer word goes back to FieldWorks
    /// </summary>
    [Fact]
    public async Task AnOlderBackupIsAccepted_AndLacksAField()
    {
        const string name = "Later";
        await using var world = await Start(output);
        var hub = world.Simulation.HgHub;
        var backup = hub.FreezeCopy(SimulatedProject.Code);
        var lastCommitInBackup = world.Simulation.Lexbox.Commits[^1].Id;
        world.X.Edit(cache =>
        {
            AddField(cache, "LexSense", name, CellarPropertyType.MultiUnicode);
            SetMulti(cache, 0, "later", field: name);
            cache.AddSense(1, "newer sense");
        });
        await world.X.SendReceive();
        (await world.Merge()).Error.Should().BeNull();
        await world.Lite.Sync();
        await world.SetInLite(name, 1, "later in lite");
        await world.Lite.Sync();
        (await world.Merge()).Error.Should().BeNull();

        await world.Simulation.Server.DeleteRepo();
        Directory.Delete(hub.RepositoryFolder(SimulatedProject.Code), true);
        ProjectFiles.Copy(hub.RepositoryFolder(backup), hub.RepositoryFolder(SimulatedProject.Code));
        (await world.Merge()).Status.Should().Be(LexCore.Sync.SyncJobStatusEnum.ProjectIncompatible);
        (await world.Simulation.Server.AcceptRepo(lastCommitInBackup)).Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.Ok>();

        var result = await world.Merge();
        result.Error.Should().Contain($"LexSense/MultiUnicode/{name}");
        await world.Lite.Sync();
        (await world.LiteText(0, name)).Should().Be("en=later");
        (await world.LiteText(1, name)).Should().Be("en=later in lite");

        // What the message asks for. X and Y still have the newest project, and would bring everything back by themselves
        await world.UseNewFlexUsers();
        world.X.Edit(cache => AddField(cache, "LexSense", name, CellarPropertyType.MultiUnicode));
        await world.X.SendReceive();
        (await world.Merge()).Error.Should().BeNull();
        await world.SettleAndCompare();
        world.FlexText(0, name).Should().Be("en=later");
        world.FlexText(1, name).Should().Be("en=later in lite");
        (await world.Lite.Glosses(1)).Should().Contain("newer sense");
    }

    /// <summary>Nothing in the app does this. The texts of FieldWorks have to come back, and the sync has to come to an end</summary>
    [Fact]
    public async Task ADeviceLosesAField()
    {
        await using var world = await Start(output);
        var other = await world.Simulation.AddFwLiteUser("other");
        foreach (var field in await world.Lite.Api.GetCustomFieldDefinitions().Where(f => f.Class == "LexSense").ToArrayAsync())
            await world.Lite.Api.DeleteCustomFieldDefinition(field.Id);
        await world.Lite.MoveSense(0, 0, 3);
        await other.Api.DeleteSense(SimulatedProject.EntryId(1), SimulatedProject.SenseId(1, 0));
        await world.Lite.Sync();
        // While the server puts the field back
        world.Simulation.Server.Steps.At(MergeStep.Synced, async () => await other.Sync());
        (await world.Merge()).Error.Should().BeNull();
        await other.Sync();

        world.ServerErrors.Should().ContainSingle("the server says that the field was lost");
        await world.SettleAndCompare();
        world.FlexText(0, SingleText).Should().Be("en=old");
        world.FlexText(0, MultiText).Should().Be("en=old");
        world.FlexText(2, SingleText).Should().Be("en=old");
        world.FlexText(1, SingleText).Should().BeEmpty();
        world.ServerErrors.Should().HaveCount(1);
    }
}
