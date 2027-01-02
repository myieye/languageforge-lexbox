using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Infrastructure;
using Xunit.Abstractions;

namespace SyncChecks.Simulator;

/// <summary>
/// The control for work on a word that somebody merges meanwhile: what two FieldWorks users get when one merges B into A, and a meaning of each,
/// while the other works on B. Chorus brings the merged word back, whatever was done in it.
/// </summary>
public class TwoFlexUsersLateWorkTests(ITestOutputHelper output)
{
    private const string Late = "LATE";
    private static readonly string[] Works = ["note", "gloss, combined meaning", "gloss, other meaning", "new meaning", "new example, combined meaning", "nothing"];

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChorusBringsTheMergedWordBack(bool mergeIsSentFirst)
    {
        await using var simulation = await Simulation.StartUnsynced();
        var (x, y) = (await simulation.AddFlexUser("x"), await simulation.AddFlexUser("y"));
        var words = Works.ToDictionary(work => work, _ => (A: Guid.NewGuid(), B: Guid.NewGuid(), A1: Guid.NewGuid(), B1: Guid.NewGuid(), B2: Guid.NewGuid()));
        await x.EditWithApi(async api =>
        {
            foreach (var w in words.Values)
            {
                await api.CreateEntry(new() { Id = w.A, LexemeForm = { ["en"] = "A" }, Senses = [new() { Id = w.A1, Gloss = { ["en"] = "a1" } }] });
                await api.CreateEntry(new() { Id = w.B, LexemeForm = { ["en"] = "B" }, Senses = [new() { Id = w.B1, Gloss = { ["en"] = "b1" } }, new() { Id = w.B2, Gloss = { ["en"] = "b2" } }] });
            }
        });
        await x.SendReceive();
        await y.SendReceive();

        x.EditWithoutTask(cache =>
        {
            var (entries, senses) = (cache.ServiceLocator.GetInstance<ILexEntryRepository>(), cache.ServiceLocator.GetInstance<ILexSenseRepository>());
            NonUndoableUnitOfWorkHelper.Do(cache.ActionHandlerAccessor, () =>
            {
                foreach (var w in words.Values)
                {
                    entries.GetObject(w.A).MergeObject(entries.GetObject(w.B), true);
                    senses.GetObject(w.A1).MergeObject(senses.GetObject(w.B1), true);
                }
            });
        });
        await y.EditWithApi(async api =>
        {
            foreach (var (work, w) in words)
            {
                var entry = (await api.GetEntry(w.B))!;
                var after = entry.Copy();
                if (work == "note") after.Note["en"] = new RichString(Late, "en");
                if (work == "gloss, combined meaning") after.Senses[0].Gloss["en"] = Late;
                if (work == "gloss, other meaning") after.Senses[1].Gloss["en"] = Late;
                if (work == "new meaning") after.Senses.Add(new() { Id = Guid.NewGuid(), Gloss = { ["en"] = Late } });
                if (work == "new example, combined meaning") after.Senses[0].ExampleSentences.Add(new() { Id = Guid.NewGuid(), Sentence = { ["en"] = new RichString(Late, "en") } });
                if (work != "nothing") await api.UpdateEntry(entry, after);
            }
        });
        FlexUser[] order = mergeIsSentFirst ? [x, y, x] : [y, x, y];
        foreach (var user in order) await user.SendReceive();

        foreach (var (work, w) in words)
        {
            var (a, b) = (await x.Read(api => api.GetEntry(w.A)), await x.Read(api => api.GetEntry(w.B)));
            output.WriteLine($"{work}: A = {Show(a)}, B = {Show(b)}");
            (b is null).Should().Be(work == "nothing", work);
        }

        static string Show(Entry? entry) => entry is null ? "gone"
            : $"{entry.Headword()} '{entry.Note["en"].GetPlainText()}' ({string.Join(", ", entry.Senses.Select(s => $"{s.Gloss["en"]}{string.Concat(s.ExampleSentences.Select(e => " + " + e.Sentence["en"].GetPlainText()))}"))})";
    }
}
