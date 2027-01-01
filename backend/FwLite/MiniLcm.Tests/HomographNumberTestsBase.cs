namespace MiniLcm.Tests;

// FwData (LibLCM) and CRDT number homographs by the same rules
public abstract class HomographNumberTestsBase : MiniLcmTestBase
{
    [Fact]
    public async Task CreateEntry_HomographNumberZero_IsAutoAssignedAsHomographsAppear()
    {
        var a = await Api.CreateEntry(new() { LexemeForm = { { "en", "hgr" } }, HomographNumber = 0 });
        (await Api.GetEntry(a.Id))!.HomographNumber.Should().Be(0, "a lone entry has no homographs");

        var b = await Api.CreateEntry(new() { LexemeForm = { { "en", "hgr" } }, HomographNumber = 0 });
        (await Api.GetEntry(a.Id))!.HomographNumber.Should().Be(1);
        (await Api.GetEntry(b.Id))!.HomographNumber.Should().Be(2);

        var c = await Api.CreateEntry(new() { LexemeForm = { { "en", "hgr" } }, HomographNumber = 0 });
        (await Api.GetEntry(c.Id))!.HomographNumber.Should().Be(3);
    }

    [Fact]
    public async Task CreateEntry_ReportsTheHomographItRenumbers()
    {
        var renumbered = new List<Guid>();
        var options = CreateEntryOptions.AsIs with { OnHomographRenumbered = renumbered.Add };
        Task<Entry> Create() => Api.CreateEntry(new() { LexemeForm = { { "en", "hgreport" } } }, options);

        var first = await Create();
        renumbered.Should().BeEmpty("a lone entry has no homographs");

        await Create();
        renumbered.Should().Equal(first.Id);

        await Create();
        renumbered.Should().Equal([first.Id], "a third homograph leaves the others' numbers alone");
    }

    [Fact]
    public async Task CreateEntry_DifferentSecondaryOrder_DoesNotShareHomographNumbers()
    {
        var rootEntry = await Api.CreateEntry(new() { LexemeForm = { { "en", "morphtest" } }, MorphType = MorphTypeKind.Root });
        rootEntry.HomographNumber.Should().Be(0, "lone Root entry should have HomographNumber 0");

        var boundRootEntry = await Api.CreateEntry(new() { LexemeForm = { { "en", "morphtest" } }, MorphType = MorphTypeKind.BoundRoot });
        boundRootEntry.HomographNumber.Should().Be(0, "BoundRoot with different SecondaryOrder should have HomographNumber 0");
    }

    [Fact]
    public async Task CreateEntry_AutoAssignsHomographNumber_WithCitationForm()
    {
        var entry1 = await Api.CreateEntry(new() { LexemeForm = { { "en", "cfLexeme1" } }, CitationForm = { { "en", "cfHomograph" } } });
        entry1.HomographNumber.Should().Be(0, "single entry should have HomographNumber 0");

        var entry2 = await Api.CreateEntry(new() { LexemeForm = { { "en", "cfLexeme2" } }, CitationForm = { { "en", "cfHomograph" } } });
        entry2.HomographNumber.Should().Be(2, "second entry with same CitationForm should get HomographNumber 2");

        entry1 = await Api.GetEntry(entry1.Id) ?? throw new NullReferenceException();
        entry1.HomographNumber.Should().Be(1, "first entry should be updated to HomographNumber 1");
    }

    [Theory]
    [InlineData(0, 0, 1, 2)]
    [InlineData(1, 1, 0, 2)]
    [InlineData(2, 1, 2, 0)]
    public async Task DeletingOne_RenumbersTheOthers(int deleted, params int[] expected)
    {
        var entries = await CreateHomographs("hgdelete" + deleted, 3);

        await Api.DeleteEntry(entries[deleted].Id);

        (await GetNumbers(entries)).Should().Equal(expected);
    }

    [Fact]
    public async Task ChangingAHeadword_RenumbersBothGroups()
    {
        var left = await CreateHomographs("hgleft", 2);
        var joined = await CreateHomographs("hgjoined", 1);

        var after = (await Api.GetEntry(left[0].Id))!;
        var before = after.Copy();
        after.LexemeForm["en"] = "hgjoined";
        await Api.UpdateEntry(before, after);

        (await GetNumbers([.. left, .. joined])).Should().Equal(2, 0, 1);

        before = (await Api.GetEntry(left[1].Id))!;
        after = before.Copy();
        after.CitationForm["en"] = "hgjoined";
        await Api.UpdateEntry(before, after);

        (await GetNumbers([.. left, .. joined])).Should().Equal(2, 3, 1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AWordThatAnotherIsMergedInto_KeepsItsNumber(bool hasCitationForm)
    {
        Entry[] entries = [await Api.CreateEntry(new() { LexemeForm = { ["en"] = hasCitationForm ? "hglexeme" : "hgmerge" }, CitationForm = hasCitationForm ? new() { ["en"] = "hgmerge" } : [] }), .. await CreateHomographs("hgmerge", 1)];
        var source = await Api.CreateEntry(new() { LexemeForm = { ["en"] = "hgsource" }, CitationForm = { ["en"] = "hgcited" } });
        (await GetNumbers(entries)).Should().Equal(1, 2);
        var target = (await Api.GetEntry(entries[0].Id))!;

        await Api.MergeEntries(source, target, target.Copy());

        (await GetNumbers(entries)).Should().Equal(1, 2);
    }

    /// <summary>The old entry has its old number. Written as it is, that would leave a 2 without a 1</summary>
    [Fact]
    public async Task AHomographSavedAsItWas_IsNumberedWithTheOthers()
    {
        var entries = await CreateHomographs("hgundo", 2);
        var before = (await Api.GetEntry(entries[1].Id))!;
        var changed = before.Copy();
        changed.LexemeForm["en"] = "hgother";
        changed = await Api.UpdateEntry(before, changed);
        (await GetNumbers(entries)).Should().Equal(0, 0);

        await Api.UpdateEntry(changed, before);

        (await GetNumbers(entries)).Should().Equal(1, 2);
    }

    private async Task<Entry[]> CreateHomographs(string form, int count)
    {
        var entries = new Entry[count];
        for (var i = 0; i < count; i++) entries[i] = await Api.CreateEntry(new() { LexemeForm = { { "en", form } } });
        return entries;
    }

    /// <returns>0 also for a deleted one</returns>
    private async Task<int[]> GetNumbers(Entry[] entries)
    {
        var numbers = new int[entries.Length];
        for (var i = 0; i < entries.Length; i++) numbers[i] = (await Api.GetEntry(entries[i].Id))?.HomographNumber ?? 0;
        return numbers;
    }
}
