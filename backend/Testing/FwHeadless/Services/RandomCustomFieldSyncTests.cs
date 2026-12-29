using System.Collections.Concurrent;
using System.Text;
using System.Xml.Linq;
using FwHeadless.Services;
using LcmCrdt;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using Xunit.Abstractions;

namespace Testing.FwHeadless.Services;

/// <summary>
/// Two FW Lite devices and FieldWorks edit custom fields and their texts at random, sync at random, and some syncs are interrupted.
/// After each sync, everyone must have what a much simpler model says.
/// The output of a failure has the seed. To run only that one, or many others, set RANDOM_SYNC_SEEDS, for example to 7 or 1000-1200.
/// </summary>
public class RandomCustomFieldSyncTests(SyncSimulationTemplate template, ITestOutputHelper output) : IClassFixture<SyncSimulationTemplate>
{
    [Fact]
    public async Task EveryoneEndsUpWithWhatTheModelSays()
    {
        var range = (Environment.GetEnvironmentVariable("RANDOM_SYNC_SEEDS") ?? "1-12").Split('-').Select(int.Parse).ToArray();
        var failures = new ConcurrentBag<string>();
        await Parallel.ForEachAsync(Enumerable.Range(range[0], range[^1] - range[0] + 1), async (seed, _) =>
        {
            await using var simulation = await template.StartSimulation();
            await using var history = new History(simulation, new Random(seed));
            try
            {
                await history.Run();
            }
            catch (Exception e)
            {
                failures.Add($"Seed {seed}: {e}{Environment.NewLine}{string.Join(Environment.NewLine, history.Log)}{Environment.NewLine}");
            }
        });
        output.WriteLine(string.Join(Environment.NewLine, failures));
        failures.Should().BeEmpty();
    }

    private sealed record Field(string Class, string Type, string Name)
    {
        public Guid Id { get; } = CustomFieldDefinition.MakeId(Class, Type, Name);
        public bool IsSingle => Type == CustomFieldType.SingleText;
        public bool IsPlain => Type == CustomFieldType.PlainMultiText;
        public override string ToString() => $"{Class}/{Type}/{Name}";
    }

    /// <summary>Text of an object in a field, by writing system. The text is written as in <see cref="Write(RichString)"/></summary>
    private sealed class Texts : Dictionary<(Guid Object, Field Field), SortedDictionary<string, string>>
    {
        public Texts Copy()
        {
            var copy = new Texts();
            foreach (var (key, texts) in this) copy[key] = new(texts);
            return copy;
        }

        public void Set(Guid obj, Field field, string ws, string? text)
        {
            var texts = this.GetValueOrDefault((obj, field)) ?? [];
            if (text is null) texts.Remove(ws);
            else
            {
                if (field.IsSingle) texts.Clear();
                texts[ws] = text;
            }
            if (texts.Count == 0) Remove((obj, field));
            else this[(obj, field)] = texts;
        }

        public string Describe(IEnumerable<Guid> objects, Func<Guid, string> name) => string.Join("\n", this
            .Where(t => objects.Contains(t.Key.Object))
            .Select(t => $"{name(t.Key.Object)} {t.Key.Field}: {string.Join(", ", t.Value.Select(v => $"{v.Key}={v.Value}"))}")
            .Order(StringComparer.Ordinal));
    }

    private abstract record Change;
    private sealed record AddField(Field Field) : Change;
    private sealed record DeleteField(Field Field) : Change;
    private sealed record SetText(Guid Object, Field Field, string Ws, string? Text) : Change;

    /// <summary>What FW Lite's changes add up to: they are applied in the order in which they were made, whoever made them</summary>
    private static (HashSet<Field> Fields, Texts Texts) Replay(IEnumerable<Change> changes)
    {
        var fields = new HashSet<Field>();
        var texts = new Texts();
        foreach (var change in changes)
        {
            switch (change)
            {
                case AddField add: fields.Add(add.Field); break;
                case DeleteField delete:
                    fields.Remove(delete.Field);
                    foreach (var key in texts.Keys.Where(k => k.Field == delete.Field).ToArray()) texts.Remove(key);
                    break;
                case SetText set:
                    if (fields.Contains(set.Field)) texts.Set(set.Object, set.Field, set.Ws, set.Text);
                    break;
            }
        }
        return (fields, texts);
    }

    /// <summary>What is on the FieldWorks side, and in the snapshot of the last sync</summary>
    private sealed record State(HashSet<Field> Fields, HashSet<Guid> Objects, Texts Texts)
    {
        public State Copy() => new([.. Fields], [.. Objects], Texts.Copy());
    }

    /// <param name="Lexbox">All changes that Lexbox has, by their place in <see cref="History._changes"/></param>
    private sealed record World(State FieldWorks, State Snapshot, SortedDictionary<long, Change> Lexbox)
    {
        public World Copy() => new(FieldWorks.Copy(), Snapshot.Copy(), new(Lexbox));
    }

    private sealed class History(SyncSimulation simulation, Random random) : IAsyncDisposable
    {
        private static readonly Field[] AllFields =
        [
            new(CustomFieldClass.Sense, CustomFieldType.SingleText, "Speaker"),
            new(CustomFieldClass.Sense, CustomFieldType.PlainMultiText, "Dialect"),
            new(CustomFieldClass.Sense, CustomFieldType.RichMultiText, "Speaker"),
            new(CustomFieldClass.Entry, CustomFieldType.SingleText, "Speaker"),
            new(CustomFieldClass.Entry, CustomFieldType.PlainMultiText, "Dialect"),
            new(CustomFieldClass.ExampleSentence, CustomFieldType.SingleText, "Speaker"),
            new(CustomFieldClass.ExampleSentence, CustomFieldType.RichMultiText, "Dialect"),
        ];

        public List<string> Log { get; } = [];
        private readonly Dictionary<Guid, string> _classes = [];
        private readonly Dictionary<Guid, string> _names = [];
        private readonly HashSet<Guid> _deleted = [];
        /// <summary>What Lexbox can't have yet</summary>
        private readonly HashSet<Guid> _onlyOnDevice = [];
        /// <summary>All that an object ever belonged to, on any side</summary>
        private readonly Dictionary<Guid, HashSet<Guid>> _owners = [];
        private readonly SortedDictionary<long, Change> _device = [];
        private readonly Dictionary<Guid, string> _labels = [];
        private World _world = null!;
        private long _time;
        private int _nextText;
        private CrdtProjectCopy _deviceProject = null!;

        public async ValueTask DisposeAsync()
        {
            if (_deviceProject is not null) await _deviceProject.DisposeAsync();
        }

        public async Task Run()
        {
            var speaker = AllFields[0];
            var changes = new SortedDictionary<long, Change> { [_time++] = new AddField(speaker) };
            var objects = new HashSet<Guid>();
            var texts = new Texts();
            foreach (var word in new[] { simulation.LiteWord, simulation.FieldWorksWord })
            {
                var number = _names.Count;
                AddObject(word.EntryId, CustomFieldClass.Entry, $"entry{number}");
                AddObject(word.SenseId, CustomFieldClass.Sense, $"sense{number}", word.EntryId);
                objects.UnionWith([word.EntryId, word.SenseId]);
                texts.Set(word.SenseId, speaker, "en", $"en:{SyncSimulation.InitialGloss}");
                changes[_time++] = new SetText(word.SenseId, speaker, "en", $"en:{SyncSimulation.InitialGloss}");
            }
            var synced = new State([speaker], objects, texts);
            _world = new(synced, synced.Copy(), changes);
            _deviceProject = await simulation.AddDevice();
            foreach (var (time, change) in changes) _device[time] = change;

            for (var i = random.Next(1, 5); i > 0; i--) EditFields();
            EditInFieldWorks(AddExample);
            for (var round = 0; round < 3; round++)
            {
                for (var i = random.Next(2, 6); i > 0; i--)
                {
                    switch (random.Next(10))
                    {
                        case < 4: EditInFieldWorks(); break;
                        case < 6: await EditInLexbox(); break;
                        case < 8: await EditOnDevice(); break;
                        case 8: await SyncDevice(); break;
                        case 9: EditFields(); break;
                    }
                }
                if (random.Next(8) == 0)
                {
                    Log.Add("An older server was here");
                    await simulation.RemoveCustomFieldsFromSnapshot();
                    _world.Snapshot.Texts.Clear();
                }
                if (random.Next(3) == 0) await SyncWithInterruption();
                else await Sync();
            }
            await SyncDevice();
            await Sync();
            // If a word was deleted, FieldWorks renumbers its homographs, and FW Lite gets that only now
            await simulation.Sync();
            (await simulation.Sync()).Should().Be(new SyncJobResult(new SyncResult(0, 0)), "nothing may go back and forth");
            await SyncDevice();
            await Check("the device", _deviceProject.Api, _deviceProject.Services.GetRequiredService<DataModel>());
            await simulation.InLexbox((api, dataModel) => Check("Lexbox", api, dataModel));
        }

        private void AddObject(Guid id, string @class, string name, Guid? owner = null)
        {
            _owners[id] = owner is null ? [] : [owner.Value];
            _classes[id] = @class;
            _names[id] = name;
        }

        private T Pick<T>(IEnumerable<T> items) => items.ToArray() is { Length: > 0 } all ? all[random.Next(all.Length)] : default!;

        #region Edits

        /// <summary>Only FieldWorks can do this</summary>
        private void EditFields()
        {
            var state = _world.FieldWorks;
            var field = Pick(AllFields);
            simulation.Hub.EditInFieldWorks(fwdata => EditXml(fwdata, document =>
            {
                var additional = document.Root!.Element("AdditionalFields");
                if (additional is null) document.Root!.AddFirst(additional = new XElement("AdditionalFields"));
                var element = additional.Elements().SingleOrDefault(e => IsField(e, field));
                if (element is not null && random.Next(3) == 0)
                {
                    var label = $"label {_nextText++}";
                    Log.Add($"FieldWorks renames {field} to {label}");
                    element.SetAttributeValue("label", label);
                    _labels[field.Id] = label;
                    return;
                }
                if (element is not null)
                {
                    Log.Add($"FieldWorks deletes {field}");
                    element.Remove();
                    foreach (var custom in document.Root!.Elements("rt").Where(rt => rt.Attribute("class")!.Value == field.Class)
                                 .SelectMany(rt => rt.Elements("Custom")).Where(c => c.Attribute("name")!.Value == field.Name).ToArray()) custom.Remove();
                    state.Fields.Remove(field);
                    foreach (var key in state.Texts.Keys.Where(k => k.Field == field).ToArray()) state.Texts.Remove(key);
                    if (random.Next(2) == 0) return;
                    // at once, or with another type
                    if (random.Next(2) == 0) field = Pick(AllFields.Where(f => f.Class == field.Class && f.Name == field.Name));
                }
                if (state.Fields.Any(f => f.Class == field.Class && f.Name == field.Name)) return;
                Log.Add($"FieldWorks creates {field}");
                additional.Add(new XElement("CustomField", new XAttribute("name", field.Name), new XAttribute("class", field.Class),
                    new XAttribute("type", field.Type), new XAttribute("wsSelector", field.IsSingle ? "-1" : "-3"), new XAttribute("label", field.Name)));
                _labels[field.Id] = field.Name;
                state.Fields.Add(field);
            }));
        }

        private static bool IsField(XElement element, Field field) => element.Attribute("name")!.Value == field.Name
            && element.Attribute("class")!.Value == field.Class && element.Attribute("type")!.Value == field.Type;

        private const int AddExample = 2;

        private void EditInFieldWorks(int? kind = null)
        {
            var state = _world.FieldWorks;
            simulation.Hub.EditInFieldWorks(fwdata => EditXml(fwdata, document =>
            {
                XElement Rt(Guid id) => document.Root!.Elements("rt").Single(rt => Guid.Parse(rt.Attribute("guid")!.Value) == id);
                var what = kind ?? random.Next(12);
                if (what == 0 && state.Objects.Contains(simulation.LiteWord.EntryId))
                {
                    CopyEntry(document, state, simulation.LiteWord.EntryId);
                    return;
                }
                if (what == 1)
                {
                    var sense = Pick(state.Objects.Where(o => _classes[o] == CustomFieldClass.Sense));
                    if (sense == default) return;
                    var from = Rt(Guid.Parse(Rt(sense).Attribute("ownerguid")!.Value));
                    var to = Rt(Pick(state.Objects.Where(o => _classes[o] == CustomFieldClass.Entry)));
                    if (from == to || from.Elements("Senses").Elements().Count() < 1) return;
                    Log.Add($"FieldWorks moves {_names[sense]}");
                    _owners[sense].Add(Guid.Parse(to.Attribute("guid")!.Value));
                    MoveSense(from, to, Rt(sense));
                    return;
                }
                if (what == AddExample)
                {
                    var sense = Pick(state.Objects.Where(o => _classes[o] == CustomFieldClass.Sense));
                    if (sense == default) return;
                    var id = Guid.NewGuid();
                    AddObject(id, CustomFieldClass.ExampleSentence, $"example{_names.Count}", sense);
                    Log.Add($"FieldWorks adds {_names[id]} to {_names[sense]}");
                    var owner = Rt(sense);
                    if (owner.Element("Examples") is null) owner.Add(new XElement("Examples"));
                    owner.Element("Examples")!.Add(new XElement("objsur", new XAttribute("guid", id), new XAttribute("t", "o")));
                    var example = new XElement("rt", new XAttribute("class", CustomFieldClass.ExampleSentence), new XAttribute("guid", id), new XAttribute("ownerguid", sense),
                        new XElement("Example", new XElement("AStr", new XAttribute("ws", "en"), new XElement("Run", new XAttribute("ws", "en"), "example"))));
                    document.Root!.Add(example);
                    state.Objects.Add(id);
                    foreach (var field in state.Fields.Where(f => f.Class == CustomFieldClass.ExampleSentence)) SetInXml(example, id, field);
                    return;
                }
                if (what == 3)
                {
                    var example = Pick(state.Objects.Where(o => _classes[o] == CustomFieldClass.ExampleSentence));
                    if (example == default) return;
                    Log.Add($"FieldWorks deletes {_names[example]}");
                    document.Root!.Descendants("objsur").Single(o => Guid.Parse(o.Attribute("guid")!.Value) == example).Remove();
                    Rt(example).Remove();
                    Forget(state, example);
                    return;
                }
                var candidates = Slots(state.Fields, state.Objects).ToArray();
                if (candidates.Length == 0) return;
                var slot = Pick(candidates);
                SetInXml(Rt(slot.Object), slot.Object, slot.Field);
            }));
        }

        private void Forget(State state, Guid obj)
        {
            state.Objects.Remove(obj);
            _deleted.Add(obj);
            foreach (var key in state.Texts.Keys.Where(k => k.Object == obj).ToArray()) state.Texts.Remove(key);
        }

        private static void MoveSense(XElement from, XElement to, XElement sense)
        {
            var guid = sense.Attribute("guid")!.Value;
            from.Element("Senses")!.Elements().Single(o => o.Attribute("guid")!.Value == guid).Remove();
            if (to.Element("Senses") is null) to.Add(new XElement("Senses"));
            to.Element("Senses")!.Add(new XElement("objsur", new XAttribute("guid", guid), new XAttribute("t", "o")));
            sense.SetAttributeValue("ownerguid", to.Attribute("guid")!.Value);
            // it belongs to the old entry
            sense.Element("MorphoSyntaxAnalysis")?.Remove();
        }

        private void CopyEntry(XDocument document, State state, Guid entryId)
        {
            var rts = document.Root!.Elements("rt").ToDictionary(rt => Guid.Parse(rt.Attribute("guid")!.Value));
            var ids = new Dictionary<Guid, Guid>();
            void Collect(Guid id)
            {
                ids[id] = Guid.NewGuid();
                foreach (var owned in rts[id].Descendants("objsur").Where(o => o.Attribute("t")!.Value == "o")) Collect(Guid.Parse(owned.Attribute("guid")!.Value));
            }
            Collect(entryId);
            foreach (var (old, id) in ids)
            {
                var copy = new XElement(rts[old]);
                foreach (var attribute in copy.DescendantsAndSelf().Attributes().Where(a => Guid.TryParse(a.Value, out var guid) && ids.ContainsKey(guid)).ToArray())
                    attribute.Value = ids[Guid.Parse(attribute.Value)].ToString();
                document.Root!.Add(copy);
                if (!state.Objects.Contains(old)) continue;
                AddObject(id, _classes[old], $"copy{_names.Count}", Guid.TryParse(copy.Attribute("ownerguid")?.Value, out var owner) ? owner : null);
                state.Objects.Add(id);
                foreach (var (key, texts) in state.Texts.Where(t => t.Key.Object == old).ToArray()) state.Texts[(id, key.Field)] = new(texts);
            }
            Log.Add($"FieldWorks copies {_names[entryId]} as {_names[ids[entryId]]}");
            foreach (var field in state.Fields.Where(f => f.Class == CustomFieldClass.Entry))
                SetInXml(document.Root!.Elements("rt").Single(rt => Guid.TryParse(rt.Attribute("guid")!.Value, out var g) && g == ids[entryId]), ids[entryId], field);
        }

        private void SetInXml(XElement rt, Guid obj, Field field)
        {
            var (ws, spans) = NewText(field);
            var texts = _world.FieldWorks.Texts;
            if (spans is null) ws = texts.GetValueOrDefault((obj, field))?.Keys.First() ?? ws;
            Log.Add($"FieldWorks sets {_names[obj]} {field} {ws} to {(spans is null ? "nothing" : Write(spans))}");
            texts.Set(obj, field, ws, spans is null ? null : Write(spans));
            rt.Elements("Custom").SingleOrDefault(c => c.Attribute("name")!.Value == field.Name)?.Remove();
            if (!texts.TryGetValue((obj, field), out var all)) return;
            rt.Add(new XElement("Custom", new XAttribute("name", field.Name), all.Select(t => field.IsPlain
                ? new XElement("AUni", new XAttribute("ws", t.Key), t.Value[(t.Value.IndexOf(':') + 1)..])
                : new XElement("AStr", new XAttribute("ws", t.Key), t.Value.Split('|').Select(ToRun)))));
        }

        private static XElement ToRun(string run)
        {
            var (ws, text) = (run[..run.IndexOf(':')], run[(run.IndexOf(':') + 1)..]);
            var element = new XElement("Run", new XAttribute("ws", ws.TrimEnd('*')), text);
            if (ws.EndsWith('*')) element.Add(new XAttribute("bold", "on"));
            return element;
        }

        private IEnumerable<(Guid Object, Field Field)> Slots(IEnumerable<Field> fields, IEnumerable<Guid> objects) =>
            from obj in objects.OrderBy(o => _names[o], StringComparer.Ordinal) from field in AllFields.Where(fields.Contains) where field.Class == _classes[obj] select (obj, field);

        /// <summary>Few places, so that the same one is often edited on several sides</summary>
        private (string Ws, RichSpan[]? Spans) NewText(Field field)
        {
            var ws = random.Next(3) == 0 ? "fr" : "en";
            if (random.Next(5) == 0) return (ws, null);
            var text = $"t{_nextText++}" + random.Next(4) switch { 0 => " e\u0301", 1 => " ", _ => "" };
            var spans = new List<RichSpan> { new() { Ws = ws, Text = text } };
            if (!field.IsPlain && random.Next(3) == 0) spans.Add(new() { Ws = ws == "en" ? "fr" : "en", Text = "+", Bold = RichTextToggle.On });
            return (ws, [.. spans]);
        }

        private Task EditInLexbox() => simulation.InLexbox((api, _) => EditInLite("Lexbox", api, _world.Lexbox));
        private Task EditOnDevice() => EditInLite("The device", _deviceProject.Api, _device);

        private async Task EditInLite(string who, IMiniLcmApi api, SortedDictionary<long, Change> changes)
        {
            var (fields, texts) = Replay(changes.Values);
            var entries = await api.GetAllEntries().ToArrayAsync();
            var objects = ObjectsOf(entries).ToDictionary(o => o.Id, o => o.Object);
            var slots = Slots(fields, objects.Keys).ToArray();
            var what = random.Next(12);
            if (what == 0)
            {
                var entry = new Entry { Id = Guid.NewGuid(), LexemeForm = { { "en", $"new{_names.Count}" } }, CustomFields = new() };
                var sense = new Sense { Id = Guid.NewGuid(), Gloss = { { "en", "new" } }, CustomFields = new() };
                var example = new ExampleSentence { Id = Guid.NewGuid(), Sentence = { { "en", new RichString("new", "en") } }, CustomFields = new() };
                sense.ExampleSentences = [example];
                entry.Senses = [sense];
                AddObject(entry.Id, CustomFieldClass.Entry, $"entry{_names.Count}");
                AddObject(sense.Id, CustomFieldClass.Sense, $"sense{_names.Count}", entry.Id);
                AddObject(example.Id, CustomFieldClass.ExampleSentence, $"example{_names.Count}", sense.Id);
                if (changes == _device) _onlyOnDevice.UnionWith([entry.Id, sense.Id, example.Id]);
                foreach (var (id, obj) in ObjectsOf([entry]))
                foreach (var (_, field) in Slots(fields, [id]))
                {
                    var (newWs, newSpans) = NewText(field);
                    if (newSpans is null) continue;
                    obj.CustomFields!.Texts[field.Id] = new() { [newWs] = new RichString(newSpans) };
                    changes[_time++] = new SetText(id, field, newWs, Written(field, newSpans));
                }
                Log.Add($"{who} creates {_names[entry.Id]}, {_names[sense.Id]}, {_names[example.Id]} with {string.Join(", ", ObjectsOf([entry]).SelectMany(o => o.Object.CustomFields!.Texts.Values).SelectMany(t => t.Values).Select(t => Write(t.Spans)))}");
                await api.CreateEntry(entry);
                return;
            }
            if (what == 1)
            {
                var sense = Pick(entries.SelectMany(e => e.Senses));
                var to = Pick(entries);
                if (sense is null || sense.EntryId == to.Id) return;
                Log.Add($"{who} moves {_names[sense.Id]} to {_names[to.Id]}");
                _owners[sense.Id].Add(to.Id);
                await api.MoveSense(to.Id, sense.Id, new BetweenPosition(to.Senses.LastOrDefault()?.Id, null), MoveKind.Reparent);
                return;
            }
            if (what == 2 && entries.Length > 1)
            {
                var entry = Pick(entries);
                var parts = ObjectsOf([entry]).Select(o => o.Id).ToArray();
                Log.Add($"{who} deletes {string.Join(", ", parts.Select(p => _names[p]))}");
                _deleted.UnionWith(parts);
                await api.DeleteEntry(entry.Id);
                if (random.Next(2) == 0) return;
                // An older app doesn't know that there were texts
                var knowsTexts = random.Next(2) == 0;
                Log.Add($"{who} restores it {(knowsTexts ? "with" : "without")} sending the texts");
                foreach (var (id, obj) in ObjectsOf([entry]))
                {
                    if (!knowsTexts) obj.CustomFields = null;
                    else foreach (var (key, all) in texts.Where(t => t.Key.Object == id))
                    foreach (var (oldWs, oldText) in all) changes[_time++] = new SetText(id, key.Field, oldWs, oldText);
                }
                await api.CreateEntry(entry, CreateEntryOptions.WithMainPublication with { AllowExistingIds = true });
                return;
            }
            if (what == 3 && fields.Count > 0 && random.Next(3) == 0)
            {
                // Nothing in the app can do that. The next sync has to bring the field back, with the texts of FieldWorks
                var field = Pick(AllFields.Where(fields.Contains));
                Log.Add($"{who} deletes {field}");
                changes[_time++] = new DeleteField(field);
                await api.DeleteCustomFieldDefinition(field.Id);
                return;
            }
            if (slots.Length == 0) return;
            var slot = Pick(slots);
            var (ws, spans) = NewText(slot.Field);
            if (spans is null) ws = texts.GetValueOrDefault(slot)?.Keys.First() ?? ws;
            Log.Add($"{who} sets {_names[slot.Object]} {slot.Field} {ws} to {(spans is null ? "nothing" : Write(spans))}");
            changes[_time++] = new SetText(slot.Object, slot.Field, ws, spans is null ? null : Written(slot.Field, spans));
            CustomFieldText[] text = [new(slot.Field.Id, ws, spans is null ? null : new RichString(spans))];
            await (slot.Field.Class switch
            {
                CustomFieldClass.Entry => api.SetCustomFieldTexts<Entry>(slot.Object, slot.Object, text),
                CustomFieldClass.Sense => api.SetCustomFieldTexts<Sense>(slot.Object, slot.Object, text),
                _ => api.SetCustomFieldTexts<ExampleSentence>(slot.Object, slot.Object, text),
            });
        }

        #endregion
        #region Syncs

        private async Task SyncDevice()
        {
            Log.Add("The device syncs");
            var dataModel = _deviceProject.Services.GetRequiredService<DataModel>();
            await simulation.InLexbox(async (_, lexbox) => (await dataModel.SyncWith(lexbox)).IsSynced.Should().BeTrue());
            _onlyOnDevice.Clear();
            foreach (var (time, change) in _world.Lexbox.ToArray()) _device[time] = change;
            foreach (var (time, change) in _device) _world.Lexbox[time] = change;
        }

        private async Task Sync()
        {
            var merged = Merge(_world.Copy());
            var editsDuringTheMerge = random.Next(4) == 0;
            if (editsDuringTheMerge)
            {
                simulation.DuringNextMerge = async () =>
                {
                    Log.Add("while that merges:");
                    // the merge isn't in Lexbox yet
                    var before = _world.Lexbox.Keys.ToHashSet();
                    await EditInLexbox();
                    foreach (var (time, change) in _world.Lexbox.Where(c => !before.Contains(c.Key))) merged.Lexbox[time] = change;
                };
            }
            Log.Add("Sync");
            (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
            _world = merged;
            if (editsDuringTheMerge)
            {
                // They aren't in FieldWorks yet
                _world = Merge(_world);
                (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
            }
            await CheckEveryone();
        }

        /// <summary>Nobody can say whether the merge will be finished or started over, but it must be one of them</summary>
        private async Task SyncWithInterruption()
        {
            if (random.Next(2) == 0) simulation.NextCrash = Pick(Enum.GetValues<CrashPoint>());
            else simulation.Hub.NextFault = Pick(Enum.GetValues<SendReceiveFault>());
            Log.Add($"Sync with {simulation.NextCrash?.ToString() ?? simulation.Hub.NextFault.ToString()}");
            var merged = Merge(_world.Copy());
            await simulation.SyncUnlessKilled();
            simulation.NextCrash = null;
            simulation.Hub.NextFault = null;

            var isPending = PendingMergeService.Exists(simulation.FwDataProject);
            if (isPending && random.Next(2) == 0)
            {
                // That one leaves the folder as it is, and it's out of date when a newer FwHeadless finds it again
                Log.Add("Sync with an FwHeadless that doesn't know pending merges");
                var hidden = $"{simulation.PendingMergeFolder}_hidden";
                Directory.Move(simulation.PendingMergeFolder, hidden);
                (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
                Directory.Move(hidden, simulation.PendingMergeFolder);
            }

            var before = _world.Lexbox.Keys.ToHashSet();
            if (random.Next(2) == 0) await EditInLexbox();
            foreach (var (time, change) in _world.Lexbox.Where(c => !before.Contains(c.Key))) merged.Lexbox[time] = change;

            Log.Add("Sync");
            (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
            (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
            var actual = Describe(await ReadLexbox());
            _world = new[] { Merge(merged), Merge(_world) }.FirstOrDefault(w => Describe(w) == actual)
                ?? throw new InvalidOperationException($"Lexbox has{Environment.NewLine}{actual}{Environment.NewLine}{Environment.NewLine}The model, with the merge finished:{Environment.NewLine}" +
                    $"{Describe(merged)}{Environment.NewLine}{Environment.NewLine}or started over:{Environment.NewLine}{Describe(_world)}");
            await CheckEveryone();
        }

        private IReadOnlySet<Guid> _alive = new HashSet<Guid>();

        /// <summary>The whole feature: FieldWorks' changes since the snapshot go to FW Lite, and then FieldWorks gets what FW Lite has</summary>
        private World Merge(World world)
        {
            var (fieldWorks, snapshot, lexbox) = world;
            var known = Replay(lexbox.Values);
            foreach (var field in known.Fields.Except(fieldWorks.Fields)) lexbox[_time++] = new DeleteField(field);
            foreach (var field in fieldWorks.Fields.Except(known.Fields)) lexbox[_time++] = new AddField(field);
            foreach (var obj in fieldWorks.Objects)
            foreach (var field in fieldWorks.Fields.Where(f => f.Class == _classes[obj]))
            {
                var after = fieldWorks.Texts.GetValueOrDefault((obj, field)) ?? [];
                var before = (known.Fields.Contains(field) ? snapshot.Texts : []).GetValueOrDefault((obj, field)) ?? [];
                foreach (var ws in before.Keys.Except(after.Keys)) lexbox[_time++] = new SetText(obj, field, ws, null);
                foreach (var (ws, text) in after.Where(t => before.GetValueOrDefault(t.Key) != t.Value)) lexbox[_time++] = new SetText(obj, field, ws, text);
            }
            var (_, texts) = Replay(lexbox.Values);
            return new(new([.. fieldWorks.Fields], [.. fieldWorks.Objects], texts.Copy()), new([.. fieldWorks.Fields], [.. fieldWorks.Objects], texts.Copy()), lexbox);
        }

        #endregion
        #region Checks

        /// <summary>Which words exist isn't what this is about, so the model takes that from the real thing. But none may be lost.</summary>
        private void TakeObjects(IReadOnlySet<Guid> alive)
        {
            bool MayBeDeleted(Guid obj) => _deleted.Contains(obj) || _owners[obj].Any(MayBeDeleted);
            _names.Keys.Except(alive).Except(_onlyOnDevice).Where(o => !MayBeDeleted(o)).Select(o => _names[o]).Should().BeEmpty("nobody deleted them");
            foreach (var state in new[] { _world.FieldWorks, _world.Snapshot })
            {
                state.Objects.Clear();
                state.Objects.UnionWith(alive);
                foreach (var key in state.Texts.Keys.Where(k => !alive.Contains(k.Object)).ToArray()) state.Texts.Remove(key);
            }
        }

        private string Describe(World world) => Describe((Replay(world.Lexbox.Values).Fields, _alive, Replay(world.Lexbox.Values).Texts));

        private string Describe((HashSet<Field> Fields, IReadOnlySet<Guid> Objects, Texts Texts) state) =>
            string.Join(", ", state.Fields.Select(f => f.ToString()).Order(StringComparer.Ordinal)) + "\n" + state.Texts.Describe(state.Objects, o => _names[o]);

        private async Task<(HashSet<Field> Fields, IReadOnlySet<Guid> Objects, Texts Texts)> ReadLexbox()
        {
            var result = (Fields: new HashSet<Field>(), Objects: _alive, Texts: new Texts());
            await simulation.InLexbox(async (api, _) => result = await Read(api));
            _alive = result.Objects;
            return result;
        }

        private static async Task<(HashSet<Field> Fields, IReadOnlySet<Guid> Objects, Texts Texts)> Read(IMiniLcmApi api) =>
            Read(await api.GetCustomFieldDefinitions().ToArrayAsync(), await api.GetAllEntries().ToArrayAsync());

        private static (HashSet<Field> Fields, IReadOnlySet<Guid> Objects, Texts Texts) Read(CustomFieldDefinition[] definitions, Entry[] entries)
        {
            var fields = definitions.ToDictionary(d => d.Id, d => new Field(d.Class, d.Type, d.Name));
            var texts = new Texts();
            foreach (var (id, obj) in ObjectsOf(entries))
            foreach (var (fieldId, values) in obj.CustomFields!.Texts)
                texts[(id, fields[fieldId])] = new(values.ToDictionary(v => v.Key.Code, v => Write(v.Value.Spans)));
            return ([.. fields.Values], ObjectsOf(entries).Select(o => o.Id).ToHashSet(), texts);
        }

        private async Task CheckEveryone()
        {
            var lexbox = await ReadLexbox();
            TakeObjects(lexbox.Objects);
            var expected = Describe(_world);
            Describe(lexbox).Should().Be(expected, "that's what Lexbox should have");
            Describe(ReadXml(simulation.Hub.ServerFwData)).Should().Be(Describe((_world.FieldWorks.Fields, _world.FieldWorks.Objects, _world.FieldWorks.Texts)), "that's what FieldWorks should have");
            var snapshot = await simulation.Snapshot();
            Describe(Read(snapshot.CustomFieldDefinitions!, snapshot.Entries)).Should().Be(Describe((_world.Snapshot.Fields, _world.Snapshot.Objects, _world.Snapshot.Texts)), "that's what the snapshot should have");
            await simulation.InLexbox(async (api, _) =>
            {
                await foreach (var definition in api.GetCustomFieldDefinitions())
                    definition.Label.Should().Be(_labels.GetValueOrDefault(definition.Id) ?? definition.Name);
            });
        }

        private async Task Check(string who, IMiniLcmApi api, DataModel dataModel)
        {
            Describe(await Read(api)).Should().Be(Describe(_world), $"that's what {who} should have");
            await dataModel.RegenerateSnapshots();
            Describe(await Read(api)).Should().Be(Describe(_world), $"a full replay on {who} should give the same");
        }

        private (HashSet<Field> Fields, IReadOnlySet<Guid> Objects, Texts Texts) ReadXml(string fwdata)
        {
            var document = XDocument.Parse(fwdata);
            var fields = AllFields.Where(f => document.Root!.Element("AdditionalFields")?.Elements().Any(e => IsField(e, f)) is true).ToHashSet();
            var objects = new HashSet<Guid>();
            var texts = new Texts();
            foreach (var rt in document.Root!.Elements("rt").Where(rt => rt.Attribute("class")!.Value is CustomFieldClass.Entry or CustomFieldClass.Sense or CustomFieldClass.ExampleSentence))
            {
                var id = Guid.Parse(rt.Attribute("guid")!.Value);
                objects.Add(id);
                foreach (var custom in rt.Elements("Custom").Where(c => c.HasElements))
                {
                    var field = fields.Single(f => f.Name == custom.Attribute("name")!.Value && f.Class == rt.Attribute("class")!.Value);
                    texts[(id, field)] = new(custom.Elements().ToDictionary(e => e.Attribute("ws")?.Value ?? e.Element("Run")!.Attribute("ws")!.Value, e => e.Name.LocalName == "AUni"
                        ? $"{e.Attribute("ws")!.Value}:{e.Value.Normalize(NormalizationForm.FormD)}"
                        : string.Join('|', e.Elements("Run").Select(r => $"{r.Attribute("ws")!.Value}{(r.Attribute("bold") is null ? "" : "*")}:{r.Value.Normalize(NormalizationForm.FormD)}"))));
                }
            }
            return (fields, objects, texts);
        }

        #endregion

        private static IEnumerable<(Guid Id, IHasCustomFields Object)> ObjectsOf(IEnumerable<Entry> entries) => entries.SelectMany(e =>
            e.Senses.SelectMany(s => s.ExampleSentences.Select(x => (x.Id, (IHasCustomFields)x)).Prepend((s.Id, s))).Prepend((e.Id, e)));

        private static string EditXml(string fwdata, Action<XDocument> edit)
        {
            var document = XDocument.Parse(fwdata, LoadOptions.PreserveWhitespace);
            edit(document);
            return document.Declaration + Environment.NewLine + document.ToString(SaveOptions.DisableFormatting);
        }

        private static string Write(IEnumerable<RichSpan> spans) => string.Join('|', spans.Select(s => $"{s.Ws}{(s.Bold is null ? "" : "*")}:{s.Text}"));

        /// <summary>A plain field drops the formatting</summary>
        private static string Written(Field field, RichSpan[] spans) => field.IsPlain ? $"{spans[0].Ws}:{string.Concat(spans.Select(s => s.Text))}" : Write(spans);
    }
}
