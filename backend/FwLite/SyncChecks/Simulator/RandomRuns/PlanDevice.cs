using System.Globalization;
using System.Text.Json;
using MiniLcm;
using MiniLcm.Models;
using SyncChecks.Checks;
using SyncChecks.Upgrade;

namespace SyncChecks.Simulator.RandomRuns;

/// <summary>One device in a plan, and what its owner has seen on it.</summary>
public sealed class PlanDevice(string name, FwLiteUser user, PlanClock clock) : IAsyncDisposable
{
    public string Name => name;
    public FwLiteUser User => user;
    public PlanClock Clock => clock;

    /// <summary>What the device showed after the last step. The lists that plans don't edit are only read at the end.</summary>
    public ProjectSnapshot Shown { get; private set; } = ProjectSnapshot.Empty;
    public PlaceState State { get; private set; } = new(new HashSet<string>(), new Dictionary<Field, string?>(), new Dictionary<string, string[]>());

    /// <summary>The newest version of each object that the owner has seen, also of deleted ones, which is what they can bring back</summary>
    public Dictionary<string, IObjectWithId> Seen { get; } = [];

    public async Task<PlaceState> Look(bool atEverything = false)
    {
        Shown = atEverything ? await user.Api.TakeProjectSnapshot() : ProjectSnapshot.Empty with
        {
            Entries = await user.Api.GetAllEntries().ToArrayAsync(),
            PartsOfSpeech = await user.Api.GetPartsOfSpeech().ToArrayAsync(),
        };
        foreach (var entry in Shown.Entries)
        {
            Seen[PlanObjects.LogName(PlanObjects.EntryClass, entry.Id)] = entry;
            foreach (var sense in entry.Senses)
            {
                Seen[PlanObjects.LogName(PlanObjects.SenseClass, sense.Id)] = sense;
                foreach (var example in sense.ExampleSentences) Seen[PlanObjects.LogName(PlanObjects.ExampleClass, example.Id)] = example;
            }
        }
        return State = DeviceState.Read(Shown);
    }

    /// <summary>All of it, to compare. The app gets these lists in no particular order.</summary>
    public string ShownAsText() => JsonSerializer.Serialize(Shown with
    {
        Entries = [.. Shown.Entries.OrderBy(entry => entry.Id)],
        PartsOfSpeech = [.. Shown.PartsOfSpeech.OrderBy(partOfSpeech => partOfSpeech.Id)],
        SemanticDomains = [.. Shown.SemanticDomains.OrderBy(domain => domain.Id)],
    });

    public Entry EntryWith(string target)
    {
        var id = PlanObjects.Id(target);
        return Shown.Entries.Single(entry => entry.Id == id || entry.Senses.Any(sense => sense.Id == id || sense.ExampleSentences.Any(example => example.Id == id)));
    }

    /// <summary>Enters or clears a text the way the app does, with a copy of the entry from before the edit and one from after it.</summary>
    /// <param name="opened">The version of the entry that the user opened, if it isn't the one that the device shows now</param>
    public async Task SetText(string target, Field field, string? text, Entry? opened = null)
    {
        var id = PlanObjects.Id(target);
        var before = opened ?? EntryWith(target);
        var after = before.Copy();
        var senses = after.Senses;
        WritingSystemId ws = field.WritingSystem!;
        switch (field.Name)
        {
            case FinalState.LexemeForm: Set(after.LexemeForm); break;
            case FinalState.CitationForm: Set(after.CitationForm); break;
            case FinalState.Gloss: Set(senses.Single(sense => sense.Id == id).Gloss); break;
            case FinalState.Definition: SetRich(senses.Single(sense => sense.Id == id).Definition); break;
            case DeviceState.SentenceField: SetRich(senses.SelectMany(sense => sense.ExampleSentences).Single(example => example.Id == id).Sentence); break;
            default: throw new FormatException($"There is no text {field.Name}");
        }
        await user.Api.UpdateEntry(before, after);

        void Set(MultiString texts)
        {
            if (text is null) texts.Values.Remove(ws);
            else texts[ws] = text;
        }

        void SetRich(RichMultiString texts)
        {
            if (text is null) texts.Remove(ws);
            else texts[ws] = new RichString(text, ws);
        }
    }

    private const string NewestRow = "SELECT max(rowid) AS Row FROM Commits";

    /// <summary>Does something and returns where the commits it made come in the history. Only edits, because a sync also adds those of others.</summary>
    public async Task<IReadOnlyList<HistoryPosition>> CommitsOf(Func<Task> edit)
    {
        var newest = (await StoredHistory.ReadRows(user.Database, NewestRow)).Single()["Row"]!.ToString();
        await edit();
        var rows = await StoredHistory.ReadRows(user.Database, $"SELECT Id, DateTime, Counter FROM Commits WHERE rowid > {newest}");
        // As Lexbox stores them, and so everybody else
        return [.. rows.Select(row => new HistoryPosition(
            DeviceClock.ToWholeMicroseconds(DateTimeOffset.Parse(row["DateTime"]!.ToString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal)),
            long.Parse(row["Counter"]!.ToString()), Guid.Parse(row["Id"]!.ToString())))];
    }

    public async Task<int> CountCommits() => (await StoredHistory.ReadRows(user.Database, "SELECT Id FROM Commits")).Count;

    /// <summary>The newest snapshot of each object, by its id</summary>
    public async Task<Dictionary<string, string>> Snapshots()
    {
        var rows = await StoredHistory.ReadRows(user.Database,
            """
            SELECT EntityId, json(Entity) AS Entity, max(printf('%s %010d %s', c.DateTime, c.Counter, c.Id)) AS Newest
            FROM Snapshots s JOIN Commits c ON c.Id = s.CommitId GROUP BY EntityId
            """);
        return rows.ToDictionary(row => row["EntityId"]!.ToString(), row => row["Entity"]!.ToString());
    }

    public IReadOnlyList<Finding> TakeLoggedErrors() => user.TakeLoggedErrors();

    public ValueTask DisposeAsync() => user.DisposeAsync();
}
