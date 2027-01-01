using System.Text.RegularExpressions;
using FwHeadless.Services;
using LcmCrdt.Utils;
using LexCore.Sync;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using SIL.Harmony;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace Testing.FwHeadless.Services;

/// <summary>
/// The merge writes to a copy of the Harmony database. Nobody may see anything of it before it has reached FieldWorks,
/// and what others write in the meantime may not get mixed up with it.
/// </summary>
public class MergeInForkTests(SyncSimulationTemplate template) : IClassFixture<SyncSimulationTemplate>
{
    private const string Initial = SyncSimulation.InitialGloss;

    [Theory]
    [InlineData(CrashPoint.BeforeRecordingTheMerge)]
    [InlineData(CrashPoint.BeforeSavingFwData)]
    public async Task AStopInTheMiddleOfAMerge_ReachesNobody(CrashPoint crash)
    {
        await using var simulation = await template.StartSimulation();
        var before = (await simulation.CommitsOnServer()).Select(c => c.Id).ToArray();
        await simulation.EditInLite("lite");
        simulation.EditInFieldWorks("fieldworks");
        simulation.NextCrash = crash;
        (await simulation.SyncUnlessKilled()).Should().BeNull();

        // what FwHeadless does by itself, at any time
        await simulation.Sync(onlyHarmony: true);

        (await simulation.GlossesInLite()).Should().Be(new SyncSimulation.Glosses("lite", Initial));
        (await simulation.CommitsOnServer()).Select(c => c.Id).Except(before).Should().HaveCount(SyncSimulation.CommitsPerEdit, "only FW Lite's edit is new");
    }

    public static TheoryData<SendReceiveFault?, CrashPoint?, bool> Interruptions
    {
        get
        {
            var data = new TheoryData<SendReceiveFault?, CrashPoint?, bool>();
            // MergeFails needs an edit that arrives during the Send/Receive, and then leaves the same as CrashAfterCommit
            foreach (var fault in Enum.GetValues<SendReceiveFault>().Except([SendReceiveFault.MergeFails])) data.Add(fault, null, true);
            foreach (var crash in Enum.GetValues<CrashPoint>())
            {
                data.Add(null, crash, true);
                // Without an edit in FW Lite, there is nothing to send to FieldWorks
                if (crash is not (CrashPoint.WhileReplacingFwData or CrashPoint.AfterSendReceive)) data.Add(null, crash, false);
            }
            return data;
        }
    }

    /// <summary>
    /// FieldWorks edits a word, and the sync of that is interrupted. Whoever uses FW Lite then either doesn't have that edit yet,
    /// or can change it again. That change has to stay.
    /// </summary>
    [Theory]
    [MemberData(nameof(Interruptions))]
    public async Task WhatFwLiteChangesAfterSeeingFieldWorksEdit_Stays(SendReceiveFault? fault, CrashPoint? crash, bool alsoEditInLite)
    {
        await using var simulation = await template.StartSimulation();
        var liteWord = Initial;
        if (alsoEditInLite) await simulation.EditInLite(liteWord = "lite");
        simulation.EditInFieldWorks("fieldworks");
        simulation.Hub.NextFault = fault;
        simulation.NextCrash = crash;
        (await simulation.SyncUnlessKilled())?.Status.Should().NotBe(SyncJobStatusEnum.Success);
        simulation.Hub.NextFault.Should().BeNull("the fault should have happened");
        simulation.NextCrash.Should().BeNull("the crash should have happened");
        await simulation.Sync(onlyHarmony: true);

        var fieldWorksWord = (await simulation.GlossesInLite()).FieldWorksWord;
        if (fieldWorksWord != Initial) await simulation.EditInLite(simulation.FieldWorksWord, "changed again");
        var expected = new SyncSimulation.Glosses(liteWord, fieldWorksWord == Initial ? "fieldworks" : "changed again");

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(expected);
    }

    /// <summary>
    /// FieldWorks moves a meaning into another word, and the sync of that is interrupted. Who sees the move in FW Lite, moves it back and deletes the old word with it, wants it gone.
    /// Who doesn't have the move yet and deletes the word doesn't know that the meaning is wanted elsewhere.
    /// </summary>
    [Theory]
    [MemberData(nameof(Interruptions))]
    public async Task AMeaningThatFwLiteMovesBackAndDeletesAfterSeeingTheMove_StaysDeleted(SendReceiveFault? fault, CrashPoint? crash, bool alsoEditInLite)
    {
        await using var simulation = await template.StartSimulation();
        var (moved, into) = (simulation.FieldWorksWord, simulation.LiteWord);
        if (alsoEditInLite) await simulation.EditInLite("lite");
        var fieldWorks = simulation.OpenInFieldWorks();
        await fieldWorks.MoveSense(into.EntryId, moved.SenseId, new(null, null), MoveKind.Reparent);
        await simulation.SendFromFieldWorks(fieldWorks);
        simulation.Hub.NextFault = fault;
        simulation.NextCrash = crash;
        (await simulation.SyncUnlessKilled())?.Status.Should().NotBe(SyncJobStatusEnum.Success);
        simulation.Hub.NextFault.Should().BeNull("the fault should have happened");
        simulation.NextCrash.Should().BeNull("the crash should have happened");
        await simulation.Sync(onlyHarmony: true);

        var hasSeenTheMove = (await simulation.InLite(api => api.GetEntry(into.EntryId)))!.Senses.Any(s => s.Id == moved.SenseId);
        await simulation.InLite(async api =>
        {
            if (hasSeenTheMove) await api.MoveSense(moved.EntryId, moved.SenseId, new(null, null), MoveKind.Reparent);
            await api.DeleteEntry(moved.EntryId);
        });
        for (var i = 0; i < 2; i++) (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        Guid[] expected = hasSeenTheMove ? [into.SenseId] : [into.SenseId, moved.SenseId];
        (await simulation.InLite(api => api.GetAllEntries().ToArrayAsync().AsTask())).SelectMany(e => e.Senses).Select(s => s.Id).Should().BeEquivalentTo(expected, "seen: {0}", hasSeenTheMove);
        var after = simulation.OpenInFieldWorks();
        (await after.GetAllEntries().ToArrayAsync()).SelectMany(e => e.Senses).Select(s => s.Id).Should().BeEquivalentTo(expected, "seen: {0}", hasSeenTheMove);
        await simulation.CloseInFieldWorks();
    }

    /// <summary>A device that was offline adds to a word that FieldWorks has merged, and syncs when the server is done with that merge. The server has to know of it by then</summary>
    /// <param name="crash">at the sync that brings the merge</param>
    [Theory]
    [InlineData(null)]
    [MemberData(nameof(CrashPoints))]
    public async Task WhatComesLateForAWordThatFieldWorksMerged_GoesIntoTheOther(CrashPoint? crash)
    {
        await using var simulation = await template.StartSimulation();
        var (merged, into) = (simulation.FieldWorksWord.EntryId, simulation.LiteWord.EntryId);
        await using var device = await simulation.AddDevice();
        var late = await device.Api.CreateSense(merged, new Sense { Gloss = { { "en", "late" } } });
        await simulation.EditInLite("lite");
        await MergeInFieldWorks(simulation, merged, into);
        simulation.NextCrash = crash;
        (await simulation.SyncUnlessKilled())?.Status.Should().Be(SyncJobStatusEnum.Success);
        simulation.NextCrash.Should().BeNull("the crash should have happened");
        await simulation.InLexbox(async (_, lexbox) => (await device.Services.GetRequiredService<DataModel>().SyncWith(lexbox)).IsSynced.Should().BeTrue());

        for (var i = 0; i < 2; i++) (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        Guid[] expected = [simulation.LiteWord.SenseId, simulation.FieldWorksWord.SenseId, late.Id];
        (await simulation.InLite(api => api.GetEntry(into)))!.Senses.Select(s => s.Id).Should().BeEquivalentTo(expected);
        (await simulation.OpenInFieldWorks().GetEntry(into))!.Senses.Select(s => s.Id).Should().BeEquivalentTo(expected);
        await simulation.CloseInFieldWorks();
    }

    /// <summary>Then no sync finishes that merge, and the server has to know of it all the same</summary>
    [Fact]
    public async Task WhatComesLate_AfterAnAdminHadTheSnapshotRegenerated_GoesIntoTheOtherToo()
    {
        await using var simulation = await template.StartSimulation();
        var (merged, into) = (simulation.FieldWorksWord.EntryId, simulation.LiteWord.EntryId);
        await using var device = await simulation.AddDevice();
        var late = await device.Api.CreateSense(merged, new Sense { Gloss = { { "en", "late" } } });
        await MergeInFieldWorks(simulation, merged, into);
        simulation.NextCrash = CrashPoint.BeforeUpload;
        (await simulation.SyncUnlessKilled()).Should().BeNull();
        (await simulation.RegenerateSnapshot(discardPendingMerge: true, preserveAllFieldWorksCommits: true)).Result.Should().BeOfType<Ok>();
        PendingMergeService.Exists(simulation.FwDataProject).Should().BeFalse();
        await simulation.InLexbox(async (_, lexbox) => await device.Services.GetRequiredService<DataModel>().SyncWith(lexbox));

        for (var i = 0; i < 2; i++) (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        (await simulation.InLite(api => api.GetEntry(into)))!.Senses.Select(s => s.Id).Should().Contain(late.Id);
        simulation.Hub.ServerFwData.Should().Contain(late.Id.ToString());
    }

    /// <summary>Everything that can come late, through the server's own sync. The record of the merge is all that it knows from the sync before</summary>
    /// <param name="writtenAfterTheMerge">The device was still offline when the merge was synced, and somebody writes only then</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EverythingThatComesLateForAWordThatFieldWorksMerged_GoesIntoTheOther(bool writtenAfterTheMerge)
    {
        await using var simulation = await template.StartSimulation();
        var (merged, into) = (simulation.FieldWorksWord.EntryId, simulation.LiteWord.EntryId);
        var complexForm = Guid.NewGuid();
        await simulation.InLite(api => api.CreateEntry(new Entry { Id = complexForm, LexemeForm = { { "en", "complex form" } } }));
        await using var device = await simulation.AddDevice();
        if (!writtenAfterTheMerge) await WriteLate();
        await MergeInFieldWorks(simulation, merged, into);
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        if (writtenAfterTheMerge) await WriteLate();
        await simulation.InLexbox(async (_, lexbox) => await device.Services.GetRequiredService<DataModel>().SyncWith(lexbox));

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        // FieldWorks's type for a new complex form comes with the next one
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        (await simulation.Sync()).SyncResult.Should().Be(new SyncResult(0, 0));
        await simulation.InLexbox(async (api, _) => Check((await api.GetEntry(into))!, (await api.GetEntry(complexForm))!));
        await simulation.InLexbox(async (_, lexbox) => await device.Services.GetRequiredService<DataModel>().SyncWith(lexbox));
        Check((await device.Api.GetEntry(into))!, (await device.Api.GetEntry(complexForm))!);
        foreach (var text in new[] { "late meaning", "late speaker", "late example", "late translation", "late note" })
            Regex.Count(simulation.Hub.ServerFwData, text).Should().Be(1, $"FieldWorks has '{text}' once");

        async Task WriteLate()
        {
            var sense = await device.Api.CreateSense(merged, new Sense { Gloss = { { "en", "late meaning" } } });
            await SyncSimulation.SetCustomText(device.Api, new(merged, sense.Id), "late speaker");
            await device.Api.CreateExampleSentence(merged, sense.Id, new ExampleSentence
            {
                Sentence = { { "en", new RichString("late example", "en") } },
                Translations = [new Translation { Id = Guid.NewGuid(), Text = { { "en", new RichString("late translation", "en") } } }]
            });
            var before = (await device.Api.GetEntry(merged))!;
            var after = before.Copy();
            after.Note["en"] = new RichString("late note", "en");
            await device.Api.UpdateEntry(before, after);
            await device.Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries((await device.Api.GetEntry(complexForm))!, after));
        }

        void Check(Entry word, Entry owner)
        {
            word.Senses.Select(s => s.Gloss["en"]).Should().Equal(SyncSimulation.InitialGloss, SyncSimulation.InitialGloss, "late meaning");
            word.Senses[2].CustomFields!.Texts[SyncSimulation.CustomFieldId].Single().Value.GetPlainText().Should().Be("late speaker");
            var example = word.Senses[2].ExampleSentences.Should().ContainSingle().Subject;
            example.Sentence["en"].GetPlainText().Should().Be("late example");
            example.Translations.Should().ContainSingle().Which.Text["en"].GetPlainText().Should().Be("late translation");
            word.Note["en"].GetPlainText().Should().Be("late note");
            owner.Components.Should().ContainSingle().Which.ComponentEntryId.Should().Be(into);
        }
    }

    private static async Task MergeInFieldWorks(SyncSimulation simulation, Guid merged, Guid into)
    {
        var fieldWorks = simulation.OpenInFieldWorks();
        var words = fieldWorks.Cache.ServiceLocator.GetInstance<ILexEntryRepository>();
        NonUndoableUnitOfWorkHelper.Do(fieldWorks.Cache.ActionHandlerAccessor, () => words.GetObject(into).MergeObject(words.GetObject(merged), true));
        await simulation.SendFromFieldWorks(fieldWorks);
    }

    public static TheoryData<CrashPoint?> CrashPoints => [.. Enum.GetValues<CrashPoint>()];

    /// <summary>The snapshot has to say that FieldWorks doesn't have it, also if it waits in a pending merge</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(SendReceiveFault.PushFails)]
    public async Task ARecordingThatTheServerCantFind_StaysInFwLite(SendReceiveFault? fault)
    {
        const string audioWs = "en-Zxxx-x-audio";
        var recording = $"sil-media://localhost/{Guid.NewGuid()}";
        await using var simulation = await template.StartSimulation();
        await simulation.InLexbox(async (api, _) =>
        {
            await api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = audioWs, Name = "audio", Abbreviation = "audio", Font = "Arial", Type = WritingSystemType.Vernacular });
            await api.UpdateEntry(simulation.LiteWord.EntryId, new UpdateObjectInput<Entry>().Set(e => e.CitationForm[audioWs], recording));
        });
        simulation.Hub.NextFault = fault;
        await simulation.Sync();
        simulation.Hub.NextFault.Should().BeNull("the fault should have happened");

        for (var i = 0; i < 2; i++) (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        await simulation.InLexbox(async (api, _) =>
            (await api.GetEntry(simulation.LiteWord.EntryId))!.CitationForm[audioWs].Should().Be(recording));
        simulation.Hub.ServerFwData.Should().Contain(audioWs).And.NotContain($"<AUni ws=\"{audioWs}\">");
    }

    /// <summary>It wasn't written, so the snapshot may not say that FieldWorks has it</summary>
    [Fact]
    public async Task ARecordingWhoseFileArrivesDuringTheMerge_IsSentByTheNextSync()
    {
        const string audioWs = "en-Zxxx-x-audio";
        var fileId = Guid.NewGuid();
        var recording = new MediaUri(fileId, "media.test").ToString();
        await using var simulation = await template.StartSimulation();
        await simulation.InLexbox(async (api, _) =>
        {
            await api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = audioWs, Name = "audio", Abbreviation = "audio", Font = "Arial", Type = WritingSystemType.Vernacular });
            await api.UpdateEntry(simulation.LiteWord.EntryId, new UpdateObjectInput<Entry>().Set(e => e.CitationForm[audioWs], recording));
        });
        simulation.DuringNextMerge = () =>
        {
            simulation.MediaFiles[fileId] = "LinkedFiles/AudioVisual/recording.wav";
            return Task.CompletedTask;
        };
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        simulation.DuringNextMerge.Should().BeNull("the file should have arrived");
        simulation.Hub.ServerFwData.Should().NotContain("recording.wav");

        for (var i = 0; i < 2; i++) (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        await simulation.InLexbox(async (api, _) =>
            (await api.GetEntry(simulation.LiteWord.EntryId))!.CitationForm[audioWs].Should().Be(recording));
        simulation.Hub.ServerFwData.Should().Contain("recording.wav");
    }

    /// <summary>Every kind of change is counted by hand, so sooner or later one isn't. FieldWorks has to get it anyway.</summary>
    [Fact]
    public async Task AChangeThatIsNotCounted_IsSent()
    {
        await using var simulation = await template.StartSimulation();
        await simulation.EditInLite("lite");
        simulation.CountNoFwDataChanges = true;

        (await simulation.Sync()).Should().Be(new SyncJobResult(new SyncResult(0, 0)));

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("lite", Initial));
    }

    /// <summary>The merge doesn't send that edit to FieldWorks, so it may not note that both sides have it.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task AnEditArrivesDuringTheMerge_AndIsMergedByTheNextSync(bool onServer, bool mergeChangesFwData)
    {
        await using var simulation = await template.StartSimulation();
        if (mergeChangesFwData) await simulation.EditInLite("one");
        simulation.EditInFieldWorks("fieldworks");
        simulation.DuringNextMerge = () => onServer ? simulation.EditOnServer("two") : simulation.EditInLite("two");
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        simulation.DuringNextMerge.Should().BeNull("the edit should have been made");

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("two", "fieldworks"));
    }

    /// <summary>As between two people in FW Lite. FieldWorks only wins if the edit in FW Lite was there before the merge.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(CrashPoint.WhileReplacingFwData)]
    [InlineData(CrashPoint.AfterUpload)]
    public async Task AnEditOfTheSameTextDuringTheMerge_IsTheLaterOne_InterruptedOrNot(CrashPoint? crash)
    {
        await using var simulation = await template.StartSimulation();
        simulation.EditInFieldWorks(simulation.LiteWord, "fieldworks");
        // Something to send
        await simulation.EditInLite(simulation.FieldWorksWord, "one");
        simulation.DuringNextMerge = () => simulation.EditInLite("two");
        simulation.NextCrash = crash;
        await simulation.SyncUnlessKilled();
        simulation.DuringNextMerge.Should().BeNull("the edit should have been made");
        simulation.NextCrash.Should().BeNull("the crash should have happened");

        for (var i = 0; i < 2; i++) (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("two", "one"));
    }

    [Fact]
    public async Task GivenUpMerges_LeaveNoCommits()
    {
        await using var simulation = await template.StartSimulation();
        var before = (await simulation.CommitsInLexbox()).Length;
        await simulation.EditInLite("lite");
        simulation.EditInFieldWorks("fieldworks");
        foreach (var crash in new[] { CrashPoint.BeforeRecordingTheMerge, CrashPoint.BeforeSavingFwData })
        {
            simulation.NextCrash = crash;
            (await simulation.SyncUnlessKilled()).Should().BeNull();
            Directory.GetFiles(simulation.FwDataProject.ProjectsPath, "*.sqlite", SearchOption.AllDirectories)
                .Should().HaveCount(2, "the last fork stays until FwHeadless is started again or the next sync, but nothing else");
        }
        simulation.Hub.NextFault = SendReceiveFault.ValidationFails;
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.SendReceiveFailed);

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        // the edit in FW Lite, and the one successful merge of the edit in FieldWorks
        (await simulation.CommitsInLexbox()).Skip(before).Should().HaveCount(2 * SyncSimulation.CommitsPerEdit);
        (await simulation.CommitsOnServer()).Select(c => c.Id).Should().Equal((await simulation.CommitsInLexbox()).Select(c => c.Id));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ASuccessfulSync_LeavesNothingPending(bool editInLite, bool editInFieldWorks)
    {
        await using var simulation = await template.StartSimulation();
        if (editInLite) await simulation.EditInLite("lite");
        if (editInFieldWorks) simulation.EditInFieldWorks("fieldworks");

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        // The status page compares how many commits each has
        (await simulation.CommitsOnServer()).Select(c => c.Id).Should().Equal((await simulation.CommitsInLexbox()).Select(c => c.Id));
        Directory.GetFileSystemEntries(simulation.FwDataProject.ProjectsPath).Select(Path.GetFileName)
            .Should().NotContain("pending_merge");
    }

    [Fact]
    public async Task TheFirstSync_WritesToTheServersOwnDatabase()
    {
        await using var simulation = await template.StartSimulation();

        var clientId = await simulation.ServerClientId();

        (await simulation.CommitsOnServer()).Should().NotBeEmpty().And.OnlyContain(c => c.ClientId == clientId);
    }

    /// <summary>Harmony takes two databases that write with the same client id for one, and then leaves out commits.</summary>
    [Fact]
    public async Task EveryMerge_WritesAsFieldWorks_WithAClientIdOfItsOwn()
    {
        await using var simulation = await template.StartSimulation();
        var serverClientId = await simulation.ServerClientId();
        var before = (await simulation.CommitsInLexbox()).Select(c => c.Id).ToArray();

        simulation.EditInFieldWorks("first");
        await simulation.Sync();
        simulation.EditInFieldWorks("given up");
        simulation.NextCrash = CrashPoint.BeforeRecordingTheMerge;
        await simulation.EditInLite("lite");
        (await simulation.SyncUnlessKilled()).Should().BeNull();
        simulation.EditInFieldWorks("last");
        await simulation.Sync();

        var fromFieldWorks = (await simulation.CommitsInLexbox()).Where(c => !before.Contains(c.Id) && c.Metadata.AuthorName == CommitHelpers.FieldWorksAuthorName).ToArray();
        fromFieldWorks.Should().HaveCount(2 * SyncSimulation.CommitsPerEdit);
        fromFieldWorks.Select(c => c.ClientId).Distinct().Should().ContainSingle().Which.Should().NotBe(serverClientId);
        (await simulation.ServerClientId()).Should().Be(serverClientId);
        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("lite", "last"));
    }

    public enum UploadFault { LexboxIsDown, LexboxGoesDownAfterIt, SomethingIsLeftOut }

    /// <summary>
    /// Nobody should have to press Sync again for that: a Harmony sync has to be enough, which FwHeadless does by itself.
    /// Harmony decides by the time of the last commit what to send, so commits can also be left out without an error.
    /// </summary>
    [Theory]
    [InlineData(UploadFault.LexboxIsDown, false)]
    [InlineData(UploadFault.LexboxIsDown, true)]
    [InlineData(UploadFault.LexboxGoesDownAfterIt, false)]
    [InlineData(UploadFault.LexboxGoesDownAfterIt, true)]
    [InlineData(UploadFault.SomethingIsLeftOut, false)]
    [InlineData(UploadFault.SomethingIsLeftOut, true)]
    public async Task FwLiteGetsAMergeWithTheNextHarmonySync_IfTheUploadFails(UploadFault fault, bool mergeChangesFwData)
    {
        await using var simulation = await template.StartSimulation();
        var liteWord = Initial;
        if (mergeChangesFwData) await simulation.EditInLite(liteWord = "lite");
        simulation.EditInFieldWorks("fieldworks");
        simulation.LoseNextUpload = fault == UploadFault.SomethingIsLeftOut;
        simulation.LoseLexboxAfterUpload = fault == UploadFault.LexboxGoesDownAfterIt;
        simulation.DuringNextMerge = () =>
        {
            simulation.LexboxIsDown = fault == UploadFault.LexboxIsDown;
            return Task.CompletedTask;
        };

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.CrdtSyncFailed);

        simulation.LexboxIsDown = simulation.LoseLexboxAfterUpload = false;
        PendingMergeService.Exists(simulation.FwDataProject).Should().BeFalse();
        await simulation.Sync(onlyHarmony: true);
        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses(liteWord, "fieldworks"));
        (await simulation.CommitsOnServer()).Select(c => c.Id).Should().Equal((await simulation.CommitsInLexbox()).Select(c => c.Id));

        await simulation.EditInLite(simulation.FieldWorksWord, "changed again");
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses(liteWord, "changed again"));
    }

    /// <summary>
    /// FwHeadless is killed when Lexbox has the merge and FwHeadless' own database, which the new snapshot is made from, doesn't.
    /// A snapshot without the merge would make the next sync write FieldWorks' values again.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASentMerge_IsNeverDropped_SoWhatFwLiteChangedSinceStays(bool preserveAllFieldWorksCommits)
    {
        await using var simulation = await template.StartSimulation();
        simulation.EditInFieldWorks("fieldworks");
        simulation.NextCrash = CrashPoint.AfterUpload;
        (await simulation.SyncUnlessKilled()).Should().BeNull();
        await simulation.EditInLite(simulation.FieldWorksWord, "changed again");

        var result = await simulation.RegenerateSnapshot(discardPendingMerge: true, preserveAllFieldWorksCommits: preserveAllFieldWorksCommits);

        if (preserveAllFieldWorksCommits)
        {
            result.Result.Should().BeOfType<Ok>();
            PendingMergeService.Exists(simulation.FwDataProject).Should().BeFalse();
        }
        else
        {
            result.Result.Should().BeOfType<ProblemHttpResult>().Which.StatusCode.Should().Be(StatusCodes.Status409Conflict);
            PendingMergeService.Exists(simulation.FwDataProject).Should().BeTrue();
        }
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses(Initial, "changed again"));
    }

    /// <summary>The fork has all of the merge, so nobody may be told to delete it</summary>
    [Fact]
    public async Task ASentMergeThatOurDatabaseCantTake_KeepsItsFork_AndCanBeFinishedLater()
    {
        await using var simulation = await template.StartSimulation();
        simulation.EditInFieldWorks("fieldworks");
        simulation.NextCrash = CrashPoint.BeforeUpload;
        (await simulation.SyncUnlessKilled()).Should().BeNull();
        await simulation.LetServerDatabaseRefuseCommits();

        var failed = await simulation.RegenerateSnapshot(discardPendingMerge: true, preserveAllFieldWorksCommits: true);

        var problem = failed.Result.Should().BeOfType<ProblemHttpResult>().Subject;
        problem.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
        problem.ProblemDetails.Detail.Should().Contain("disk is full").And.NotContain("by hand");
        PendingMergeService.Exists(simulation.FwDataProject).Should().BeTrue();

        await simulation.LetServerDatabaseTakeCommits();
        (await simulation.RegenerateSnapshot(discardPendingMerge: true, preserveAllFieldWorksCommits: true)).Result.Should().BeOfType<Ok>();
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses(Initial, "fieldworks"));
    }

    /// <summary>Nothing can finish such a merge. An admin has to be told so, and what giving it up costs.</summary>
    [Theory]
    [InlineData(ForkDamage.Missing)]
    [InlineData(ForkDamage.NotADatabase)]
    [InlineData(ForkDamage.Empty)]
    [InlineData(ForkDamage.EmptyAndOpenedSince)]
    [InlineData(ForkDamage.CutInHalf)]
    [InlineData(ForkDamage.ReadableInPart)]
    public async Task ASentMergeWhoseForkIsLost_SaysSo_AndCanBeGivenUpByHand(ForkDamage damage)
    {
        await using var simulation = await template.StartSimulation();
        await simulation.EditInLite("one");
        simulation.NextCrash = CrashPoint.BeforeUpload;
        (await simulation.SyncUnlessKilled()).Should().BeNull();
        var fork = PendingMergeService.ForkPath(simulation.FwDataProject);
        await Damage(fork, damage);

        await FluentActions.Awaiting(() => simulation.Sync()).Should().ThrowAsync<Exception>();
        var refused = await simulation.RegenerateSnapshot(discardPendingMerge: true, preserveAllFieldWorksCommits: true);

        var problem = refused.Result.Should().BeOfType<ProblemHttpResult>().Subject;
        problem.StatusCode.Should().Be(StatusCodes.Status409Conflict, problem.ProblemDetails.Detail);
        problem.ProblemDetails.Detail.Should().Contain("delete the project's pending_merge folder by hand");
        File.Exists(fork).Should().Be(damage != ForkDamage.Missing);

        Directory.Delete(Path.GetDirectoryName(fork)!, recursive: true);
        (await simulation.RegenerateSnapshot(discardPendingMerge: true)).Result.Should().BeOfType<Ok>();
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("one", Initial));
    }

    public enum ForkDamage { Missing, NotADatabase, Empty, EmptyAndOpenedSince, CutInHalf, ReadableInPart }

    private static async Task Damage(string fork, ForkDamage damage)
    {
        if (damage == ForkDamage.EmptyAndOpenedSince)
        {
            // Opening creates the tables, but this process remembers that it has done that for this path
            await using var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={fork};Pooling=False");
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA foreign_keys = OFF; DELETE FROM ProjectData; DELETE FROM Commits;";
            await command.ExecuteNonQueryAsync();
            return;
        }
        // Or what was written last would still be read from there
        File.Delete($"{fork}-wal");
        File.Delete($"{fork}-shm");
        if (damage == ForkDamage.Missing)
        {
            File.Delete(fork);
            return;
        }
        using var file = File.Open(fork, FileMode.Open);
        var length = file.Length;
        if (damage == ForkDamage.Empty) file.SetLength(0);
        if (damage == ForkDamage.CutInHalf) file.SetLength(length / 2);
        if (damage == ForkDamage.NotADatabase) file.Write(Enumerable.Repeat((byte)'x', (int)length).ToArray());
        if (damage == ForkDamage.ReadableInPart)
        {
            // It still opens, and lists its tables
            const int start = 0x10000;
            file.Position = start;
            file.Write(Enumerable.Repeat((byte)'x', (int)length - start).ToArray());
        }
    }

    [Fact]
    public async Task RegeneratingTheSnapshot_LetsLexboxHaveTheSentMergeSoon()
    {
        await using var simulation = await template.StartSimulation();
        simulation.EditInFieldWorks("fieldworks");
        simulation.NextCrash = CrashPoint.BeforeUpload;
        (await simulation.SyncUnlessKilled()).Should().BeNull();

        (await simulation.RegenerateSnapshot(discardPendingMerge: true, preserveAllFieldWorksCommits: true)).Result.Should().BeOfType<Ok>();

        simulation.RequestedHarmonySyncs.Should().Equal([true], "the scheduler drops what is asked for while the project is reserved");
        await simulation.Sync(onlyHarmony: true);
        (await simulation.GlossesInLite()).Should().Be(new SyncSimulation.Glosses(Initial, "fieldworks"));
    }

    [Fact]
    public async Task RegeneratingTheSnapshot_KeepsASentMergeThatDidNotArrive()
    {
        await using var simulation = await template.StartSimulation();
        simulation.EditInFieldWorks("fieldworks");
        simulation.NextCrash = CrashPoint.BeforeUpload;
        (await simulation.SyncUnlessKilled()).Should().BeNull();
        simulation.LoseNextSyncWithFork = true;

        var problem = (await simulation.RegenerateSnapshot(discardPendingMerge: true, preserveAllFieldWorksCommits: true))
            .Result.Should().BeOfType<ProblemHttpResult>().Subject;

        problem.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
        PendingMergeService.Exists(simulation.FwDataProject).Should().BeTrue();
        await simulation.EditInLite(simulation.FieldWorksWord, "changed again");
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses(Initial, "changed again"));
    }

    /// <summary>It's a copy of the whole database, and the next sync of the project may be months away</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMergeThatStopsBeforeItIsRecorded_LeavesNothingOnTheDisk(bool killed)
    {
        await using var simulation = await template.StartSimulation();
        await simulation.EditInLite("lite");
        if (killed)
        {
            simulation.NextCrash = CrashPoint.BeforeRecordingTheMerge;
            (await simulation.SyncUnlessKilled()).Should().BeNull();
            Directory.Exists(simulation.PendingMergeFolder).Should().BeTrue();
            await simulation.StartFwHeadless();
        }
        else
        {
            simulation.DuringNextMerge = () => throw new InvalidOperationException("the merge fails");
            await simulation.Invoking(s => s.Sync()).Should().ThrowAsync<InvalidOperationException>().WithMessage("the merge fails");
        }

        Directory.Exists(simulation.PendingMergeFolder).Should().BeFalse();
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("lite", Initial));
    }

    [Theory]
    [InlineData(CrashPoint.BeforeSavingFwData)]
    [InlineData(CrashPoint.BeforeUpload)]
    public async Task StartingFwHeadless_KeepsARecordedMerge(CrashPoint crash)
    {
        await using var simulation = await template.StartSimulation();
        await simulation.EditInLite("lite");
        simulation.NextCrash = crash;
        (await simulation.SyncUnlessKilled()).Should().BeNull();

        await simulation.StartFwHeadless();

        PendingMergeService.Exists(simulation.FwDataProject).Should().BeTrue();
    }

    /// <summary>FwHeadless runs for a long time, and several parts of it never forget the path of a database.</summary>
    [Fact]
    public async Task EveryFork_HasTheSamePath()
    {
        await using var simulation = await template.StartSimulation();
        var paths = new List<string>();
        for (var i = 0; i < 2; i++)
        {
            simulation.DuringNextMerge = () =>
            {
                paths.AddRange(Directory.GetFiles(Path.Join(simulation.FwDataProject.ProjectsPath, "pending_merge"), "*.sqlite"));
                return Task.CompletedTask;
            };
            (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        }

        paths.Should().HaveCount(2);
        paths[1].Should().Be(paths[0]);
    }
}
