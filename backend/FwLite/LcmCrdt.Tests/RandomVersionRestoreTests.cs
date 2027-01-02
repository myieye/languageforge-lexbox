using MiniLcm.Media;
using MiniLcm.SyncHelpers;
using Xunit.Abstractions;

namespace LcmCrdt.Tests;

/// <summary>Random edits, moves, deletes and syncs on several devices, and restores of any version of any object.</summary>
public class RandomVersionRestoreTests(ITestOutputHelper output) : IAsyncLifetime
{
    private readonly List<MiniLcmApiFixture> _devices = [];

    public async Task InitializeAsync()
    {
        for (var i = 0; i < 3; i++)
        {
            var device = MiniLcmApiFixture.Create(seedWs: i == 0);
            await device.InitializeAsync();
            _devices.Add(device);
        }
    }

    public async Task DisposeAsync()
    {
        foreach (var device in _devices) await device.DisposeAsync();
    }

    /// <summary>More of them: RESTORE_SEEDS=100 RESTORE_FIRST_SEED=3</summary>
    public static TheoryData<int> Seeds()
    {
        var count = int.TryParse(Environment.GetEnvironmentVariable("RESTORE_SEEDS"), out var n) ? n : 3;
        var first = int.TryParse(Environment.GetEnvironmentVariable("RESTORE_FIRST_SEED"), out var f) ? f : 0;
        return [.. Enumerable.Range(first, count)];
    }

    private static readonly string[] WritingSystems = ["en", "fr"];
    private static readonly CustomFieldDefinition[] CustomFields =
    [
        .. from @class in new[] { CustomFieldClass.Entry, CustomFieldClass.Sense, CustomFieldClass.ExampleSentence }
           from type in new[] { CustomFieldType.SingleText, CustomFieldType.PlainMultiText }
           select new CustomFieldDefinition { Id = CustomFieldDefinition.MakeId(@class, type, type), Class = @class, Type = type, Name = type, Label = $"{@class} {type}", ValuesAreSynced = true }
    ];
    private static RichMultiString Rich(string text, string ws = "en") => new() { [ws] = new RichString(text, ws) };
    private static async Task<Entry[]> State(MiniLcmApiFixture device) => [.. (await device.Api.GetAllEntries().ToArrayAsync()).OrderBy(e => e.Id)];

    [Theory]
    [MemberData(nameof(Seeds))]
    public async Task AnyVersionComesBack_NothingElseIsLost_AndDevicesEndUpTheSame(int seed)
    {
        var random = new Random(seed);
        foreach (var field in CustomFields) await _devices[0].Api.CreateCustomFieldDefinition(field);
        for (var i = 0; i < 6; i++) await RandomEdit(random, _devices[0]);
        foreach (var device in _devices) await _devices[0].DataModel.SyncWith(device.DataModel);

        var restores = 0;
        for (var step = 0; step < 100; step++)
        {
            var device = _devices[random.Next(_devices.Count)];
            var action = random.Next(100);
            var name = "sync";
            if (action < 55) name = await RandomEdit(random, device);
            else if (action < 85)
            {
                name = await RandomRestore(random, device);
                if (name.StartsWith("restore")) restores++;
            }
            else await device.DataModel.SyncWith(_devices[random.Next(_devices.Count)].DataModel);
            output.WriteLine($"{step}: {_devices.IndexOf(device)} {name}");
        }
        restores.Should().BeGreaterThan(3, "or this tests nothing");

        for (var round = 0; round < 2; round++)
        {
            foreach (var device in _devices.Skip(1)) await _devices[0].DataModel.SyncWith(device.DataModel);
        }
        // Needs Harmony fork PR 4 to compare without this: rows can go missing after a late commit, also without a restore
        foreach (var device in _devices) await device.DataModel.RegenerateSnapshots();
        var expected = await State(_devices[0]);
        foreach (var device in _devices.Skip(1)) (await State(device)).Should().BeEquivalentTo(expected, o => o.WithStrictOrdering());
    }

    private async Task<string> RandomRestore(Random random, MiniLcmApiFixture device)
    {
        var before = await State(device);
        IObjectWithId[] objects = [.. before, .. before.SelectMany(e => e.Senses), .. before.SelectMany(e => e.Senses).SelectMany(s => s.ExampleSentences)];
        if (objects.Length == 0) return "nothing there";
        IObjectWithId obj;
        HistoryLineItem[] history;
        var tries = 0;
        do
        {
            obj = objects[random.Next(objects.Length)];
            history = await device.GetService<HistoryService>().GetHistory(obj.Id);
        } while (history.Length == 1 && ++tries < 10); // most have only one version
        var commitId = history[random.Next(history.Length)].CommitId;

        var service = device.GetService<VersionRestoreService>();
        var undo = random.Next(2) == 0;
        var restores = await service.GetVersionRestores(commitId, obj.Id);
        var restore = undo ? restores.Undo : restores.Restore;
        var version = await device.DataModel.GetAtCommit<IObjectWithId>(commitId, obj.Id);
        var beforeChange = await device.DataModel.GetBeforeCommit<IObjectWithId>(commitId, obj.Id);
        if (restore is null)
        {
            if (version.DeletedAt is null && !undo) AssertShows(obj, version, before, null);
            if (version.DeletedAt is null && undo && beforeChange is { DeletedAt: null }) AssertUndone(obj, obj, beforeChange, version, null);
            return $"no difference{(undo ? " by undo" : "")}";
        }
        (await service.RestoreVersion(commitId, obj.Id, undo, restore.CurrentSnapshotId)).Should().BeTrue();

        var now = await State(device);
        var restored = Find(now, obj.Id);
        var shown = WithOldPictureIds(restored, undo ? beforeChange! : version, obj, before);
        if (undo) AssertUndone(obj, shown, beforeChange!, version, restore.LeftOut);
        else
        {
            AssertShows(shown, version, now, restore.LeftOut);
            foreach (var fieldId in CustomTexts(restored).Keys.Except(CustomTexts(version).Keys))
                (await device.DataModel.GetBeforeCommit<CustomFieldDefinition>(commitId, fieldId))?.DeletedAt.Should().NotBeNull("otherwise it was empty then");
        }
        AssertShows(shown, WithOldPictureIds(restore.Restored, undo ? beforeChange! : version, obj, before), now, []);

        // Everything else is as it was: put the old object's own fields back and compare
        Ids(before).Except(Ids(now)).Should().BeEmpty("nothing added since is lost");
        ((IHasCustomFields)restored).CustomFields = ((IHasCustomFields)obj).CustomFields;
        if (obj is ExampleSentence example)
        {
            foreach (var added in example.Translations.Where(t => ((ExampleSentence)(undo ? beforeChange! : version)).Translations.All(old => old.Id != t.Id)))
                Text(((ExampleSentence)restored).Translations.Single(t => t.Id == added.Id).Text).Should().Be(Text(added.Text));
        }
        TakeOwnFields(restored, obj);
        // homograph numbers follow the restored headword
        now.Should().BeEquivalentTo(before, o => o.WithStrictOrdering().Excluding(e => e.HomographNumber));
        return $"restore {obj.GetType().Name}{(undo ? " by undo" : "")}, left out: {restore.LeftOut.Length}";
    }

    private static IObjectWithId Find(Entry[] state, Guid id) =>
        state.Concat<IObjectWithId>(state.SelectMany(e => e.Senses)).Concat(state.SelectMany(e => e.Senses).SelectMany(s => s.ExampleSentences)).Single(o => o.Id == id);

    private static IEnumerable<Guid> Ids(Entry[] state) => state.SelectMany(e => e.Senses.SelectMany(s =>
        s.ExampleSentences.SelectMany(x => x.Translations.Select(t => t.Id).Append(x.Id)).Concat(s.Pictures.Select(p => p.Id)).Append(s.Id)).Append(e.Id));

    private static void TakeOwnFields(IObjectWithId target, IObjectWithId source)
    {
        switch (target, source)
        {
            case (Entry t, Entry s):
                (t.LexemeForm, t.CitationForm, t.LiteralMeaning, t.Note, t.MorphType, t.PublishIn) = (s.LexemeForm, s.CitationForm, s.LiteralMeaning, s.Note, s.MorphType, s.PublishIn);
                break;
            case (Sense t, Sense s):
                (t.Gloss, t.Definition, t.PartOfSpeech, t.PartOfSpeechId, t.SemanticDomains, t.Pictures) = (s.Gloss, s.Definition, s.PartOfSpeech, s.PartOfSpeechId, s.SemanticDomains, s.Pictures);
                break;
            case (ExampleSentence t, ExampleSentence s):
                (t.Sentence, t.Reference, t.Translations) = (s.Sentence, s.Reference, s.Translations);
                break;
        }
    }

    private static Dictionary<Guid, RichMultiString> CustomTexts(IObjectWithId obj) => ((IHasCustomFields)obj).CustomFields?.Texts ?? [];
    private static string Text(MultiString text) => string.Join("|", text.Values.Where(t => t.Value != "").OrderBy(t => t.Key.Code).Select(t => $"{t.Key.Code}:{t.Value}"));
    private static string Text(RichMultiString text) => string.Join("|", text.Where(t => !t.Value.IsEmpty).OrderBy(t => t.Key.Code).Select(t => $"{t.Key.Code}:{t.Value.GetPlainText()}"));

    private static void AssertShows(IObjectWithId actual, IObjectWithId version, Entry[] state, LeftOutPart[]? leftOut)
    {
        // the version's items without the ones that are gone now
        void SameItems(IEnumerable<IObjectWithId> now, IEnumerable<IObjectWithId> then, LeftOutPartKind kind)
        {
            var (nowIds, thenIds) = (now.Select(i => i.Id).ToArray(), then.Select(i => i.Id).ToArray());
            nowIds.Except(thenIds).Should().BeEmpty();
            if (leftOut is not null) thenIds.Except(nowIds).Should().HaveCount(leftOut.Count(l => l.Kind == kind));
        }
        foreach (var (fieldId, texts) in CustomTexts(version))
        {
            if (CustomTexts(actual).TryGetValue(fieldId, out var now)) Text(now).Should().Be(Text(texts));
            else if (leftOut is not null) leftOut.Should().Contain(new LeftOutPart(LeftOutPartKind.CustomField, CustomFields.Single(f => f.Id == fieldId).Label));
        }
        switch (actual, version)
        {
            case (Entry a, Entry v):
                Text(a.LexemeForm).Should().Be(Text(v.LexemeForm));
                Text(a.CitationForm).Should().Be(Text(v.CitationForm));
                Text(a.Note).Should().Be(Text(v.Note));
                Text(a.LiteralMeaning).Should().Be(Text(v.LiteralMeaning));
                a.MorphType.Should().Be(v.MorphType);
                SameItems(a.PublishIn, v.PublishIn, LeftOutPartKind.Publication);
                break;
            case (Sense a, Sense v):
                Text(a.Gloss).Should().Be(Text(v.Gloss));
                Text(a.Definition).Should().Be(Text(v.Definition));
                SameItems(a.SemanticDomains, v.SemanticDomains, LeftOutPartKind.SemanticDomain);
                if (leftOut?.Any(l => l.Kind == LeftOutPartKind.PartOfSpeech) == false) a.PartOfSpeechId.Should().Be(v.PartOfSpeechId);
                foreach (var picture in v.Pictures)
                {
                    var elsewhere = state.SelectMany(e => e.Senses).Where(s => s.Id != a.Id).SelectMany(s => s.Pictures).Any(p => p.Id == picture.Id);
                    var here = a.Pictures.SingleOrDefault(p => p.Id == picture.Id);
                    if (here is null) elsewhere.Should().BeTrue();
                    else (Text(here.Caption), here.MediaUri).Should().Be((Text(picture.Caption), picture.MediaUri));
                }
                break;
            case (ExampleSentence a, ExampleSentence v):
                Text(a.Sentence).Should().Be(Text(v.Sentence));
                (a.Reference?.GetPlainText() ?? "").Should().Be(v.Reference?.GetPlainText() ?? "");
                v.Translations.Select(t => Text(t.Text)).Where(t => t != "").Except(a.Translations.Select(t => Text(t.Text))).Should().BeEmpty();
                break;
        }
    }

    /// <summary>
    /// A picture whose meaning was deleted comes back under a new id, because that meaning can come back too.
    /// Only such a picture gets its old id here: the same file and caption as in the version, and the old one is nowhere.
    /// </summary>
    private static IObjectWithId WithOldPictureIds(IObjectWithId restored, IObjectWithId version, IObjectWithId old, Entry[] before)
    {
        if (restored is not Sense sense) return restored;
        sense = (Sense)sense.Copy();
        var there = before.SelectMany(e => e.Senses).SelectMany(s => s.Pictures).Select(p => p.Id).ToHashSet();
        foreach (var picture in sense.Pictures.Where(p => !there.Contains(p.Id) && ((Sense)version).Pictures.All(v => v.Id != p.Id)))
        {
            var original = ((Sense)version).Pictures.FirstOrDefault(v => !there.Contains(v.Id) && sense.Pictures.All(p => p.Id != v.Id)
                && v.MediaUri == picture.MediaUri && Text(v.Caption) == Text(picture.Caption));
            original.Should().NotBeNull($"picture {picture.Id} in sense {old.Id} must be one of the version");
            picture.Id = original!.Id;
        }
        return sense;
    }

    /// <summary>Everything in an object that has a value, by name</summary>
    private static Dictionary<string, string> Values(IObjectWithId obj)
    {
        IEnumerable<(string, string)> Texts(string name, MultiString texts) => texts.Values.Select(t => ($"{name}/{t.Key.Code}", t.Value));
        IEnumerable<(string, string)> RichTexts(string name, RichMultiString texts) => texts.Select(t => ($"{name}/{t.Key.Code}", t.Value.GetPlainText()));
        IEnumerable<(string, string)> Items(IEnumerable<IObjectWithId> items) => items.Select(i => ($"item {i.Id}", "there"));
        IEnumerable<(string Name, string Value)> values = obj switch
        {
            Entry e => [..Texts("form", e.LexemeForm), ..Texts("citation", e.CitationForm), ..RichTexts("meaning", e.LiteralMeaning), ..RichTexts("note", e.Note), ("morph type", $"{e.MorphType}"), ..Items(e.PublishIn)],
            Sense s =>
            [
                ..Texts("gloss", s.Gloss), ..RichTexts("definition", s.Definition), ("item part of speech", $"{s.PartOfSpeechId}"), ..Items(s.SemanticDomains),
                ..s.Pictures.SelectMany(p => RichTexts($"part {p.Id}", p.Caption).Append(($"part {p.Id}", $"{p.MediaUri}"))),
            ],
            ExampleSentence e =>
            [
                ..RichTexts("sentence", e.Sentence), ("reference", e.Reference?.GetPlainText() ?? ""),
                ..e.Translations.SelectMany(t => RichTexts($"part {t.Id}", t.Text).Append(($"part {t.Id}", "there"))),
            ],
            _ => throw new NotSupportedException(),
        };
        values = [..values, ..CustomTexts(obj).SelectMany(t => CustomFields.Single(f => f.Id == t.Key).Type == CustomFieldType.SingleText
            ? [($"custom {t.Key}", Text(t.Value))]
            : RichTexts($"custom {t.Key}", t.Value))];
        return values.Where(v => v.Value != "").ToDictionary(v => v.Name, v => v.Value);
    }

    /// <summary>What the change did is taken back, everything else is as it was.</summary>
    private static void AssertUndone(IObjectWithId old, IObjectWithId now, IObjectWithId beforeChange, IObjectWithId afterChange, LeftOutPart[]? leftOut)
    {
        var (olds, nows, befores, afters) = (Values(old), Values(now), Values(beforeChange), Values(afterChange));
        foreach (var name in olds.Keys.Union(nows.Keys).Union(befores.Keys).Union(afters.Keys))
        {
            var (o, n, b, a) = (olds.GetValueOrDefault(name), nows.GetValueOrDefault(name), befores.GetValueOrDefault(name), afters.GetValueOrDefault(name));
            var part = name.StartsWith("part ") ? name.Split('/')[0] : null;
            if (a == b) n.Should().Be(o, $"the change didn't touch {name}");
            else if (part is not null && (!afters.ContainsKey(part) && olds.ContainsKey(part)
                || afters.ContainsKey(part) && befores.ContainsKey(part) && !olds.ContainsKey(part)
                || !befores.ContainsKey(part))) n.Should().Be(o, $"{name} is back already, was removed by another change or was added");
            else if (n != b)
            {
                n.Should().Be(o, $"{name} is either as before the change or can't come back");
                // gone, or in another sense
                (name.StartsWith("item ") || name.StartsWith("part ") || name.StartsWith("custom ")).Should().BeTrue($"{name} is a text");
                if (leftOut is not null && !name.StartsWith("part ")) leftOut.Should().NotBeEmpty();
            }
        }
    }

    private static async Task<string> RandomEdit(Random random, MiniLcmApiFixture device)
    {
        var api = device.Api;
        var entries = await State(device);
        T? Pick<T>(IEnumerable<T> items) where T : class => items.ToArray() is { Length: > 0 } all ? all[random.Next(all.Length)] : null;
        Guid NewId() { var bytes = new byte[16]; random.NextBytes(bytes); return new Guid(bytes); }
        var text = $"t{random.Next(1000)}";
        var ws = WritingSystems[random.Next(WritingSystems.Length)];
        Picture NewPicture(string caption) => new() { Id = NewId(), MediaUri = new MediaUri(NewId(), "test"), Caption = Rich(caption) };
        Sense NewSense() => new()
        {
            Id = NewId(),
            Gloss = { ["en"] = text },
            Definition = Rich(text),
            ExampleSentences = [.. Enumerable.Range(0, random.Next(3)).Select(i => new ExampleSentence { Id = NewId(), Sentence = Rich(text + i), Translations = [new Translation { Id = NewId(), Text = Rich(text) }] })],
            Pictures = [.. Enumerable.Range(0, random.Next(3)).Select(i => NewPicture(text + i))],
        };
        var entry = Pick(entries);
        var other = Pick(entries.Where(e => e.Id != entry?.Id));
        var sense = entry is null ? null : Pick(entry.Senses);
        var example = sense is null ? null : Pick(sense.ExampleSentences);
        var picture = sense is null ? null : Pick(sense.Pictures);
        var publication = Pick(await api.GetPublications().ToArrayAsync());
        var domain = Pick(await api.GetSemanticDomains().ToArrayAsync());
        var partOfSpeech = Pick(await api.GetPartsOfSpeech().ToArrayAsync());
        var anywhere = new BetweenPosition(null, null);

        async Task<string> Change(string name, Action<Entry, Sense, ExampleSentence> change)
        {
            var after = entry!.Copy();
            var s = after.Senses.FirstOrDefault(s => s.Id == sense?.Id);
            change(after, s!, s?.ExampleSentences.FirstOrDefault(x => x.Id == example?.Id)!);
            await api.UpdateEntry(entry, after);
            return name;
        }
        async Task<string> Do(string name, Task edit)
        {
            await edit;
            return name;
        }
        void Set(MultiString texts) { if (random.Next(3) == 0) texts.Values.Remove(ws); else texts[ws] = text; }
        void SetRich(RichMultiString texts) { if (random.Next(3) == 0) texts.Remove(ws); else texts[ws] = new RichString(text, ws); }

        void SetCustom(IHasCustomFields obj, string @class)
        {
            var field = Pick(CustomFields.Where(f => f.Class == @class))!;
            var texts = (obj.CustomFields ??= new()).Texts.GetValueOrDefault(field.Id, []);
            if (random.Next(3) == 0) texts.Remove(ws);
            else if (field.Type == CustomFieldType.SingleText) texts = Rich(text, ws);
            else texts[ws] = new RichString(text, ws);
            obj.CustomFields.Texts[field.Id] = texts;
        }
        async Task DeleteOrRemakeCustomField()
        {
            var field = Pick(CustomFields)!;
            if (await api.GetCustomFieldDefinitions().AnyAsync(f => f.Id == field.Id)) await api.DeleteCustomFieldDefinition(field.Id);
            else await api.CreateCustomFieldDefinition(field);
        }

        return await ((entry is null ? 0 : random.Next(33)) switch
        {
            0 or 1 => Do("new entry", api.CreateEntry(new Entry { Id = NewId(), LexemeForm = { ["en"] = $"w{random.Next(6)}" }, Senses = [NewSense(), NewSense()] })),
            2 => Do("new publication", api.CreatePublication(new Publication { Id = NewId(), Name = { ["en"] = text } })),
            3 => Do("new domain", api.CreateSemanticDomain(new SemanticDomain { Id = NewId(), Code = "1", Name = { ["en"] = text } })),
            4 => Do("new part of speech", api.CreatePartOfSpeech(new PartOfSpeech { Id = NewId(), Name = { ["en"] = text } })),
            5 when publication is not null => Do("delete publication", api.DeletePublication(publication.Id)),
            6 when domain is not null => Do("delete domain", api.DeleteSemanticDomain(domain.Id)),
            7 when partOfSpeech is not null => Do("delete part of speech", api.DeletePartOfSpeech(partOfSpeech.Id)),
            8 when entries.Length > 3 => Do("delete entry", api.DeleteEntry(entry!.Id)),
            9 or 10 => Change("word", (e, _, _) => { Set(e.CitationForm); SetRich(e.Note); }),
            11 => Change("word", (e, _, _) => { e.LexemeForm["en"] = text; SetRich(e.LiteralMeaning); e.MorphType = random.Next(2) == 0 ? MorphTypeKind.Root : MorphTypeKind.Stem; }),
            12 or 13 when publication is not null => Change("publications", (e, _, _) => { if (e.PublishIn.RemoveAll(p => p.Id == publication.Id) == 0) e.PublishIn.Add(publication); }),
            14 => Change("new sense", (e, _, _) => e.Senses.Insert(random.Next(e.Senses.Count + 1), NewSense())),
            15 when sense is not null => Change("delete sense", (e, s, _) => e.Senses.Remove(s)),
            16 when sense is not null && other is not null => Do("move sense", api.MoveSense(other.Id, sense.Id, anywhere, MoveKind.Reparent)),
            17 when sense is not null => Change("sense", (_, s, _) => { Set(s.Gloss); SetRich(s.Definition); }),
            18 when sense is not null && domain is not null => Change("domains", (_, s, _) => s.SemanticDomains = s.SemanticDomains.Any(d => d.Id == domain.Id) ? [.. s.SemanticDomains.Where(d => d.Id != domain.Id)] : [.. s.SemanticDomains, domain]),
            19 when sense is not null => Change("part of speech", (_, s, _) => (s.PartOfSpeech, s.PartOfSpeechId) = (partOfSpeech, partOfSpeech?.Id)),
            20 when sense is not null => Change("new example and picture", (_, s, _) => { s.ExampleSentences.Add(new ExampleSentence { Id = NewId(), Sentence = Rich(text) }); s.Pictures.Insert(0, NewPicture(text)); }),
            21 when picture is not null => Do("delete picture", api.DeletePicture(entry!.Id, sense!.Id, picture.Id)),
            22 when picture is not null => Change("caption and order", (_, s, _) => { SetRich(s.Pictures.First(p => p.Id == picture.Id).Caption); s.Pictures.Reverse(); }),
            23 when picture is not null && Pick((other?.Senses ?? []).Concat(entry!.Senses).Where(s => s.Id != sense!.Id)) is { } target => Do("move picture", api.MovePicture(entries.First(e => e.Senses.Any(s => s.Id == target.Id)).Id, target.Id, picture.Id, anywhere, MoveKind.Reparent)),
            24 when example is not null => Change("example", (_, _, x) => { SetRich(x.Sentence); x.Reference = random.Next(2) == 0 ? null : new RichString(text, "en"); }),
            25 when example is not null => Change("translation", (_, _, x) => { if (x.Translations.Count == 0) x.Translations.Add(new Translation { Id = NewId(), Text = Rich(text) }); else if (random.Next(2) == 0) x.Translations.Clear(); else SetRich(x.Translations[0].Text); }),
            26 when example is not null => Change("delete example", (_, s, x) => s.ExampleSentences.Remove(x)),
            27 or 28 => Change("custom texts of the word", (e, _, _) => SetCustom(e, CustomFieldClass.Entry)),
            29 or 30 when example is not null => Change("custom texts of the sense and example", (_, s, x) => { SetCustom(s, CustomFieldClass.Sense); SetCustom(x, CustomFieldClass.ExampleSentence); }),
            31 => Do("delete or remake a custom field", DeleteOrRemakeCustomField()),
            _ => Change("lexeme form", (e, _, _) => e.LexemeForm["en"] = text),
        });
    }
}
