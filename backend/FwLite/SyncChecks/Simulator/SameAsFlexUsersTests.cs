using MiniLcm;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SyncChecks.Checks;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.Simulator;

/// <summary>What the random merges run into and two FLEx users get too. The oracle allows exactly this, see <see cref="DoubledSenses"/>.</summary>
public class SameAsFlexUsersTests(ITestOutputHelper output)
{
    private static readonly Guid ExampleId = Guid.NewGuid();

    // The third meaning of each word with an even number moves to the next word
    private static readonly (string Name, Action<LcmCache, int> Make)[] Edits =
    [
        ("gloss", (cache, entry) => cache.SetGloss(entry, 2, "edited")),
        ("Portuguese gloss", (cache, entry) => cache.SetGloss(entry, 2, "edited", "pt")),
        ("definition", (cache, entry) => cache.SetPlainDefinition(entry, 2, "edited")),
        ("semantic domain", (cache, entry) => cache.AddSemanticDomain(entry, 2, cache.LangProject.SemanticDomainListOA.PossibilitiesOS[0].Guid)),
        ("new example", (cache, entry) => cache.AddExample(entry, 2, "added", ExampleId)),
        ("to the top", (cache, entry) => cache.MoveSense(entry, 2, 0)),
        ("gloss of another meaning", (cache, entry) => cache.SetGloss(entry, 1, "edited")),
        ("citation form of the new word", (cache, entry) => cache.SetCitationForm(entry + 1, "edited")),
        ("nothing", (_, _) => { }),
    ];

    /// <summary>
    /// One person moves a meaning to another word, and a FieldWorks user edits it meanwhile. Whether the first one uses FwLite or FieldWorks, Chorus leaves it
    /// in both words: in the new one without the edit, and in the old one with it. One of them gets a new id.
    /// </summary>
    /// <param name="moveIsSentFirst">Otherwise whoever moved has to merge, which is the server for a move in FwLite</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AMoveInFwLite_EndsAsAMoveInFieldWorks(bool moveIsSentFirst)
    {
        var control = await MovedInFlex(moveIsSentFirst);
        var found = await MovedInFwLite(moveIsSentFirst);
        foreach (var (edit, words) in control) output.WriteLine($"{edit}: {words}");
        output.WriteLine("--- FwLite");
        foreach (var (edit, words) in found) output.WriteLine($"{edit}: {words}");
        found.Should().Equal(control);
    }

    /// <summary>
    /// A meaning with a new gloss is deleted, and somebody who knows of neither adds an example to it. It comes back without the gloss.
    /// A delete in FwLite wins over the gloss even if its author didn't know it, so it ends like a delete by a FieldWorks user who has just received it.
    /// </summary>
    [Fact]
    public async Task ADeletedMeaningThatComesBack_IsAsItsLastEditorHasIt()
    {
        var control = await Run(inFwLite: false);
        control.Should().StartWith("gloss 0.2 glosa 0.2 added");
        (await Run(inFwLite: true)).Should().Be(control);

        static async Task<string> Run(bool inFwLite)
        {
            await using var simulation = await Simulation.Start();
            var (first, last) = (await simulation.AddFlexUser("first"), await simulation.AddFlexUser("last"));
            first.Edit(cache => cache.SetGloss(0, 2, "edited"));
            last.Edit(cache => cache.AddExample(0, 2, "added", ExampleId));
            if (inFwLite)
            {
                var deleting = await simulation.AddFwLiteUser("deleting");
                await deleting.Api.DeleteSense(SimulatedProject.EntryId(0), SimulatedProject.SenseId(0, 2));
                await deleting.Sync();
                await first.SendReceive();
                (await simulation.Server.Merge()).Error.Should().BeNull();
            }
            else
            {
                var deleting = await simulation.AddFlexUser("deleting");
                await first.SendReceive();
                await deleting.SendReceive();
                deleting.Edit(cache => cache.Sense(0, 2).Delete());
                await deleting.SendReceive();
            }
            simulation.ReadHub().Files.Glosses(0).Should().Equal("gloss 0.0", "gloss 0.1");
            await last.SendReceive();
            var files = simulation.ReadHub().Files;
            var sense = files.Objects[SimulatedProject.SenseId(0, 2).ToString()];
            return $"{files.Gloss(0, 2)} {files.Gloss(0, 2, "pt")} {string.Concat(files.Owned(sense, "Examples").SelectMany(e => e.Parts.Where(p => p.Key.Property == "Example")).Select(p => p.Value.Value))}"
                + $" {string.Join(", ", files.Glosses(0))}";
        }
    }

    private static async Task<List<(string, string)>> MovedInFlex(bool moveIsSentFirst)
    {
        await using var simulation = await Simulation.Start();
        var before = simulation.ReadHub().Files;
        var (mover, editor) = (await simulation.AddFlexUser("mover"), await simulation.AddFlexUser("editor"));
        // The same change as the server makes for FwLite
        await mover.EditWithApi(async api =>
        {
            for (var i = 0; i < Edits.Length; i++)
                await api.MoveSense(SimulatedProject.EntryId(i * 2 + 1), SimulatedProject.SenseId(i * 2, 2), new(SimulatedProject.SenseId(i * 2 + 1, 2), null), MoveKind.Reparent);
        });
        editor.Edit(MakeEdits);
        FlexUser[] order = moveIsSentFirst ? [mover, editor, mover] : [editor, mover, editor];
        foreach (var user in order) await user.SendReceive();
        return Describe(before, simulation.ReadHub().Files);
    }

    private static async Task<List<(string, string)>> MovedInFwLite(bool moveIsSentFirst)
    {
        await using var simulation = await Simulation.Start();
        var before = simulation.ReadHub().Files;
        var (mover, editor) = (await simulation.AddFwLiteUser("mover"), await simulation.AddFlexUser("editor"));
        for (var i = 0; i < Edits.Length; i++) await mover.MoveSense(i * 2, 2, i * 2 + 1);
        editor.Edit(MakeEdits);
        await mover.Sync();
        if (!moveIsSentFirst) simulation.Server.Steps.At(MergeStep.Synced, editor.SendReceive);
        (await simulation.Server.Merge()).Error.Should().BeNull();
        await editor.SendReceive();
        (await simulation.Server.Merge()).Error.Should().BeNull();
        await mover.Sync();
        var hub = simulation.ReadHub().Files;
        new Oracle(new EditLog(), FinalState.Read(hub)).Judge(FinalState.Read((await mover.ReadAll()).Entries)).Should().BeEmpty("FwLite has what FieldWorks has");
        return Describe(before, hub);
    }

    private static void MakeEdits(LcmCache cache)
    {
        for (var i = 0; i < Edits.Length; i++) Edits[i].Make(cache, i * 2);
    }

    private static List<(string, string)> Describe(RawProject before, RawProject files)
    {
        var broken = string.Join(", ", Finding.Sum(Ownership.FindNewBreaks(before, files)));
        return [.. Edits.Select((edit, i) => (edit.Name, $"{Word(i * 2)} | {Word(i * 2 + 1)}")), ("broken", broken)];

        string Word(int entry)
        {
            var word = files.Objects[SimulatedProject.EntryId(entry).ToString()];
            return $"{files.Text(SimulatedProject.EntryId(entry), "CitationForm", "seh")} {string.Join("; ", files.Senses(word).Select(Meaning))}";
        }

        string Meaning(RawObject sense)
        {
            var name = SimulatedProject.NameOf(sense.Class, sense.Guid);
            var texts = sense.Parts.Where(part => part.Key.Property is "Gloss" or "Definition" or "SemanticDomains").OrderBy(part => part.Key.ToString()).Select(part => part.Value.Value is { Length: > 0 } text ? text : part.Value.ToString());
            var info = sense.Parts.GetValueOrDefault(new("MorphoSyntaxAnalysis"))?.Element("objsur")?.Attribute("guid")!.Value;
            var owner = info is null ? "none" : files.Objects.GetValueOrDefault(info)?.OwnerId == sense.OwnerId ? "own" : files.Objects.ContainsKey(info) ? "of another word" : "missing";
            return $"{(name.Contains('-') ? "new id" : name)} [{string.Join(", ", texts)}] ({string.Join(", ", files.Owned(sense, "Examples").Select(e => string.Concat(e.Parts.Where(p => p.Key.Property == "Example").Select(p => p.Value.Value))))}) info {owner}";
        }
    }
}
