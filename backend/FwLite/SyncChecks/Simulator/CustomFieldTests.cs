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
            var results = await Task.WhenAll(texts.Merge(), dates.Merge());
            results.Should().OnlyContain(r => r.Error == null);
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
    [InlineData(SingleText, "pt", true, "pt=lite")]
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

        output.WriteLine("right after the merge: " + world.FlexText(0, field));
        await world.SettleAndCompare();
        world.FlexText(0, field).Should().Be(expected);
        world.ServerErrors.Should().BeEmpty();
    }

    /// <summary>FLEx Bridge merges by class and name, and the type is one of the attributes</summary>
    [Theory, InlineData(false), InlineData(true)]
    public async Task TwoFlexUsersMakeAFieldWithTheSameNameAndAnotherType(bool remade)
    {
        const string name = "Both";
        await using var world = await Start(output);
        if (remade)
        {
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
        }
        world.X.Edit(cache =>
        {
            AddField(cache, "LexSense", name, CellarPropertyType.String);
            var field = cache.MetaDataCacheAccessor.GetFieldId("LexSense", name, true);
            cache.DomainDataByFlid.SetString(cache.Sense(0, 0).Hvo, field, SIL.LCModel.Core.Text.TsStringUtils.MakeString("single", cache.DefaultAnalWs));
        });
        world.Y.Edit(cache =>
        {
            if (!remade) AddField(cache, "LexSense", name, CellarPropertyType.MultiUnicode);
            SetMulti(cache, 0, "multi", field: name);
            SetMulti(cache, 1, "multi", field: name);
        });
        await world.Y.CommitBeforePulling();
        await world.X.SendReceive();
        (await world.Merge()).Error.Should().BeNull();
        await world.Y.SendReceive();
        output.WriteLine($"after the merge of the two: {string.Join(", ", FlexFields(world.Simulation.ReadHub().Files))}; {world.FlexText(0, name)}; {world.FlexText(1, name)}");

        await world.SettleAndCompare();
        output.WriteLine($"at the end: {string.Join(", ", FlexFields(world.X.ReadFiles()))}; {world.FlexText(0, name)}; {world.FlexText(1, name)}");
        world.ServerErrors.Should().BeEmpty();
    }

    [Theory]
    [InlineData(CrashPoint.Pulled)]
    [InlineData(CrashPoint.PartOfFwLiteWritten)]
    [InlineData(CrashPoint.SyncedButNotWritten)]
    [InlineData(CrashPoint.Synced)]
    [InlineData(CrashPoint.Sent)]
    [InlineData(CrashPoint.HalfNoted)]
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
}
