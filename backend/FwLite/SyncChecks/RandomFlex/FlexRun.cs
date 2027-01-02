using System.Diagnostics;
using System.Text.RegularExpressions;
using MiniLcm.Models;
using SIL.LCModel;
using SyncChecks.Checks;
using SyncChecks.GeneratedProjects;
using SyncChecks.Projects;
using SyncChecks.RawFwData;

namespace SyncChecks.RandomFlex;

/// <summary>A fault of the test, so it isn't a finding.</summary>
public class StepGeneratorFailed(Exception inner) : Exception("Choosing a step failed", inner);

/// <param name="Done">What was done between each two syncs</param>
/// <param name="Details">Which objects the findings are about, without text</param>
public record FlexResult(PlanResult Result, IReadOnlyList<IReadOnlyList<DoneEdit>> Done, IReadOnlyList<string> Details);

/// <summary>
/// Plays a plan: edits in FieldWorks with LibLCM alone, and after each <c>sync</c> what FwHeadless does.
/// FwLite must then show what a new import would, and the FieldWorks files may not have changed.
/// </summary>
public static partial class FlexRun
{
    public const string Sync = "sync";

    /// <summary>One where every field has a value, and one with the oddities of old projects. Without the 1,800 semantic domains, which take most of the time.</summary>
    public static IReadOnlyDictionary<string, SyncedProject> Projects { get; } = new Dictionary<string, SyncedProject>
    {
        ["full"] = new(workspace => workspace.AddGeneratedProject("full", FilledInProject.AnalysisWritingSystems, FilledInProject.VernacularWritingSystems, cache =>
        {
            RemoveSemanticDomains(cache);
            FilledInProject.Fill(cache);
            RemoveInfoInOtherWords(cache);
            cache.ActionHandlerAccessor.Commit();
        })),
        ["untidy"] = new(workspace => workspace.AddGeneratedProject("untidy", UntidyProject.AnalysisWritingSystems, UntidyProject.VernacularWritingSystems, cache =>
        {
            RemoveSemanticDomains(cache);
            UntidyProject.Fill(cache, without: UntidyProject.OwnScenario);
        })),
    };

    public static readonly Dictionary<string, TimeSpan> Times = [];

    private static void RemoveSemanticDomains(LcmCache cache) =>
        SIL.LCModel.Infrastructure.NonUndoableUnitOfWorkHelper.Do(cache.ActionHandlerAccessor, () => cache.LangProject.SemanticDomainListOA.PossibilitiesOS.Clear());

    /// <summary>
    /// Grammatical info can be made of others (Components). When LibLCM takes one out or replaces it, it deletes that one through the word of the first,
    /// so if it belongs to another word, that still lists it in the file. No screen of FieldWorks fills this field, and every second plan would end there.
    /// </summary>
    private static void RemoveInfoInOtherWords(LcmCache cache) =>
        SIL.LCModel.Infrastructure.NonUndoableUnitOfWorkHelper.Do(cache.ActionHandlerAccessor, () =>
        {
            var all = cache.ServiceLocator.GetInstance<IMoMorphSynAnalysisRepository>().AllInstances().ToArray();
            foreach (var info in all)
                for (var i = info.ComponentsRS.Count - 1; i >= 0; i--)
                    if (info.ComponentsRS[i].Owner != info.Owner) info.ComponentsRS.RemoveAt(i);
            if (all.Any(info => !info.IsValidObject)) throw new InvalidOperationException("This deleted some of them, through the wrong word");
        });

    /// <param name="next">The next step, or null at the end. A step that can't be done is left out of the result.</param>
    /// <param name="compareWithImport">Instead of only with FieldWorks as our bridge reads it. Takes longer.</param>
    /// <param name="passKnown">Goes on after a known failure, or random plans would hardly get any further</param>
    public static async Task<FlexResult> Play(string project, Func<FlexObjects, LcmCache, int, string?> next, bool compareWithImport = false, bool passKnown = false)
    {
        await using var workspace = new Workspace();
        var (fwLite, flex) = await Timed("copy", () => Projects[project].CopyTo(workspace));
        var (objects, steps, parts, details) = (new FlexObjects(), new List<string>(), new List<IReadOnlyList<DoneEdit>>(), new List<string>());
        var start = flex.ReadFiles();
        var (atEnd, isRefused) = (false, false);
        while (!atEnd)
        {
            var done = new List<DoneEdit>();
            var typed = new List<Typed>();
            var unsure = new HashSet<(Guid, string, string?)>();
            var inFwLite = new FwLiteSteps(objects, fwLite.UserApi);
            try
            {
                await Timed("edit", async () =>
                {
                    using (var api = flex.Open())
                    {
                        // After a save LibLCM can't undo any more
                        api.StopAutoSave();
                        objects.Use(api.Cache);
                        var editor = new FlexSteps(objects, api.Cache);
                        var tried = 0;
                        while (true)
                        {
                            string? step;
                            try { step = next(objects, api.Cache, steps.Count + tried); }
                            catch (Exception e) { throw new StepGeneratorFailed(e); }
                            atEnd = step is null;
                            if (step is null or Sync) break;
                            try
                            {
                                if (step.StartsWith("lite ")) done.Add(await inFwLite.Do(step));
                                else done.AddRange(editor.Do(step));
                                steps.Add(step);
                            }
                            catch (StepNotPossible) { tried++; }
                            catch (Exception e)
                            {
                                // LibLCM refuses what some screens would not have offered. It doesn't always take back what it had done until then,
                                // such as moved meanings, which are then in two words. So this plan proves nothing from here on
                                isRefused = atEnd = true;
                                lock (Refused) Refused[$"{Digits().Replace(step, "")}: {e.GetBaseException().GetType().Name}"] = e.GetBaseException().Message;
                                break;
                            }
                        }
                        (typed, unsure) = (editor.Texts, editor.Unsure);
                        inFwLite.MergedInFlex.UnionWith(editor.MergedInto);
                        api.Cache.ServiceLocator.WritingSystemManager.Save();
                        api.Save();
                    }
                    await flex.CloseAndWaitUntilWritten();
                    return 0;
                });
            }
            // LibLCM can't take back the refused step here either, and that is the end of this plan anyway
            catch (Exception) when (isRefused) { }
            catch (Exception e) when (e is not StepGeneratorFailed)
            {
                details.Add(e.GetBaseException().ToString());
                return Failed([new(FindingKind.RejectedByFlex, $"Save: {e.GetBaseException().GetType().Name}")], "on saving in FieldWorks");
            }
            if (isRefused || (done.Count == 0 && atEnd && steps.Count > 0)) break;
            parts.Add([.. done]);
            steps.Add(Sync);
            // What FwLite knows of a word that was merged is now in the other one. If FwLite deleted that, the merged one comes back
            if (inFwLite.Entries.Count > 0) inFwLite.Entries.UnionWith(done.Where(d => d.How is "merged into" or "merged").Select(d => d.Root.ToString()));
            // LibLCM itself can leave these, and then a sync isn't to blame for what follows
            var saved = flex.ReadFiles();
            if (References(saved).Except(References(start)).ToArray() is { Length: > 0 } broken)
            {
                details.AddRange(broken.Select(b => Describe(b, start)));
                return Failed(Finding.Sum(broken.Select(b => new Finding(FindingKind.RejectedByFlex, $"Edit in FieldWorks: {b.Subject} refers to something that is gone"))), "before the sync");
            }
            if (ListedTwice(saved).ToArray() is { Length: > 0 } twice)
            {
                details.AddRange(twice.Select(t => $"{t.Subject} of {t.Id}: {t.Target}"));
                return Failed(Finding.Sum(twice.Select(t => new Finding(FindingKind.RejectedByFlex, $"Edit in FieldWorks: {t.Subject} has something twice"))), "before the sync");
            }
            var findings = await SyncAndJudge(workspace, fwLite, flex, details, compareWithImport, passKnown, typed, unsure, inFwLite);
            if (findings.Count > 0) return Failed(findings, $"at sync {parts.Count}");
        }
        return new(new(steps, [], "no findings"), parts, Named());

        FlexResult Failed(IReadOnlyList<Finding> findings, string when) => new(new(steps, findings, when), parts, Named());
        string[] Named() => [.. details.Select(d => Id().Replace(d, id => objects.NameOf(Guid.Parse(id.Value)) ?? id.Value))];
    }

    /// <summary>References to objects that don't exist</summary>
    private static IEnumerable<(string Id, string Subject, string Target)> References(RawProject project) => project.Objects.Values
        .SelectMany(o => o.Parts.Where(p => p.Key != RawObject.PartOfSpeech).SelectMany(p => p.Value.Elements("objsur").Select(target => target.Attribute("guid")!.Value)
            .Where(target => !project.Objects.ContainsKey(target)).Select(target => (o.Id, $"{o.Class}.{p.Key.ReportedName}", target))));

    private static IEnumerable<(string Id, string Subject, string Target)> ListedTwice(RawProject project) => project.Objects.Values
        .SelectMany(o => o.Parts.SelectMany(p => p.Value.Elements("objsur").Where(r => r.Attribute("t")?.Value == "o").CountBy(r => r.Attribute("guid")!.Value)
            .Where(c => c.Value > 1).Select(c => (o.Id, $"{o.Class}.{p.Key.ReportedName}", c.Key))));

    /// <summary>What it was, and what referred to it. No text.</summary>
    private static string Describe((string Id, string Subject, string Target) broken, RawProject start) =>
        $"{broken.Subject} of {broken.Id}, {start.Objects.GetValueOrDefault(broken.Target)?.Class} {broken.Target}, which was in "
        + string.Join(", ", start.Objects.Values.SelectMany(o => o.Parts.Where(p => p.Value.Elements("objsur").Any(r => r.Attribute("guid")!.Value == broken.Target)).Select(p => $"{o.Class}.{p.Key.ReportedName} {o.Id}")));

    public static readonly SortedDictionary<string, string> Refused = [];

    /// <param name="steps">The first says which project, such as <c>in full</c></param>
    public static async Task<FlexResult> Play(IReadOnlyList<string> steps, bool compareWithImport = true, bool passKnown = false)
    {
        var at = 0;
        var result = await Play(steps[0][3..], (_, _, _) => ++at < steps.Count ? steps[at] : null, compareWithImport, passKnown);
        return result with { Result = result.Result with { Steps = [steps[0], .. result.Result.Steps] } };
    }

    private static async Task<IReadOnlyList<Finding>> SyncAndJudge(Workspace workspace, FwLiteProject fwLite, FlexProject flex, List<string> details, bool compareWithImport, bool passKnown, IReadOnlyList<Typed> typed, HashSet<(Guid, string, string?)> unsure, FwLiteSteps inFwLite)
    {
        var findings = new List<Finding>();
        var step = "Sync";
        try
        {
            var first = await Timed("sync", () => SyncStep.Run(fwLite, flex));
            findings.AddRange(first.Findings);
            NameUnknownLinks(first.FlexRead);
            NameUnknownLinks(first.FwLiteRead);
            var differences = SnapshotComparison.Compare(FindingKind.SidesDiffer, first.FlexRead, first.FwLiteRead);
            findings.AddRange(differences);
            if (inFwLite.Entries.Count > 0) findings.AddRange(JudgeBothSides(first, typed, unsure, inFwLite, details));
            else
            {
                var damage = RawComparison.FindDamage(first.FlexBefore, first.FlexAfter, details, out var onlyCorrectsHomographNumbers);
                // As in a replay: FieldWorks can leave wrong numbers, which the sync puts right. Both sides have to agree then.
                findings.AddRange(onlyCorrectsHomographNumbers ? damage.Where(f => f.Subject != RawComparison.CorrectedHomographNumber) : damage);
                if (first.ChangedFlex && !onlyCorrectsHomographNumbers) findings.Add(new(FindingKind.Echo, "FLEx files"));
            }
            findings.AddRange(References(first.FlexAfter).Except(References(first.FlexBefore)).Select(b => new Finding(FindingKind.BrokenOwnership, $"{b.Subject} refers to something that is gone")));
            if (New().Count > 0) return New();

            if (compareWithImport)
            {
                step = "Import";
                // With it, it would be a sync
                File.Delete(flex.SyncedStatePath);
                var fresh = await Timed("import", () => workspace.Import(flex, $"fresh-{Guid.NewGuid():N}"));
                var imported = await fresh.Read();
                NameUnknownLinks(imported);
                // A new import doesn't get a writing system that is hidden in FieldWorks, and FwLite keeps it (#3204), so their headwords can be in different ones
                var sameWritingSystems = imported.WritingSystems.Vernacular.Select(ws => ws.WsId).SequenceEqual(first.FwLiteRead.WritingSystems.Vernacular.Select(ws => ws.WsId));
                findings.AddRange(SnapshotComparison.Compare(FindingKind.DiffersFromImport, imported, first.FwLiteRead).Where(f => sameWritingSystems || !f.Subject.EndsWith("Headword")));
                // The import is the last that saved the synced state
                await fwLite.SaveSyncedState(flex);
            }
            step = "Sync again";
            var again = await Timed("sync again", () => SyncStep.Run(fwLite, flex));
            findings.AddRange(again.Findings);
            findings.AddRange(again.StoredChanges.Select(c => new Finding(FindingKind.SecondSyncNotEmpty, c.Key, c.Value)));
            if (again.ChangedFlex) findings.Add(new(FindingKind.SecondSyncNotEmpty, "FLEx files"));
        }
        catch (Exception e)
        {
            findings.Add(CrashFinding.From(step, e));
            details.Add(e.GetBaseException().ToString());
        }
        return New();

        IReadOnlyList<Finding> New() => [.. Finding.Sum(findings).Where(f => !FlexKnownFailures.IsAllowed(f) && (!passKnown || !FlexKnownFailures.IsPassed(f)))];
    }

    /// <summary>Proposed, as in <see cref="Twins.TwinRules"/>: a link to a word without any text has no headword in FwLite, and "(Unknown)" in FieldWorks.</summary>
    private static void NameUnknownLinks(ProjectSnapshot snapshot)
    {
        foreach (var link in snapshot.Entries.SelectMany(e => e.Components.Concat(e.ComplexForms)))
            (link.ComponentHeadword, link.ComplexFormHeadword) = (link.ComponentHeadword ?? Entry.UnknownHeadword, link.ComplexFormHeadword ?? Entry.UnknownHeadword);
        foreach (var link in snapshot.Entries.SelectMany(e => e.VariantOf.Concat(e.Variants)))
            (link.MainHeadword, link.VariantHeadword) = (link.MainHeadword ?? Entry.UnknownHeadword, link.VariantHeadword ?? Entry.UnknownHeadword);
    }

    /// <summary>What FwLite knows may have changed where somebody edited in FwLite, and everything else has to be as FieldWorks left it.</summary>
    private static IEnumerable<Finding> JudgeBothSides(SyncStepResult sync, IReadOnlyList<Typed> typed, HashSet<(Guid, string, string?)> unsure, FwLiteSteps inFwLite, List<string> details)
    {
        foreach (var lost in FwLiteSteps.FindLost(typed, inFwLite.Texts, unsure, inFwLite.MergedInFlex, sync.FlexAfter)) yield return lost;
        var (before, after) = (sync.FlexBefore, sync.FlexAfter);
        var homographs = new HomographNumbers(after.Objects);
        var comparison = new List<string>();
        RawComparison.FindDamage(before, after, comparison);
        foreach (var change in comparison)
        {
            // "Kind: Class.Property, id of owner: value before | the same | value now"
            if (ChangeDetail().Match(change) is not { Success: true } match) continue;
            var (kind, subject, id) = (match.Groups[1].Value, match.Groups[2].Value, match.Groups[3].Value);
            if (subject.EndsWith(RawComparison.Deleted) ? IsGoneWithADelete(id) : IsExpected(subject, id, Ids(match.Groups[4].Value), Ids(match.Groups[5].Value))) continue;
            details.Add(change);
            yield return new(Enum.Parse<FindingKind>(kind), subject);
        }

        bool IsExpected(string subject, string id, string[] old, string[] now)
        {
            // A new word or another form can be a homograph of any other, but the numbers have to be right
            if (subject.StartsWith("LexEntry.HomographNumber")) return homographs.IsRight(id);
            // Only what refers to something that is gone went, and that is judged itself
            if (old.Length > now.Length && old.Where(after.Objects.ContainsKey).SequenceEqual(now)) return true;
            // FwLite moves and deletes only the meaning itself. Its subsenses stay behind, see SeparateSubsenses
            if (subject == "LexSense.Senses") return old.Except(now).Concat(now.Except(old)).All(sense => IsMovedOrDeleted(sense) || IsMovedOrDeleted(before.Objects.GetValueOrDefault(sense)?.OwnerId));
            // A meaning takes the grammatical info along that is still in its old word
            if (subject == "LexEntry.MorphoSyntaxAnalyses" && old.Except(now).All(info => after.Objects.GetValueOrDefault(info)?.OwnerId is not { } owner || IsEdited(owner))) return true;
            if (subject is "MoStemMsa.(owner)" or "MoInflAffMsa.(owner)" or "MoDerivAffMsa.(owner)" or "MoUnclassifiedAffixMsa.(owner)" or "MoDerivStepMsa.(owner)") return IsEdited(id);
            // Senses share grammatical info, so what is in it may only change if FwLite edited each one that had it. It can be in a word that FwLite didn't edit
            if (InfoOf(id) is { } changed && (changed != id || !subject.Contains('(')))
                return before.Objects.ContainsKey(changed) ? UsersOf(before, changed) is { Length: > 0 } users && users.All(inFwLite.Senses.Contains)
                    : IsEdited(changed) || UsersOf(after, changed).Any(inFwLite.Senses.Contains);
            if (subject == "LexEntry.DateModified" && HasLost(id, "MorphoSyntaxAnalyses")) return true;
            if (subject == "LexRefType.DateModified" && HasLost(id, "Members")) return true;
            return IsEdited(id) && (FwLiteSupport.Of(subject) == Support.Supported || subject.Contains('(') || MayFollow.Contains(subject.Split('.')[1]));
        }

        bool IsGoneWithADelete(string id)
        {
            var obj = before.Objects[id];
            // The sync makes grammatical info anew. LibLCM leaves that of a subsense in the word that it was moved out of
            if (obj.Class.EndsWith("Msa")) return IsEdited(id) || UsersOf(before, id).Any(IsEdited);
            if (obj.Class.StartsWith("Fs")) return IsEdited(id) || (obj.OwnerId is { } of && IsGone(of) && IsGoneWithADelete(of));
            if (inFwLite.Deleted.Contains(Guid.Parse(id))) return true;
            // LibLCM deletes a relation with one word left, and a link that links nothing is none
            if (obj.Class == "LexReference" && obj.References("Targets").Any(IsGone)) return true;
            if (obj.Class is "LexEntryRef" or RawObject.VariantClass && obj.References("ComponentLexemes") is { Length: > 0 } components && components.All(IsGone)) return true;
            // A subsense stays when FwLite deletes only its parent, not when it deletes the word
            return obj.OwnerId is { } owner && IsGone(owner) && IsGoneWithADelete(owner) && !(obj.Class == "LexSense" && before.Objects[owner].Class == "LexSense" && inFwLite.Deleted.Contains(Guid.Parse(owner)) && !inFwLite.Deleted.Contains(Guid.Parse(RootOf(before, id))));
        }

        static string[] UsersOf(RawProject project, string info) => [.. project.Objects.Values.Where(o => o.Class == "LexSense" && o.References("MorphoSyntaxAnalysis").Contains(info)).Select(o => o.Id)];
        string? InfoOf(string? id)
        {
            while (id is not null && (after.Objects.GetValueOrDefault(id) ?? before.Objects.GetValueOrDefault(id)) is { } obj && !obj.Class.EndsWith("Msa")) id = obj.Class.StartsWith("Fs") ? obj.OwnerId : null;
            return id;
        }
        bool HasLost(string id, string property) => before.Objects[id].References(property).Except(after.Objects[id].References(property)).Any();
        bool IsGone(string id) => !after.Objects.ContainsKey(id);
        bool IsMovedOrDeleted(string? id) => id is not null && Guid.Parse(id) is var guid && (inFwLite.Moved.Contains(guid) || inFwLite.Deleted.Contains(guid));
        bool IsEdited(string id) => inFwLite.Entries.Contains(RootOf(after, id)) || inFwLite.Entries.Contains(RootOf(before, id)) || IsInEditedSense(after, id);
        static string[] Ids(string references) => [.. Id().Matches(references).Select(m => m.Value)];

        // FieldWorks can have moved it to another word meanwhile
        bool IsInEditedSense(RawProject project, string id)
        {
            for (string? at = id; at is not null && project.Objects.GetValueOrDefault(at) is { } obj; at = obj.OwnerId) if (inFwLite.Senses.Contains(at)) return true;
            return false;
        }

        static string RootOf(RawProject project, string id)
        {
            while (project.Objects.GetValueOrDefault(id) is { } obj && obj.Class != "LexEntry" && obj.OwnerId is { } owner) id = owner;
            return id;
        }
    }

    /// <summary>What LibLCM changes together with a field that FwLite knows</summary>
    private static readonly string[] MayFollow = ["MorphoSyntaxAnalysis", "MorphoSyntaxAnalyses", "PrimaryLexemes", "ShowComplexFormsIn", "EntryRefs", "DateModified"];

    [GeneratedRegex(@"^(\w+): (.+?), ([0-9a-f-]{36})(?: of .*?: (.*) \| .* \| (.*))?$")]
    private static partial Regex ChangeDetail();

    private static async Task<T> Timed<T>(string what, Func<Task<T>> action)
    {
        var watch = Stopwatch.StartNew();
        try { return await action(); }
        finally { lock (Times) Times[what] = Times.GetValueOrDefault(what) + watch.Elapsed; }
    }

    [GeneratedRegex("[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}")]
    private static partial Regex Id();

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();
}
