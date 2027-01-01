using Entry = SyncChecks.Simulator.ThreeUserMerge.Entry;

namespace SyncChecks.Simulator;

/// <summary>Who keeps their edit when FwLite and FLEx users edit the same thing. Whatever loses for another reason is lost by a bug.</summary>
public class ThreeUserMergeTests(ThreeUserMerge merge) : IClassFixture<ThreeUserMerge>
{
    private const string FwLite = ThreeUserMerge.FwLite;
    private const string Before = ThreeUserMerge.FlexBefore;
    private const string During = ThreeUserMerge.FlexDuring;
    private const string Server = ThreeUserMerge.Server;

    [Fact]
    public void TheServerReallyMerged()
    {
        merge.Merges.Should().Equal($"{During} + {Before}", $"{Server} + {During}");
        merge.FilesTheServerMerged.Should().BePositive("Mercurial has to leave merging to chorusmerge");
    }

    [Fact]
    public void NothingIsLeftToSync() => merge.CommitsByAnotherMerge.Should().Be(0);

    [Fact]
    public void TheServerLoggedNoErrors() => merge.Simulation.Server.TakeLoggedErrors().Should().BeEmpty();

    [Fact]
    public void DifferentFields_AllReachTheHubInTheFirstMerge()
    {
        merge.HubAfterFirstMerge.Files.Glosses((int)Entry.DifferentFields).Should().Equal(FwLite, Before, During);
        ShouldEndAs(Entry.DifferentFields, FwLite, Before, During);
    }

    [Fact]
    public void SameField_FlexWins_IfItSentBeforeTheMerge() => ShouldEndAs(Entry.SameFieldBefore, Before, "gloss 1.1", "gloss 1.2");

    [Fact]
    public void SameField_FwLiteWins_IfFlexSentDuringTheMerge_AndFlexUsersGetANote()
    {
        ShouldEndAs(Entry.SameFieldDuring, FwLite, "gloss 2.1", "gloss 2.2");
        merge.HubAfterFirstMerge.WinnersInNotes((int)Entry.SameFieldDuring).Should().Equal(Server);
    }

    [Fact]
    public void DeletedInFlex_TheDeleteWins_IfFlexSentBeforeTheMerge() => ShouldEndAs(Entry.FlexDeletesBefore);

    [Fact]
    public void DeletedInFlex_TheEditWins_IfFlexSentDuringTheMerge() => ShouldEndAs(Entry.FlexDeletesDuring, FwLite, "gloss 6.1", "gloss 6.2");

    [Fact]
    public void DeletedInFwLite_TheEditWins_IfFlexSentDuringTheMerge() => ShouldEndAs(Entry.FwLiteDeletesDuring, During, "gloss 5.1", "gloss 5.2");

    // Sync deletes it from FLEx. But when the second FLEx user merged with the first, Chorus set DateModified of every entry it merged,
    // so to the server's merge it looks as if the second user had edited the entry too. HeadlessServerTests has the case without that user.
    [Fact]
    public void DeletedInFwLite_TheEntryComesBack_IfAnotherFlexUserSendsDuringTheMerge()
    {
        ShouldEndAs(Entry.FwLiteDeletesBefore, Before, "gloss 3.1", "gloss 3.2");
        merge.HubAfterFirstMerge.WinnersInNotes((int)Entry.FwLiteDeletesBefore).Should().Equal(During);
    }

    /// <param name="glosses">None if the entry has to be gone</param>
    private void ShouldEndAs(Entry entry, params string[] glosses)
    {
        merge.InHub[(int)entry].Should().Equal(glosses);
        merge.InFlex[(int)entry].Should().Equal(glosses);
        merge.InFwLite[(int)entry].Should().Equal(glosses);
        merge.OnNewDevice[(int)entry].Should().Equal(glosses);
    }
}
