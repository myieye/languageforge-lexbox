using SIL.LCModel;
using SyncChecks.RawFwData;
using Entry = SyncChecks.Simulator.FlexMerge.Entry;

namespace SyncChecks.Simulator;

/// <summary>
/// Two FLEx users edit at the same time, and then send in this order. One merge covers every rule, because a merge takes long.
/// Each rule has an entry of its own, so that they don't influence each other.
/// </summary>
public class FlexMerge : IAsyncLifetime
{
    public const string First = "first";
    public const string Second = "second";

    public enum Entry
    {
        SameText, OtherWritingSystem, OtherField, SameStyledText, OnlyStyle, FirstDeletes, SecondDeletes, BothAdd, BothReorder,
        ReorderAndAdd, ReorderAndEdit, ReorderAndDelete, MoveOutOfDeleted, MoveTarget, UnknownToFwLite, BothMoveSense, FirstsTarget, SecondsTarget,
    }

    private Simulation _simulation = null!;

    public NewClone Hub { get; private set; } = null!;
    public RawProject FirstsFiles { get; private set; } = null!;
    public RawProject SecondsFiles { get; private set; } = null!;
    public string[] Merges { get; private set; } = [];
    public int MergedFiles { get; private set; }

    public async Task InitializeAsync()
    {
        _simulation = await Simulation.StartUnsynced();
        var first = await _simulation.AddFlexUser(First);
        var second = await _simulation.AddFlexUser(Second);
        first.Edit(FirstEdits);
        second.Edit(SecondEdits);
        first.ReadFiles().Gloss((int)Entry.SameText, 0).Should().Be(First, "the edit has to be in the files");
        second.ReadFiles().Gloss((int)Entry.SameText, 0).Should().Be(Second, "the edit has to be in the files");

        await second.CommitBeforePulling();
        await first.SendReceive();
        var mergedBefore = PrivateRuntime.CountMergedFiles();
        await second.SendReceive();
        MergedFiles = PrivateRuntime.CountMergedFiles() - mergedBefore;
        await first.SendReceive();

        Hub = _simulation.ReadHub();
        FirstsFiles = first.ReadFiles();
        SecondsFiles = second.ReadFiles();
        Merges = _simulation.HgHub.Merges(SimulatedProject.Code);
    }

    private static void FirstEdits(LcmCache cache)
    {
        cache.SetGloss((int)Entry.SameText, 0, First);
        cache.SetGloss((int)Entry.OtherWritingSystem, 0, First);
        cache.SetGloss((int)Entry.OtherField, 0, First);
        cache.SetDefinition((int)Entry.SameStyledText, 0, endIsItalic: true);
        cache.SetDefinition((int)Entry.OnlyStyle, 0, endIsItalic: true);
        cache.Entry((int)Entry.FirstDeletes).Delete();
        cache.SetGloss((int)Entry.SecondDeletes, 0, First);
        cache.AddSense((int)Entry.BothAdd, First);
        cache.MoveSense((int)Entry.BothReorder, from: 0, to: 2);
        cache.MoveSense((int)Entry.ReorderAndAdd, from: 0, to: 2);
        cache.MoveSense((int)Entry.ReorderAndEdit, from: 0, to: 2);
        cache.MoveSense((int)Entry.ReorderAndDelete, from: 0, to: 2);
        cache.Entry((int)Entry.MoveTarget).SensesOS.Add(cache.Sense((int)Entry.MoveOutOfDeleted, 0));
        cache.SetCustomField((int)Entry.UnknownToFwLite, First);
        cache.Entry((int)Entry.FirstsTarget).SensesOS.Add(cache.Sense((int)Entry.BothMoveSense, 0));
    }

    private static void SecondEdits(LcmCache cache)
    {
        cache.SetGloss((int)Entry.SameText, 0, Second);
        cache.SetGloss((int)Entry.OtherWritingSystem, 0, Second, "pt");
        cache.SetDefinition((int)Entry.OtherField, 0, start: Second);
        cache.SetDefinition((int)Entry.SameStyledText, 0, start: Second);
        cache.SetGloss((int)Entry.OnlyStyle, 0, Second);
        cache.SetGloss((int)Entry.FirstDeletes, 0, Second);
        cache.Entry((int)Entry.SecondDeletes).Delete();
        cache.AddSense((int)Entry.BothAdd, Second);
        cache.MoveSense((int)Entry.BothReorder, from: 2, to: 0);
        cache.AddSense((int)Entry.ReorderAndAdd, Second);
        cache.SetGloss((int)Entry.ReorderAndEdit, 1, Second);
        cache.Sense((int)Entry.ReorderAndDelete, 0).Delete();
        cache.Entry((int)Entry.MoveOutOfDeleted).Delete();
        cache.AddPronunciation((int)Entry.UnknownToFwLite, Second);
        cache.Entry((int)Entry.SecondsTarget).SensesOS.Add(cache.Sense((int)Entry.BothMoveSense, 0));
    }

    public async Task DisposeAsync() => await _simulation.DisposeAsync();
}

/// <summary>
/// FLEx Bridge's rules, which decide what must survive when FwHeadless and FLEx users edit at the same time.
/// They are pinned here because an edit that loses by these rules isn't a bug in sync, and any other lost edit is.
/// </summary>
public class FlexMergeTests(FlexMerge merge) : IClassFixture<FlexMerge>
{
    private const string First = FlexMerge.First;
    private const string Second = FlexMerge.Second;

    private RawProject Files => merge.Hub.Files;

    [Fact]
    public void AMergeReallyHappened()
    {
        merge.Merges.Should().Equal($"{Second} + {First}");
        merge.MergedFiles.Should().BePositive("Mercurial has to leave merging to chorusmerge");
    }

    [Fact]
    public void EveryoneHasWhatTheHubHas()
    {
        RawComparison.FindDamage(Files, merge.FirstsFiles).Select(finding => finding.ToString()).Should().BeEmpty();
        RawComparison.FindDamage(Files, merge.SecondsFiles).Select(finding => finding.ToString()).Should().BeEmpty();
    }

    [Fact]
    public void SameText_TheSecondToSendWins_WithANote()
    {
        Files.Gloss((int)Entry.SameText, 0).Should().Be(Second);
        ShouldHaveNote(Entry.SameText, Second);
    }

    [Fact]
    public void SameField_InDifferentWritingSystems_BothSurvive()
    {
        Files.Gloss((int)Entry.OtherWritingSystem, 0).Should().Be(First);
        Files.Gloss((int)Entry.OtherWritingSystem, 0, "pt").Should().Be(Second);
        ShouldHaveNoNote(Entry.OtherWritingSystem);
    }

    [Fact]
    public void DifferentFields_BothSurvive()
    {
        Files.Gloss((int)Entry.OtherField, 0).Should().Be(First);
        Files.Definition((int)Entry.OtherField, 0).Should().Be($"{Second}_bold_ end");
        ShouldHaveNoNote(Entry.OtherField);
    }

    [Fact]
    public void StyledText_IsMergedAsAWhole_SoAStyleIsLostToAnEditElsewhereInTheText()
    {
        Files.Definition((int)Entry.SameStyledText, 0).Should().Be($"{Second}_bold_ end");
        ShouldHaveNote(Entry.SameStyledText, Second);
    }

    [Fact]
    public void AStyle_SurvivesAnEditOfAnotherField()
    {
        Files.Definition((int)Entry.OnlyStyle, 0).Should().Be("plain _bold_* end*");
        Files.Gloss((int)Entry.OnlyStyle, 0).Should().Be(Second);
        ShouldHaveNoNote(Entry.OnlyStyle);
    }

    [Fact]
    public void EditOfAnEntryTheOtherDeletes_BringsTheWholeEntryBack_WhoeverSendsFirst()
    {
        Files.Glosses((int)Entry.FirstDeletes).Should().Equal(Second, "gloss 5.1", "gloss 5.2");
        ShouldHaveNote(Entry.FirstDeletes, Second);
        Files.Glosses((int)Entry.SecondDeletes).Should().Equal(First, "gloss 6.1", "gloss 6.2");
        ShouldHaveNote(Entry.SecondDeletes, First);
    }

    [Fact]
    public void BothAddASense_BothSurvive()
    {
        Files.Glosses((int)Entry.BothAdd).Should().BeEquivalentTo("gloss 7.0", "gloss 7.1", "gloss 7.2", First, Second);
        Files.Glosses((int)Entry.BothAdd)[..3].Should().Equal("gloss 7.0", "gloss 7.1", "gloss 7.2");
    }

    [Fact]
    public void BothReorderAList_TheSecondToSendWins()
    {
        Files.Glosses((int)Entry.BothReorder).Should().Equal("gloss 8.2", "gloss 8.0", "gloss 8.1");
        ShouldHaveNote(Entry.BothReorder, Second);
    }

    [Fact]
    public void AReorder_SurvivesAnAddedOrEditedOrDeletedItem()
    {
        var added = Files.Glosses((int)Entry.ReorderAndAdd);
        added.Should().BeEquivalentTo("gloss 9.0", "gloss 9.1", "gloss 9.2", Second);
        added.Where(gloss => gloss != Second).Should().Equal("gloss 9.1", "gloss 9.2", "gloss 9.0");
        Files.Glosses((int)Entry.ReorderAndEdit).Should().Equal(Second, "gloss 10.2", "gloss 10.0");
        Files.Glosses((int)Entry.ReorderAndDelete).Should().Equal("gloss 11.1", "gloss 11.2");
    }

    [Fact]
    public void ASenseMovedOutOfAnEntryTheOtherDeletes_Survives_AndTheEntryComesBack()
    {
        Files.Glosses((int)Entry.MoveTarget).Should().Equal("gloss 13.0", "gloss 13.1", "gloss 13.2", "gloss 12.0");
        Files.Glosses((int)Entry.MoveOutOfDeleted).Should().Equal("gloss 12.1", "gloss 12.2");
        ShouldHaveNote(Entry.MoveOutOfDeleted, First);
    }

    [Fact]
    public void ASenseMovedToDifferentEntries_EndsUpInBoth_OnceWithANewId()
    {
        Files.Glosses((int)Entry.BothMoveSense).Should().Equal("gloss 15.1", "gloss 15.2");
        Files.Glosses((int)Entry.FirstsTarget).Should().Equal("gloss 16.0", "gloss 16.1", "gloss 16.2", "gloss 15.0");
        Files.Glosses((int)Entry.SecondsTarget).Should().Equal("gloss 17.0", "gloss 17.1", "gloss 17.2", "gloss 15.0");
        Files.OwnedBy((int)Entry.FirstsTarget, "Senses")[3]
            .Should().NotBe(Files.OwnedBy((int)Entry.SecondsTarget, "Senses")[3]);
    }

    [Fact]
    public void FieldsUnknownToFwLite_BothSurvive()
    {
        var entry = SimulatedProject.EntryId((int)Entry.UnknownToFwLite);
        Files.Text(entry, "Custom:Singular", "en").Should().Be(First);
        var pronunciation = Files.OwnedBy((int)Entry.UnknownToFwLite, "Pronunciations").Should().ContainSingle().Subject;
        Files.Text(Guid.Parse(pronunciation), "Form", "seh").Should().Be(Second);
    }

    private void ShouldHaveNote(Entry entry, string winner) => merge.Hub.WinnersInNotes((int)entry).Should().Equal(winner);

    private void ShouldHaveNoNote(Entry entry) => merge.Hub.WinnersInNotes((int)entry).Should().BeEmpty();
}
