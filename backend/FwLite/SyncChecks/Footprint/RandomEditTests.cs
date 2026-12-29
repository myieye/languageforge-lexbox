using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SyncChecks.Checks;
using SyncChecks.GeneratedProjects;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.Footprint;

/// <summary>
/// Several random edits before each sync, in FwLite and in FLEx, of words that have everything FwLite doesn't show. None of them deletes anything,
/// so all that FwLite doesn't know of must still be there after each sync, wherever the edits have moved it.
/// </summary>
public class RandomEditTests(ITestOutputHelper output)
{
    private const int EditsPerSync = 5;

    // FwLite supports the first five, and grammatical info is compared by its content
    private static readonly HashSet<string> MayBeDeleted =
        ["LexEntry", "LexSense", "MoStemAllomorph", "MoAffixAllomorph", "LexExampleSentence", "MoStemMsa", "MoInflAffMsa", "MoUnclassifiedAffixMsa", "MoDerivAffMsa", "FsFeatStruc", "FsComplexValue", "FsClosedValue"];

    private static readonly string[] References = ["Sense", "Msa", "Morph"];

    /// <summary>Set it to seeds with commas between them, to run others</summary>
    public const string SeedsVariable = "SYNC_CHECKS_SEEDS";

    public static TheoryData<int> Seeds => [.. (Environment.GetEnvironmentVariable(SeedsVariable) ?? "1,2,4").Split(',').Select(int.Parse)];

    [Theory]
    [MemberData(nameof(Seeds))]
    public async Task NothingGetsLost(int seed)
    {
        var random = new Random(seed);
        await using var workspace = new Workspace();
        var (fwLite, flex) = await SyncedProject.Sena3WithHiddenData.CopyTo(workspace);
        var words = HiddenData.Stems(flex.ReadFiles()).Append(HiddenData.ComplexForm(flex.ReadFiles())).Append(HiddenData.Variant(flex.ReadFiles())).Select(w => w.Guid).ToList();
        var merged = new List<Guid>();
        var findings = new List<Finding>();
        var rounds = int.TryParse(Environment.GetEnvironmentVariable("SYNC_CHECKS_ROUNDS"), out var given) ? given : 3;
        for (var round = 0; round < rounds; round++)
        {
            output.WriteLine($"Round {round}");
            var newPartsOfSpeech = new HashSet<Guid>();
            for (var i = 0; i < EditsPerSync; i++) await EditInFwLite(newPartsOfSpeech);
            await flex.Edit(EditInFlex);
            SyncStepResult sync;
            try
            {
                sync = await SyncStep.Run(fwLite, flex);
            }
            catch (Exception e)
            {
                output.WriteLine($"{e}");
                findings.Add(CrashFinding.From($"Round {round}", e));
                break;
            }
            findings.AddRange(sync.Findings);
            findings.AddRange(SnapshotComparison.Compare(FindingKind.SidesDiffer, await fwLite.Read(), sync.FlexRead));
            findings.AddRange(Ownership.FindNewBreaks(sync.FlexBefore, sync.FlexAfter));
            findings.AddRange(FindLosses(sync.FlexBefore, sync.FlexAfter, newPartsOfSpeech));
            var second = await SyncStep.Run(fwLite, flex);
            findings.AddRange(second.StoredChanges.Select(c => new Finding(FindingKind.SecondSyncNotEmpty, c.Key, c.Value)));
            if (second.ChangedFlex) findings.Add(new(FindingKind.SecondSyncNotEmpty, "FLEx"));
            output.WriteLine($"Findings so far: {string.Join("; ", Finding.Sum(findings))}");
        }
        Finding.Sum(findings).Should().BeEmpty();

        async Task EditInFwLite(HashSet<Guid> newPartsOfSpeech)
        {
            var api = fwLite.UserApi;
            var (word, other) = ((await api.GetEntry(Pick(words)))!, (await api.GetEntry(Pick(words)))!);
            var sense = Pick(word.Senses);
            var kind = random.Next(12);
            output.WriteLine($"  edit {kind}: word {word.Id}, sense {sense.Id}, other {other.Id}");
            switch (kind)
            {
                case 0 or 1 when word.Id != other.Id && word.Senses.Count > 1:
                    await api.MoveSense(other.Id, sense.Id, new BetweenPosition(null, other.Senses[0].Id), MoveKind.Reparent);
                    break;
                case 2 when word.Senses.Count > 1:
                    await api.MoveSense(word.Id, word.Senses[0].Id, new BetweenPosition(word.Senses[^1].Id, null));
                    break;
                case 3 or 4 when word.Id != other.Id:
                    var combined = random.Next(2) == 0 ? new Dictionary<Guid, Guid> { [sense.Id] = other.Senses[0].Id } : null;
                    output.WriteLine($"    combines meanings: {combined is not null}");
                    await api.MergeEntries(word, other, other.Copy(), combined);
                    words.Remove(word.Id);
                    merged.Add(word.Id);
                    break;
                case 5 when merged.Count > 0:
                    var undone = Pick(merged);
                    output.WriteLine($"    undoes the merge of {undone}");
                    await fwLite.RestoreEntry(undone);
                    merged.Remove(undone);
                    words.Add(undone);
                    break;
                case 6:
                    var part = Pick(await api.GetPartsOfSpeech().ToArrayAsync());
                    await api.SetSensePartOfSpeech(sense.Id, part.Id);
                    newPartsOfSpeech.Add(sense.Id);
                    break;
                case 7:
                    await api.CreateSense(word.Id, new() { Id = Guid.NewGuid(), Gloss = { ["en"] = "new" }, PartOfSpeechId = sense.PartOfSpeechId });
                    break;
                case 8 when sense.ExampleSentences.Count > 0:
                    await api.MoveExampleSentence(other.Id, other.Senses[0].Id, sense.ExampleSentences[0].Id, new BetweenPosition(null, null), MoveKind.Reparent);
                    break;
                case 9 when sense.Pictures.Count > 0 && sense.Id != other.Senses[0].Id:
                    await api.MovePicture(other.Id, other.Senses[0].Id, sense.Pictures[0].Id, new BetweenPosition(null, null), MoveKind.Reparent);
                    break;
                case 10:
                    await api.EditEntry(word.Id, e => e.LexemeForm["seh"] = other.LexemeForm["seh"]);
                    break;
                case 11:
                    await api.DeleteEntry(word.Id);
                    await fwLite.RestoreEntry(word.Id);
                    break;
            }
        }

        // What it moves or renames, FwLite may be moving too
        void EditInFlex(ProjectEditor editor)
        {
            var known = editor.Cache.LangProject.LexDbOA.Entries.Where(e => e.PronunciationsOS.Count > 0 && e.SensesOS.Count > 0).OrderBy(e => e.Guid).ToArray();
            var (word, other) = (Pick(known), Pick(known));
            var kind = random.Next(6);
            output.WriteLine($"  edit {kind} in FLEx: word {word.Guid}, other {other.Guid}");
            switch (kind)
            {
                case 0 when word != other && word.SensesOS.Count > 1:
                    other.SensesOS.Insert(0, word.SensesOS[0]);
                    break;
                case 1:
                    editor.Set(word.SensesOS[0], "GeneralNote", ("en", "edited in FLEx"));
                    break;
                case 2 when word.SensesOS.Count > 1:
                    word.SensesOS[0].SensesOS.Insert(0, word.SensesOS[1]);
                    break;
                case 3:
                    editor.Set(editor.Create<ILexEtymology>(word, "Etymology"), "Form", ("seh", $"etymology {random.Next()}"));
                    break;
                case 4 when word.AlternateFormsOS.Count > 0:
                    var (form, allomorph) = (word.LexemeFormOA, word.AlternateFormsOS[0]);
                    word.AlternateFormsOS.Add(form);
                    word.LexemeFormOA = allomorph;
                    break;
                case 5 when word != other && word.LexemeFormOA.ClassID == other.LexemeFormOA.ClassID:
                    other.MergeObject(word, true);
                    words.Remove(word.Guid);
                    break;
            }
        }

        T Pick<T>(IReadOnlyList<T> items) => items[random.Next(items.Count)];
    }

    private IEnumerable<Finding> FindLosses(RawProject before, RawProject after, HashSet<Guid> newPartsOfSpeech)
    {
        // Merges join what two objects have, so a text may be anywhere
        var texts = after.Objects.Values.Where(o => o.Class is not ("LexSense" or "LexEntry")).SelectMany(Texts).Select(t => t.Text).ToHashSet();
        var joined = string.Join('\n', after.Objects.Values.Where(o => o.Class is "LexSense" or "LexEntry").SelectMany(Texts).Select(t => t.Text).Distinct());
        foreach (var (id, old) in before.Objects)
        {
            var now = after.Objects.GetValueOrDefault(id);
            if (now is null)
            {
                // Relations between two words end when they become one
                if (!MayBeDeleted.Contains(old.Class) && old.Class is not ("LexReference" or RawObject.OtherAllomorphClass or "LexEntryRef" or RawObject.VariantClass)) yield return Lost(id, $"{old.Class}.(deleted)");
                // A merge in FwLite writes the texts that the user chose, here always those of the word that stays
                foreach (var (part, text) in Texts(old).Where(t => FwLiteSupport.Of($"{old.Class}.{t.Part.ReportedName}") != Support.Supported && !texts.Contains(t.Text) && !joined.Contains(t.Text)))
                    yield return Lost(id, $"{old.Class}.{part.ReportedName} (nowhere)");
                continue;
            }
            foreach (var reference in References.Where(r => old.Class == "WfiMorphBundle" && old.Has(r) && !now.Has(r)))
            {
                output.WriteLine($"  the {reference} was {old.References(reference)[0]} of {before.Objects.GetValueOrDefault(old.References(reference)[0])?.OwnerId}");
                yield return Lost(id, $"{old.Class}.{reference}");
            }
            // Undoing a merge takes a custom text back from the other word
            if (old.Class is "LexSense" or "LexEntry")
            {
                foreach (var (part, text) in Texts(old).Where(t => FwLiteSupport.Of($"{old.Class}.{t.Part.ReportedName}") == Support.Backlog && !t.Part.Property.StartsWith(PropertyPart.CustomFieldPrefix) && !(now.Parts.GetValueOrDefault(t.Part)?.Value ?? "").Contains(t.Text)))
                    yield return Lost(id, $"{old.Class}.{part.ReportedName}");
            }
            if (old.Class == "LexSense" && !newPartsOfSpeech.Contains(old.Guid) && old.Has("MorphoSyntaxAnalysis"))
            {
                var info = before.Reference(old, "MorphoSyntaxAnalysis");
                var infoNow = after.Reference(now, "MorphoSyntaxAnalysis");
                foreach (var property in new[] { "Stratum", "Slots", "PartOfSpeech", "InflectionClass" })
                    if (info?.References(property).Except(infoNow?.References(property) ?? []).Any() == true) yield return Lost(id, $"{info.Class}.{property}");
                if (info?.Has("MsFeatures") == true && infoNow?.Has("MsFeatures") != true) yield return Lost(id, $"{info.Class}.MsFeatures");
            }
        }

        Finding Lost(string id, string subject)
        {
            output.WriteLine($"  lost: {subject} of {id}");
            return new(FindingKind.Damaged, subject);
        }

        static IEnumerable<(PropertyPart Part, string Text)> Texts(RawObject obj) => obj.Class.StartsWith('(')
            ? []
            : obj.Parts.Where(p => p.Key.WritingSystem is not null && p.Value.Value.Length > 0).Select(p => (p.Key, p.Value.Value));
    }
}
