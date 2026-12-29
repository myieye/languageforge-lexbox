using MiniLcm;
using System.Text.RegularExpressions;
using LcmCrdt;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SyncChecks.Checks;
using SyncChecks.Projects;
using static SyncChecks.Simulator.RandomRuns.PlanObjects;

namespace SyncChecks.Simulator.RandomRuns;

/// <summary>What went wrong in a plan, and the steps up to there</summary>
public record PlanResult(IReadOnlyList<string> Steps, IReadOnlyList<Finding> Findings, string When);

/// <summary>
/// Plays a plan: people edit one small project in FwLite and sync with Lexbox, without FLEx, Mercurial or FwHeadless.
/// A step is one line, such as <c>a edits Gloss of s1</c>. The README lists them. After each step, the device must show what the log says,
/// and the run stops at the first thing that is wrong.
/// </summary>
public sealed partial class PlanRun : IAsyncDisposable
{
    private const string Lexbox = "Lexbox";
    private const int MaxRounds = 6;
    /// <summary>Replaying the history repairs the device, and it had the right snapshots all along. Only the tables that the app reads were wrong.</summary>
    public const string OnlyInTables = " (only in the tables)";
    public const string UntilReplay = " (until a replay)";

    /// <summary>The user put an item somewhere in a list, and it went somewhere else.</summary>
    public const string JustPlaced = " (just placed)";

    private static (string Database, string Folder, IReadOnlyList<SIL.Harmony.Core.ServerCommit> Commits)? _template;

    private readonly string _folder = Path.Combine(TestData.WorkspacesFolder, $"plan-{Guid.NewGuid():N}");
    private readonly PlanTime _time = new();
    private readonly LexboxHub _lexbox;
    private readonly Dictionary<string, PlanDevice> _devices = [];
    private readonly EditLog _log = new();
    private readonly Dictionary<int, HistoryPosition> _positions = [];
    private readonly List<Finding> _findings = [];
    private readonly List<string> _steps = [];
    private PlaceState _start = null!;
    private bool _timeStandsStill;
    /// <summary>The list that the user has just put something in, as they then expect to see it</summary>
    private (string List, string[] Items)? _wanted;

    private PlanRun(LexboxHub lexbox) => _lexbox = lexbox;

    public IReadOnlyDictionary<string, PlanDevice> Devices => _devices;

    public static async Task<PlanRun> Start()
    {
        var template = _template ??= await CreateTemplate();
        return new PlanRun(await LexboxHub.Start(template.Commits));
    }

    // Creating a project takes about as long as a whole plan, so each test process does it once
    private static async Task<(string, string, IReadOnlyList<SIL.Harmony.Core.ServerCommit>)> CreateTemplate()
    {
        var folder = Path.Combine(TestData.WorkspacesFolder, $"plan-template-{Guid.NewGuid():N}");
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Directory.Delete(folder, true);
        await using var lexbox = await LexboxHub.Start([]);
        var user = await FwLiteUser.CreateProject(folder, lexbox, new PlanClock(new PlanTime(), 0, -TimeSpan.FromDays(1), false), CreateStart);
        var database = user.Database;
        await user.DisposeAsync();
        return (database, folder, lexbox.Commits);
    }

    /// <summary>Does the steps, then everybody syncs until nothing changes, and every device is judged.</summary>
    public static async Task<PlanResult> Play(IEnumerable<string> steps)
    {
        using var remaining = steps.GetEnumerator();
        return await Play(_ => remaining.MoveNext() ? remaining.Current : null);
    }

    /// <param name="next">Chooses the next step, or null to end the plan</param>
    public static async Task<PlanResult> Play(Func<PlanRun, string?> next)
    {
        await using var run = await Start();
        while (next(run) is { } step)
        {
            if (!await run.Try(step, () => run.Do(step))) continue;
            if (run._findings.Count > 0) return new PlanResult(run._steps, run._findings, $"after step {run._steps.Count}");
        }
        foreach (var (when, judge) in new (string, Func<Task>)[] { ("when everybody synced at the end", run.Settle), ("at the end", run.JudgeEnd) })
        {
            await run.Try(null, async () => { await judge(); return true; });
            if (run._findings.Count > 0) return new PlanResult(run._steps, run._findings, when);
        }
        return new PlanResult(run._steps, [], "");
    }

    // A step that can't be done, because shrinking removed what it needs, is left out
    private async Task<bool> Try(string? step, Func<Task<bool>> action)
    {
        try
        {
            if (!_timeStandsStill) _time.Pass(TimeSpan.FromSeconds(1));
            if (!await action()) return false;
        }
        catch (Exception e)
        {
            _findings.Add(CrashFinding.From(step is null ? "end" : KindOf(step), e));
        }
        if (step is not null) _steps.Add(step);
        return true;
    }

    private static string KindOf(string step) => step.Split(' ').ElementAtOrDefault(1) ?? step;

    private async Task<bool> Do(string step)
    {
        if (step == "time stands still") return !_timeStandsStill && (_timeStandsStill = true);
        if (step == "time goes on") return _timeStandsStill && !(_timeStandsStill = false);
        if (JoinStep().Match(step) is { Success: true } join) return await Join(join.Groups["name"].Value, OffsetIn(join), join.Groups["exact"].Success);
        var words = step.Split(' ');
        if (!_devices.TryGetValue(words[0], out var device)) return false;
        if (ClockStep().Match(step) is { Success: true } clock)
        {
            device.Clock.Offset = OffsetIn(clock);
            return true;
        }
        if (step.StartsWith($"{device.Name} syncs") || words[1] == "restarts") await Sync(device, step[(device.Name.Length + 1)..]);
        else if (!await Edit(device, words[1..])) return false;
        await Check(device);
        if (_wanted is { } wanted && !device.State.Lists[wanted.List].SequenceEqual(wanted.Items))
            _findings.Add(new Finding(FindingKind.WrongOrder, $"{Field.ClassOf(wanted.List)}.(order)" + JustPlaced));
        _wanted = null;
        return true;
    }

    /// <summary><c>b joins</c>, <c>b joins, 3600 s ahead</c>, <c>b joins, 5 s behind, with an exact clock</c></summary>
    [GeneratedRegex("^(?<name>[a-z][0-9]?) joins(, (?<seconds>[0-9]+) s (?<way>ahead|behind))?(?<exact>, with an exact clock)?$")]
    private static partial Regex JoinStep();

    /// <summary><c>b sets the clock right</c>, <c>b sets the clock 5 s ahead</c></summary>
    [GeneratedRegex("^[a-z][0-9]? sets the clock (right|(?<seconds>[0-9]+) s (?<way>ahead|behind))$")]
    private static partial Regex ClockStep();

    private static TimeSpan OffsetIn(Match step) =>
        step.Groups["seconds"].Success ? TimeSpan.FromSeconds(int.Parse(step.Groups["seconds"].Value)) * (step.Groups["way"].Value == "behind" ? -1 : 1) : TimeSpan.Zero;

    private async Task<bool> Join(string name, TimeSpan offset, bool exactClock)
    {
        if (_devices.ContainsKey(name)) return false;
        var device = await Open(name, offset, exactClock);
        _devices.Add(name, device);
        if (_devices.Count == 1) _start = await device.Look();
        if (_lexbox.Commits.Count > _template!.Value.Commits.Count) await Sync(device, "syncs");
        await Check(device);
        return true;
    }

    private async Task<PlanDevice> Open(string name, TimeSpan offset, bool exactClock)
    {
        var clock = new PlanClock(_time, _devices.Count + 1, offset, exactClock);
        // a and a2 are two devices of one person
        return new PlanDevice(name, await FwLiteUser.OpenCopy(_template!.Value.Database, Path.Combine(_folder, name), _lexbox, clock, name[..1]), clock);
    }

    private async Task Sync(PlanDevice device, string how)
    {
        switch (how)
        {
            case "restarts":
                await device.User.Restart();
                return;
            case "syncs":
                await device.User.Sync();
                break;
            case "syncs in the background":
                await device.User.SyncInBackground();
                break;
            case "syncs, but the answer is lost":
                _lexbox.LoseNextAnswer();
                await SyncAndFail(device);
                break;
            case "syncs, but sending fails":
                _lexbox.LoseNextUpload();
                if (!await SyncAndFail(device)) break;
                _log.Received(device.Name, Lexbox);
                return;
            default: throw new FormatException($"There is no step '{device.Name} {how}'");
        }
        _log.Synced(device.Name, Lexbox);
    }

    private async Task<bool> SyncAndFail(PlanDevice device)
    {
        // With nothing to send there is no request that could fail
        if (_log.Reached(device.Name).IsSubsetOf(_log.Reached(Lexbox)))
        {
            _lexbox.TakeFault();
            await device.User.Sync();
            return false;
        }
        try
        {
            await device.User.Sync();
        }
        catch (HttpRequestException)
        {
            return true;
        }
        _findings.Add(new Finding(FindingKind.WrongReport, "a sync that failed"));
        return false;
    }

    private async Task<bool> Edit(PlanDevice device, string[] words)
    {
        var state = device.State;
        switch (words)
        {
            // An app has one version of the entry from when the user opened it, and must not take what has arrived since for something they changed
            case ["edits", var fieldName, "of", var target, "opened", "before", "a", "sync"] when Has(target.TrimEnd(',')):
            {
                target = target.TrimEnd(',');
                var opened = device.EntryWith(target);
                await Sync(device, "syncs");
                await device.Look();
                // Whoever finds the entry deleted has nowhere to save it
                if (device.Shown.Entries.Any(entry => entry.Id == opened.Id) && device.State.Objects.Contains(LogName(target)) && device.EntryWith(target).Id == opened.Id)
                    await SetText(target, fieldName, _log.NextText(device.Name), opened);
                return true;
            }
            case ["edits", var fieldName, "of", var target] when Has(target):
            {
                var text = _log.NextText(device.Name);
                return await SetText(target, fieldName, text);
            }
            case ["clears", var fieldName, "of", var target] when Has(target) && state.Values.ContainsKey(TextField(target, fieldName)):
                return await SetText(target, fieldName, null);
            case ["sets", FinalState.PartOfSpeech, "of", var sense, "to", var partOfSpeech] when Has(sense) && (partOfSpeech == "none" || Has(partOfSpeech)):
            {
                var field = new Field(LogName(sense), FinalState.PartOfSpeech);
                var value = partOfSpeech == "none" ? null : LogName(partOfSpeech);
                if (state.Values.GetValueOrDefault(field) == value) return false;
                return await Log(() => device.User.Api.SetSensePartOfSpeech(Id(sense), value is null ? null : Id(partOfSpeech)), () => SetValue(field, value));
            }
            case ["adds", "domain", var domain, "to", var sense] when Has(sense) && !state.Values.ContainsKey(new(LogName(sense), DeviceState.DomainField(domain))):
                return await Log(async () => await device.User.Api.AddSemanticDomainToSense(Id(sense), (await device.User.Api.GetSemanticDomain(Id(domain)))!),
                    () => SetValue(new(LogName(sense), DeviceState.DomainField(domain)), "yes"));
            case ["removes", "domain", var domain, "from", var sense] when Has(sense) && state.Values.ContainsKey(new(LogName(sense), DeviceState.DomainField(domain))):
                return await Log(() => device.User.Api.RemoveSemanticDomainFromSense(Id(sense), Id(domain)), () => SetValue(new(LogName(sense), DeviceState.DomainField(domain)), null));
            case ["adds", var added] when added[0] is 'e' or 'p' && !device.Seen.ContainsKey(LogName(added)) && !Has(added):
            {
                var text = _log.NextText(device.Name);
                if (added[0] == 'p') return await Log(() => device.User.Api.CreatePartOfSpeech(new PartOfSpeech { Id = Id(added), Name = { ["en"] = text } }), () => Created(LogName(added)));
                var entry = NewEntry(added, text);
                return await Log(() => device.User.Api.CreateEntry(entry), () => EntryCreated(entry));
            }
            case ["adds", var added, "to", var owner, .. var place] when Has(owner) && !device.Seen.ContainsKey(LogName(added)):
            {
                if (PlaceIn(owner, added, place) is not { } between) return false;
                var text = _log.NextText(device.Name);
                return added[0] == 's' ? await CreateSense(NewSense(added, text), owner, between) : await CreateExample(NewExample(added, text), owner, between);
            }
            case ["moves", var moved, "to", var owner, .. var place] when Has(moved) && Has(owner):
                return PlaceIn(owner, moved, place) is { } newPlace && await Move(moved, owner, newPlace);
            case ["deletes", var target] when Has(target):
                return await Log(() => Delete(target), () => _log.Delete(device.Name, App.FwLite, LogName(target)));
            case ["restores", var target] when !Has(target) && device.Seen.TryGetValue(LogName(target), out var seen):
                return await Restore(seen);
            case ["links", var part, "to", var whole] when part != whole && Has(part) && Has(whole) && LinkBetween(part, whole) is null:
            {
                // The app offers no link that would make an entry a part of itself
                if (IsPartOf(whole, part)) return false;
                ComplexFormComponent? link = null;
                return await Log(async () => link = await device.User.Api.CreateComplexFormComponent(new ComplexFormComponent { ComplexFormEntryId = Id(whole), ComponentEntryId = Id(part) }), () =>
                {
                    var name = LogName(ComponentClass, link!.Id);
                    Created(name);
                    SetValue(new(name, Field.Owner), LogName(whole));
                    SetValue(new(name, ExpectedProject.ComponentEntry), LogName(part));
                    SetValue(new(name, ExpectedProject.Order), DeviceState.Position(link.Order));
                });
            }
            case ["unlinks", var part, "from", var whole] when Has(part) && Has(whole) && LinkBetween(part, whole) is { } link:
                return await Log(() => device.User.Api.DeleteComplexFormComponent(link), () => _log.Delete(device.Name, App.FwLite, LogName(ComponentClass, link.Id)));
            case ["edits" or "clears" or "sets" or "adds" or "removes" or "moves" or "deletes" or "restores" or "links" or "unlinks", ..]:
                return false;
            default:
                throw new FormatException($"There is no step '{device.Name} {string.Join(' ', words)}'");
        }

        bool Has(string name) => state.Objects.Contains(LogName(name));

        ComplexFormComponent? LinkBetween(string part, string whole) =>
            device.Shown.Entries.Single(entry => entry.Id == Id(whole)).Components.SingleOrDefault(link => link.ComponentEntryId == Id(part));

        bool IsPartOf(string part, string whole) => part == whole || device.Shown.Entries.Single(entry => entry.Id == Id(part)).ComplexForms
            .Any(link => IsPartOf(PlanName(LogName(EntryClass, link.ComplexFormEntryId)), whole));

        void SetValue(Field field, string? value) => _log.SetValue(device.Name, App.FwLite, field, value);

        void Created(string name) => _log.Create(device.Name, App.FwLite, name);

        async Task<bool> SetText(string target, string fieldName, string? text, Entry? opened = null)
        {
            var field = TextField(target, fieldName);
            return await Log(() => device.SetText(target, field, text, opened), () => SetValue(field, text));
        }

        // Between the neighbours that the user sees, as the app does it
        BetweenPosition? PlaceIn(string owner, string item, string[] place)
        {
            var list = $"{Field.ClassOf(LogName(item))} of {LogName(owner)}";
            var siblings = state.Lists.GetValueOrDefault(list, []).Select(PlanName).Where(name => name != item).ToList();
            var index = place is ["before", var next] ? siblings.IndexOf(next) : siblings.Count;
            if (index < 0) return null;
            _wanted = (list, [.. siblings.Take(index).Append(item).Concat(siblings.Skip(index)).Select(LogName)]);
            return new BetweenPosition(index == 0 ? null : Id(siblings[index - 1]), index == siblings.Count ? null : Id(siblings[index]));
        }

        async Task<bool> CreateSense(Sense sense, string entry, BetweenPosition between, bool again = false)
        {
            double position = 0;
            return await Log(async () =>
            {
                if (again) await device.User.Api.SubmitCreateSense(Id(entry), sense, between);
                else await device.User.Api.CreateSense(Id(entry), sense, between);
                position = (await device.User.Api.GetSense(Id(entry), sense.Id))!.Order;
            }, () => SenseCreated(sense, LogName(entry), position));
        }

        async Task<bool> CreateExample(ExampleSentence example, string sense, BetweenPosition between, bool again = false)
        {
            var entry = device.Shown.Entries.Single(entry => entry.Senses.Any(s => s.Id == Id(sense)));
            double position = 0;
            return await Log(async () =>
            {
                if (again) await device.User.Api.SubmitCreateExampleSentence(entry.Id, Id(sense), example, between);
                else await device.User.Api.CreateExampleSentence(entry.Id, Id(sense), example, between);
                position = (await device.User.Api.GetExampleSentence(entry.Id, Id(sense), example.Id))!.Order;
            }, () => ExampleCreated(example, LogName(sense), position));
        }

        async Task<bool> Move(string moved, string owner, BetweenPosition between)
        {
            var kind = state.Values[new(LogName(moved), Field.Owner)] == LogName(owner) ? MoveKind.Reorder : MoveKind.Reparent;
            double position = 0;
            return await Log(async () =>
            {
                if (moved[0] == 's')
                {
                    await device.User.Api.MoveSense(Id(owner), Id(moved), between, kind);
                    position = (await device.User.Api.GetSense(Id(moved)))!.Order;
                }
                else
                {
                    var entry = device.Shown.Entries.Single(entry => entry.Senses.Any(s => s.Id == Id(owner)));
                    await device.User.Api.MoveExampleSentence(entry.Id, Id(owner), Id(moved), between, kind);
                    position = (await device.User.Api.GetExampleSentence(entry.Id, Id(owner), Id(moved)))!.Order;
                }
            }, () =>
            {
                if (kind == MoveKind.Reparent) SetValue(new(LogName(moved), Field.Owner), LogName(owner));
                SetValue(new(LogName(moved), ExpectedProject.Order), DeviceState.Position(position));
            });
        }

        async Task Delete(string target)
        {
            var api = device.User.Api;
            if (target[0] == 'e') await api.DeleteEntry(Id(target));
            else if (target[0] == 'p') await api.DeletePartOfSpeech(Id(target));
            else if (target[0] == 's') await api.DeleteSense(device.Shown.Entries.Single(entry => entry.Senses.Any(s => s.Id == Id(target))).Id, Id(target));
            else
            {
                var (entry, sense) = device.Shown.Entries.SelectMany(entry => entry.Senses.Select(sense => (entry, sense))).Single(at => at.sense.ExampleSentences.Any(x => x.Id == Id(target)));
                await api.DeleteExampleSentence(entry.Id, sense.Id, Id(target));
            }
        }

        // Creates it again under its old id, with what the user last saw in it, as FwHeadless does when an entry comes back in FLEx
        async Task<bool> Restore(IObjectWithId seen)
        {
            switch (seen)
            {
                case Entry entry:
                    var copy = entry.Copy() with { Components = [], ComplexForms = [], PublishIn = [] };
                    return await Log(() => device.User.Api.CreateEntry(copy, CreateEntryOptions.ForSync), () => EntryCreated(copy));
                case Sense sense when Has(PlanName(LogName(EntryClass, sense.EntryId))):
                    var owner = PlanName(LogName(EntryClass, sense.EntryId));
                    return await CreateSense(sense.Copy(), owner, PlaceIn(owner, PlanName(LogName(SenseClass, sense.Id)), [])!, again: true);
                case ExampleSentence example when Has(PlanName(LogName(SenseClass, example.SenseId))):
                    var parent = PlanName(LogName(SenseClass, example.SenseId));
                    return await CreateExample(example.Copy(), parent, PlaceIn(parent, PlanName(LogName(ExampleClass, example.Id)), [])!, again: true);
                default: return false;
            }
        }

        void EntryCreated(Entry entry)
        {
            var name = LogName(EntryClass, entry.Id);
            Created(name);
            foreach (var (ws, text) in entry.LexemeForm.Values) SetValue(new(name, FinalState.LexemeForm, ws.Code), text);
            foreach (var (ws, text) in entry.CitationForm.Values) SetValue(new(name, FinalState.CitationForm, ws.Code), text);
            for (var i = 0; i < entry.Senses.Count; i++) SenseCreated(entry.Senses[i], name, i + 1);
        }

        void SenseCreated(Sense sense, string entry, double position)
        {
            var name = LogName(SenseClass, sense.Id);
            Created(name);
            SetValue(new(name, Field.Owner), entry);
            SetValue(new(name, ExpectedProject.Order), DeviceState.Position(position));
            foreach (var (ws, text) in sense.Gloss.Values) SetValue(new(name, FinalState.Gloss, ws.Code), text);
            foreach (var (ws, text) in sense.Definition) SetValue(new(name, FinalState.Definition, ws.Code), text.GetPlainText());
            if (sense.PartOfSpeechId is { } partOfSpeech) SetValue(new(name, FinalState.PartOfSpeech), LogName(PartOfSpeechClass, partOfSpeech));
            foreach (var domain in sense.SemanticDomains) SetValue(new(name, DeviceState.DomainField(PlanName(LogName("CmSemanticDomain", domain.Id)))), "yes");
            for (var i = 0; i < sense.ExampleSentences.Count; i++) ExampleCreated(sense.ExampleSentences[i], name, i + 1);
        }

        void ExampleCreated(ExampleSentence example, string sense, double position)
        {
            var name = LogName(ExampleClass, example.Id);
            Created(name);
            SetValue(new(name, Field.Owner), sense);
            SetValue(new(name, ExpectedProject.Order), DeviceState.Position(position));
            foreach (var (ws, text) in example.Sentence) SetValue(new(name, DeviceState.SentenceField, ws.Code), text.GetPlainText());
        }

        async Task<bool> Log(Func<Task> edit, Action log)
        {
            var known = _log.Reached(device.Name);
            var commits = await device.CommitsOf(edit);
            if (commits is not [var position])
            {
                _findings.Add(new Finding(FindingKind.NothingToActOn, $"{words[0]} ({commits.Count} commits)"));
                return true;
            }
            var first = _log.Edits.Count + 1;
            log();
            for (var number = first; number <= _log.Edits.Count; number++) _positions[number] = position;
            if (known.Any(number => _positions[number].CompareTo(position) > 0)) _findings.Add(new Finding(FindingKind.SortedTooEarly, "(commit)"));
            return true;
        }
    }

    /// <summary>The writing system comes after a dash, as in Gloss-pt. Without one it is that of the first field a user would fill in.</summary>
    private static Field TextField(string target, string name) =>
        name.Split('-') is [var field, var writingSystem] ? new(LogName(target), field, writingSystem)
            : new(LogName(target), name, name is FinalState.Gloss or FinalState.Definition ? "en" : "seh");

    private PlaceState Expected(EditLog log) => ExpectedProject.After(_start, log, _positions);

    private async Task Check(PlanDevice device, bool atEverything = false)
    {
        var log = _log.KnownTo(device.Name);
        var expected = Expected(log);
        var differences = ExpectedProject.Compare(expected, await device.Look(atEverything), log);
        if (differences.Count > 0) _findings.AddRange(await Explain(device, expected, log, differences));
        _findings.AddRange(device.TakeLoggedErrors());
    }

    /// <summary>Finds out whether the snapshots were wrong too, or only the tables made from them.</summary>
    private static async Task<IEnumerable<Finding>> Explain(PlanDevice device, PlaceState expected, EditLog log, IReadOnlyList<Finding> differences)
    {
        var snapshots = await device.Snapshots();
        await device.User.ReplayHistory();
        if (ExpectedProject.Compare(expected, await device.Look(), log).Count > 0) return differences;
        var replayed = await device.Snapshots();
        var same = snapshots.Count == replayed.Count && snapshots.All(snapshot => replayed.GetValueOrDefault(snapshot.Key) == snapshot.Value);
        return differences.Select(finding => finding with { Subject = finding.Subject + (same ? OnlyInTables : UntilReplay) });
    }

    private async Task Settle()
    {
        for (var round = 0; round < MaxRounds; round++)
        {
            var before = await CountCommits();
            foreach (var device in _devices.Values)
            {
                _time.Pass(TimeSpan.FromSeconds(1));
                await Sync(device, "syncs");
                await Check(device);
                if (_findings.Count > 0) return;
            }
            if ((await CountCommits()).SequenceEqual(before)) return;
        }
        _findings.Add(new Finding(FindingKind.NeverSettles, "(project)"));
    }

    private async Task<IReadOnlyList<int>> CountCommits()
    {
        var counts = new List<int> { _lexbox.Commits.Count };
        foreach (var device in _devices.Values) counts.Add(await device.CountCommits());
        return counts;
    }

    private async Task JudgeEnd()
    {
        if (_devices.Count == 0) return;
        var newDevice = await Open("z", TimeSpan.Zero, exactClock: false);
        _devices.Add("z", newDevice);
        await Sync(newDevice, "syncs");
        await Check(newDevice);
        var shown = new HashSet<string>();
        foreach (var device in _devices.Values)
        {
            if (await device.CountCommits() != _lexbox.Commits.Count) _findings.Add(new Finding(FindingKind.LostEdit, "(commit)"));
            await device.User.Restart();
            await Check(device, atEverything: true);
            if (_findings.Count > 0) return;
            _findings.AddRange(await SearchIndex.FindDifferences(device.User.Database, device.Shown));
            shown.Add(device.ShownAsText());
            await CheckReplay(device);
        }
        _findings.AddRange(CommitAuthors.Check(_lexbox.Commits.Skip(_template!.Value.Commits.Count), _devices.Values.ToDictionary(device => device.User.ClientId, device => device.Name[..1])));
        // Also what plans don't edit, and the log knows nothing of
        if (shown.Count > 1) _findings.Add(new Finding(FindingKind.DevicesDiffer, "(project)"));
    }

    private async Task CheckReplay(PlanDevice device)
    {
        var shown = device.ShownAsText();
        var snapshots = await device.Snapshots();
        await device.User.ReplayHistory();
        await device.Look(atEverything: true);
        if (device.ShownAsText() != shown) _findings.Add(new Finding(FindingKind.ReplayDiffers, "(project)"));
        var replayed = await device.Snapshots();
        var different = snapshots.Keys.Union(replayed.Keys).Count(id => snapshots.GetValueOrDefault(id) != replayed.GetValueOrDefault(id));
        if (different > 0) _findings.Add(new Finding(FindingKind.ReplayDiffers, "(snapshot)", different));
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var device in _devices.Values) await device.DisposeAsync();
        await _lexbox.DisposeAsync();
        if (Environment.GetEnvironmentVariable(TestData.KeepWorkspacesVariable) != "1" && Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }
}
