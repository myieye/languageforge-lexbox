using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.Core.Text;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Every short history of edits to senses without a part of speech, in FW Lite and with the calls that FLEx makes.
/// Each history has two entries of its own, so that one sync covers them all.
/// </summary>
public class SenseHistoryTests : IAsyncLifetime
{
    private readonly SyncFixture _fixture = new();
    private FwDataMiniLcmApi FwDataApi => _fixture.FwDataApi;
    private CrdtMiniLcmApi CrdtApi => _fixture.CrdtApi;
    private IServiceProvider Lcm => FwDataApi.Cache.ServiceLocator;

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    private enum Side { Lite, FLEx }
    private enum Edit { Add, SetPartOfSpeech, ClearPartOfSpeech, Move, Delete }
    private record Step(Side Side, Edit Edit, bool OnAdded);

    private class History(Step[] steps)
    {
        public Step[] Steps { get; } = steps;
        public Guid Source { get; } = Guid.NewGuid();
        public Guid Target { get; } = Guid.NewGuid();
        public Guid Edited { get; } = Guid.NewGuid();
        public Guid Sibling { get; } = Guid.NewGuid();
        public Guid Old { get; } = Guid.NewGuid();
        public Guid Present { get; } = Guid.NewGuid();
        public Guid Added { get; } = Guid.NewGuid();
        public IWfiMorphBundle Word { get; set; } = null!;
        public IWfiMorphBundle ParsedWord { get; set; } = null!;
        public override string ToString() => string.Join(", ", Steps.Select(s => $"{s.Side} {s.Edit}{(s.OnAdded ? " added" : "")}"));
    }

    private static IEnumerable<Step> AllSteps() =>
        from side in Enum.GetValues<Side>()
        from edit in Enum.GetValues<Edit>()
        from onAdded in edit == Edit.Add ? [true] : new[] { false, true }
        select new Step(side, edit, onAdded);

    /// <summary>The first two steps go into one sync, the third into the next</summary>
    private static bool IsPossible(Step[] steps)
    {
        if (steps[0].Side > steps[1].Side) return false; // the sides don't see each other, so this is the same as the reverse
        if (steps.Count(s => s.Edit == Edit.Add) > 1) return false;
        var add = Array.FindIndex(steps, s => s.Edit == Edit.Add);
        var gone = new Dictionary<bool, int>();
        for (var i = 0; i < 3; i++)
        {
            bool Sees(int other) => other < i && (i == 2 || steps[other].Side == steps[i].Side);
            if (steps[i].Edit != Edit.Add && steps[i].OnAdded && (add < 0 || !Sees(add))) return false;
            if (gone.TryGetValue(steps[i].OnAdded, out var deleted) && Sees(deleted)) return false;
            if (steps[i].Edit == Edit.Delete) gone[steps[i].OnAdded] = i;
        }
        return true;
    }

    [Theory]
    [Trait("Category", "Integration")]
    [InlineData(MorphTypeKind.Suffix, false)]
    [InlineData(MorphTypeKind.Stem, true)]
    public async Task EveryShortHistoryEndsTheSameOnBothSides(MorphTypeKind morphType, bool derivationStep)
    {
        var verb = await FwDataApi.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = "verb" } });
        var steps = AllSteps().ToArray();
        var histories = (from a in steps from b in steps from c in steps select new[] { a, b, c })
            .Where(IsPossible).Select(s => new History(s)).ToArray();
        await EditAll(async () =>
        {
            foreach (var h in histories) await Create(h, morphType, derivationStep);
        });
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        foreach (var round in new[] { 0..2, 2..3 })
        {
            foreach (var h in histories)
                foreach (var step in h.Steps[round].Where(s => s.Side == Side.Lite)) await InLite(h, step, verb.Id);
            await EditAll(async () =>
            {
                foreach (var h in histories)
                    foreach (var step in h.Steps[round].Where(s => s.Side == Side.FLEx)) await InFLEx(h, step, verb.Id, derivationStep);
            });
            await _fixture.SyncService.Sync(CrdtApi, FwDataApi, snapshot);
            snapshot = await _fixture.RegenerateAndGetSnapshot();
            var second = await _fixture.SyncService.Sync(CrdtApi, FwDataApi, snapshot);
            second.CrdtChanges.Should().Be(0);
            second.FwdataChanges.Should().Be(0);
        }

        var faults = new List<string>();
        foreach (var h in histories) faults.AddRange((await Faults(h, derivationStep)).Select(f => $"{h}: {f}"));
        var inFLEx = histories.Where(h => h.Steps.All(s => s.Side == Side.FLEx)).ToDictionary(h => h.ToString());
        foreach (var h in histories.Where(h => h.Steps.All(s => s.Side == Side.Lite)))
        {
            var (actual, expected) = (Describe(h), Describe(inFLEx[h.ToString().Replace(nameof(Side.Lite), nameof(Side.FLEx))]));
            if (actual != expected) faults.Add($"{h}: {actual}, but FLEx gives {expected}");
        }
        faults.Should().BeEmpty();
    }

    private async Task Create(History h, MorphTypeKind morphType, bool derivationStep)
    {
        await FwDataApi.CreateEntry(new Entry { Id = h.Source, LexemeForm = { ["en"] = $"a{h.Source:N}" }, MorphType = morphType });
        await FwDataApi.CreateEntry(new Entry { Id = h.Target, LexemeForm = { ["en"] = $"b{h.Target:N}" }, MorphType = morphType });
        AddWithEmptyInfo(h.Target, h.Present);
        foreach (var id in new[] { h.Edited, h.Sibling }) AddWithEmptyInfo(h.Source, id);
        var old = Lcm.GetRequiredService<ILexSenseFactory>().Create(h.Old);
        Entry(h.Source).SensesOS.Add(old);
        if (derivationStep)
            foreach (var id in new[] { h.Source, h.Target })
                Entry(id).MorphoSyntaxAnalysesOC.Add(Lcm.GetRequiredService<IMoDerivStepMsaFactory>().Create());
        h.Word = AnalyseWord(Sense(h.Edited), true);
        h.ParsedWord = AnalyseWord(Sense(h.Edited), false);
    }

    private void AddWithEmptyInfo(Guid entryId, Guid id)
    {
        var sense = Lcm.GetRequiredService<ILexSenseFactory>().Create(id);
        var entry = Entry(entryId);
        entry.SensesOS.Add(sense);
        SetInFLEx(sense, new SandboxGenericMSA { MsaType = entry.PrimaryMorphType.IsAffixType ? MsaType.kUnclassified : MsaType.kStem });
    }

    /// <summary>FLEx itself throws beside a derivation step, so without it for a moment</summary>
    private void SetInFLEx(ILexSense sense, SandboxGenericMSA values)
    {
        var infos = sense.Entry.MorphoSyntaxAnalysesOC;
        var step = infos.OfType<IMoDerivStepMsa>().SingleOrDefault();
        if (step is not null) infos.Remove(step);
        sense.SandboxMSA = values;
        if (step is not null) infos.Add(Lcm.GetRequiredService<IMoDerivStepMsaFactory>().Create());
    }

    private async Task InLite(History h, Step step, Guid verb)
    {
        var id = step.OnAdded ? h.Added : h.Edited;
        // the other side may have deleted it in the first round
        if (step.Edit != Edit.Add && await CrdtApi.GetSense(id) is null) return;
        switch (step.Edit)
        {
            case Edit.Add: await CrdtApi.CreateSense(h.Source, new Sense { Id = id, Gloss = { ["en"] = "added" } }); break;
            case Edit.SetPartOfSpeech: await CrdtApi.SetSensePartOfSpeech(id, verb); break;
            case Edit.ClearPartOfSpeech: await CrdtApi.SetSensePartOfSpeech(id, null); break;
            case Edit.Move: await CrdtApi.MoveSense(h.Target, id, new BetweenPosition(null, h.Present), MoveKind.Reparent); break;
            case Edit.Delete: await CrdtApi.DeleteSense((await CrdtApi.GetSense(id))!.EntryId, id); break;
        }
    }

    private async Task InFLEx(History h, Step step, Guid verb, bool derivationStep)
    {
        var id = step.OnAdded ? h.Added : h.Edited;
        if (step.Edit == Edit.Add)
        {
            AddWithEmptyInfo(h.Source, id);
            return;
        }
        if (!Lcm.GetRequiredService<ILexSenseRepository>().TryGetObject(id, out var sense)) return;
        switch (step.Edit)
        {
            case Edit.SetPartOfSpeech: SetInFLEx(sense, SandboxGenericMSA.Create(sense.GetDesiredMsaType(), Lcm.GetRequiredService<IPartOfSpeechRepository>().GetObject(verb))); break;
            case Edit.ClearPartOfSpeech: SetInFLEx(sense, new SandboxGenericMSA { MsaType = sense.GetDesiredMsaType() }); break;
            case Edit.Move when derivationStep: await FwDataApi.MoveSense(h.Target, id, new BetweenPosition(null, h.Present), MoveKind.Reparent); break;
            case Edit.Move when sense.Entry.Guid != h.Target: Entry(h.Target).SensesOS.Insert(Sense(h.Present).IndexInOwner, sense); break;
            case Edit.Delete: sense.Delete(); break;
        }
    }

    private async Task<List<string>> Faults(History h, bool derivationStep)
    {
        var faults = new List<string>();
        void Check(bool good, string fault) { if (!good) faults.Add(fault); }
        foreach (var id in new[] { h.Source, h.Target })
        {
            var entry = Entry(id);
            var crdt = (await CrdtApi.GetEntry(id))!;
            Check(entry.AllSenses.Select(s => s.Guid).SequenceEqual(crdt.Senses.Select(s => s.Id)), "different senses");
            foreach (var sense in entry.AllSenses)
            {
                var msa = sense.MorphoSyntaxAnalysisRA;
                Check(crdt.Senses.FirstOrDefault(s => s.Id == sense.Guid)?.PartOfSpeechId == msa?.GetPartOfSpeechId(), "different part of speech");
                Check(sense.Guid == h.Old ? msa is null : msa is not null, "grammatical info missing, or added to an old sense");
                Check(msa is null || msa.Owner == entry, "grammatical info of another entry");
            }
            var unused = entry.MorphoSyntaxAnalysesOC.Where(m => m is not IMoDerivStepMsa && entry.AllSenses.All(s => s.MorphoSyntaxAnalysisRA != m)).ToArray();
            Check(unused.Length == 0, "unused grammatical info");
            var infos = entry.MorphoSyntaxAnalysesOC.Select(m => (m.ClassID, m.GetPartOfSpeechId())).ToArray();
            Check(infos.Distinct().Count() == infos.Length, "the same grammatical info twice");
            Check(infos.Count(i => i.ClassID == MoDerivStepMsaTags.kClassId) == (derivationStep ? 1 : 0), "derivation step");
        }
        Check(Sense(h.Sibling).MorphoSyntaxAnalysisRA is { } siblingInfo && siblingInfo.GetPartOfSpeechId() is null, "sibling changed");
        Check(h.ParsedWord.MsaRA == Sense(h.Sibling).MorphoSyntaxAnalysisRA, "word without a sense changed");
        if (h.Word.SenseRA is { } used) Check(h.Word.MsaRA == used.MorphoSyntaxAnalysisRA, "word has other grammatical info than its sense");
        return faults;
    }

    private string Describe(History h) => string.Join(" | ", new[] { h.Source, h.Target }.Select(id =>
    {
        var senses = Entry(id).AllSenses.Select(s =>
            $"{(s.Guid == h.Added ? "added" : s.Guid == h.Edited ? "edited" : "other")} {s.MorphoSyntaxAnalysisRA?.ClassName} {s.MorphoSyntaxAnalysisRA?.GetPartOfSpeechId()}");
        return $"{string.Join(", ", senses.Order())} ({Entry(id).MorphoSyntaxAnalysesOC.Count})";
    }));

    private ILexEntry Entry(Guid id) => FwDataApi.EntriesRepository.GetObject(id);
    private ILexSense Sense(Guid id) => Lcm.GetRequiredService<ILexSenseRepository>().GetObject(id);

    private async Task EditAll(Func<Task> edit) => await FwDataApi.Cache.DoUsingNewOrCurrentUOW("test", "undo test", async () => await edit());

    private IWfiMorphBundle AnalyseWord(ILexSense sense, bool withSense)
    {
        var word = Lcm.GetRequiredService<IWfiWordformFactory>().Create(TsStringUtils.MakeString(Guid.NewGuid().ToString(), FwDataApi.Cache.DefaultVernWs));
        var analysis = Lcm.GetRequiredService<IWfiAnalysisFactory>().Create();
        word.AnalysesOC.Add(analysis);
        var bundle = Lcm.GetRequiredService<IWfiMorphBundleFactory>().Create();
        analysis.MorphBundlesOS.Add(bundle);
        bundle.MorphRA = sense.Entry.LexemeFormOA;
        if (withSense) bundle.SenseRA = sense;
        bundle.MsaRA = sense.MorphoSyntaxAnalysisRA;
        return bundle;
    }
}
