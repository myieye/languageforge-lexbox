import re,sys
W=sys.argv[1]
s=open('/home/user/wt/'+W+'/backend/Testing/FwHeadless/Services/UnreadableChangeTests.cs').read()
s=s.replace('UnreadableChangeTests','RandomFieldWorksTests')
s=re.sub(r'\n    \[(Fact|Theory)\]','',s); s=re.sub(r'\n    \[InlineData\([^\n]*\)\]','',s)
i=s.index('    /// <summary>keeps commits like Lexbox does')
s=s[:i]+'''
    private sealed class VersionKey(int version) : IModelCacheKeyFactory
    {
        public object Create(DbContext context, bool designTime) => ($"random{version}", context.GetType(), designTime);
    }
    private sealed class VersionKey1() : IModelCacheKeyFactory { public object Create(DbContext c, bool d) => ("random1", c.GetType(), d); }
    private sealed class VersionKey2() : IModelCacheKeyFactory { public object Create(DbContext c, bool d) => ("random2", c.GetType(), d); }

    private sealed class KindConverter(int version) : JsonConverter<MorphTypeKind>
    {
        public override MorphTypeKind Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var name = reader.GetString()!;
            if (name == "Kind1" && version >= 1) return MorphTypeKind.Phrase;
            if (name == "Kind2" && version >= 2) return MorphTypeKind.DiscontiguousPhrase;
            return Enum.Parse<MorphTypeKind>(name);
        }
        public override void Write(Utf8JsonWriter writer, MorphTypeKind value, JsonSerializerOptions options) => writer.WriteStringValue(
            value == MorphTypeKind.Phrase && version >= 1 ? "Kind1" : value == MorphTypeKind.DiscontiguousPhrase && version >= 2 ? "Kind2" : value.ToString());
    }

    /// <summary>version 1 forgets to list the entry type; version 2 lists nothing but its own type</summary>
    private static Action<IServiceCollection> Version(int version) => services =>
    {
        if (version == 0) return;
        services.Configure<HarmonyConfig>(config =>
        {
            var first = config.CurrentModelVersion + 1;
            config.ModelVersionBuilder.Add(first, "One", v => { if (Listed) v.Change<CreateEntryChange>(); else v.Change<SetPartOfSpeechChange>(); });
            if (version > 1) config.ModelVersionBuilder.Add(first + 1, "Two", v => { v.Change<CreateFutureEntryChange>(); if (Listed) v.Change<CreateEntryChange>(); });
            config.ConfigureJsonOptions(options => options.Converters.Add(new KindConverter(version)));
        });
        if (version == 1) services.ConfigureDbContext<LcmCrdtDbContext>(o => o.ReplaceService<IModelCacheKeyFactory, VersionKey1>());
        else services.ConfigureDbContext<LcmCrdtDbContext>(o => o.ReplaceService<IModelCacheKeyFactory, VersionKey2>());
    };
    private static bool Listed;

    public static IEnumerable<object[]> Seeds()
    {
        var first = int.Parse(Environment.GetEnvironmentVariable("FIRST") ?? "1");
        return Enumerable.Range(first, int.Parse(Environment.GetEnvironmentVariable("ROUNDS") ?? "3")).Select(i => new object[] { i });
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public async Task Random(int seed)
    {
        var random = new Random(seed);
        Listed = seed % 2 == 0;
        var log = new List<string>();
        var glosses = new Dictionary<Guid, string>(); // sense -> last gloss, apps only
        var definitions = new Dictionary<Guid, string>(); // sense -> last definition, FieldWorks only
        var home = new Dictionary<Guid, Guid>();
        var seenByFieldWorks = new HashSet<Guid>();
        var entries = new Dictionary<Guid, int>(); // entry -> version needed
        foreach (var sense in _entry.Senses) { home[sense.Id] = _entry.Id; glosses[sense.Id] = sense.Gloss["en"]; }
        entries[_entry.Id] = 0;
        var server = 0;
        int blocked = 0, merged = 0, during = 0;

        void App(int version)
        {
            var known = entries.Where(e => e.Value <= version && !pendingFw.Contains(e.Key)).Select(e => e.Key).ToArray();
            var senses = home.Where(h => entries[h.Value] <= version && !pendingFw.Contains(h.Value)).Select(h => h.Key).ToArray();
            var authored = CurrentVersion + version;
            switch (random.Next(5))
            {
                case 0 or 1:
                    var id = Guid.NewGuid();
                    var needs = random.Next(version + 1);
                    var type = needs == 2 && random.Next(2) == 0 ? UnknownType : UnknownContent;
                    var kind = type == UnknownType ? "Stem" : needs == 0 ? "Stem" : $"Kind{needs}";
                    var sense = Guid.NewGuid();
                    _lexbox.Receive(authored, (id, $$"""{"$type":"{{type}}","lexemeForm":{"en":"e{{id:N}}"},"morphType":"{{kind}}","entityId":"{{id}}"}"""),
                        (sense, $$"""{"$type":"CreateSenseChange","entryId":"{{id}}","order":1,"gloss":{"en":"g"},"entityId":"{{sense}}"}"""));
                    entries[id] = needs; home[sense] = id; glosses[sense] = "g";
                    log.Add($"app{version} adds {type} {kind} {id} with {sense}");
                    break;
                case 2 when senses.Length > 0:
                    var moved = senses[random.Next(senses.Length)];
                    var target = known[random.Next(known.Length)];
                    if (home[moved] == target) break;
                    _lexbox.Receive(authored, (moved, $$"""{"$type":"MoveSenseToEntryChange","entryId":"{{target}}","order":{{random.Next(2, 9)}},"entityId":"{{moved}}"}"""));
                    home[moved] = target;
                    log.Add($"app{version} moves {moved} to {target}");
                    break;
                case 3 when senses.Length > 0:
                    var edited = senses[random.Next(senses.Length)];
                    glosses[edited] = $"g{log.Count}";
                    _lexbox.Receive(authored, (edited, $$"""{"$type":"jsonPatch:Sense","patchDocument":[{"op":"add","path":"/gloss/en","value":"{{glosses[edited]}}"}],"entityId":"{{edited}}"}"""));
                    log.Add($"app{version} edits {edited} to {glosses[edited]}");
                    break;
            }
        }

        async Task FieldWorks() => await InFieldWorks(async fwData =>
        {
            var all = await fwData.GetAllEntries().ToArrayAsync();
            var senses = all.SelectMany(e => e.Senses.Select(s => (Entry: e, Sense: s))).ToArray();
            if (random.Next(3) == 0 || senses.Length == 0)
            {
                var added = await fwData.CreateEntry(new Entry { LexemeForm = { ["en"] = $"fw{log.Count}" }, Senses = [new Sense { Gloss = { ["en"] = "fwg" } }] });
                entries[added.Id] = 0; home[added.Senses[0].Id] = added.Id; glosses[added.Senses[0].Id] = "fwg";
                log.Add($"FieldWorks adds {added.Id}");
                pendingFw.Add(added.Id); // apps don't have it before the next merge
                return;
            }
            var (entry, one) = senses[random.Next(senses.Length)];
            definitions[one.Id] = $"d{log.Count}";
            await fwData.UpdateSense(entry.Id, one.Id, new UpdateObjectInput<Sense>().Set(s => s.Definition["en"], new RichString(definitions[one.Id], "en")));
            log.Add($"FieldWorks edits {one.Id} to {definitions[one.Id]}");
        });

        async Task Merge(int version, bool arrive)
        {
            var arrived = false;
            var result = await Sync(services =>
            {
                Version(version)(services);
                if (arrive) DuringTheMerge(services, async sync =>
                {
                    if (arrived) return;
                    arrived = true;
                    App(2); App(2);
                    await sync.SyncHarmonyProject();
                });
            });
            if (arrived) during++;
            log.Add($"server{version} {result.Status} {result.SyncResult} arrived={arrived} {result.Error?.Split('\\n')[0]}");
            result.Status.Should().BeOneOf(SyncJobStatusEnum.Success, SyncJobStatusEnum.UnableToSync);
            if (result.Status == SyncJobStatusEnum.Success) { merged++; pendingFw.Clear(); }
            else { blocked++; entries.Values.Any(v => v > version).Should().BeTrue("something is unreadable"); }
        }

        try
        {
            for (var step = 0; step < 14; step++)
            {
                switch (random.Next(10))
                {
                    case < 4: App(random.Next(3)); break;
                    case < 6: await FieldWorks(); break;
                    case 6 when random.Next(2) == 0:
                        var next = random.Next(3);
                        if (next != server) { Deploy(); server = next; log.Add($"deploy {next}"); }
                        break;
                    default: await Merge(server, random.Next(4) == 0); break;
                }
            }
            if (server != 2) { Deploy(); server = 2; }
            await Merge(2, false);
            await Merge(2, false);
            var last = await Sync(Version(2));
            last.SyncResult.Should().Be(new SyncResult(0, 0));
            await InFieldWorks(async fwData =>
            {
                var all = await fwData.GetAllEntries().ToArrayAsync();
                all.Select(e => e.Id).Should().BeEquivalentTo(entries.Keys, "nobody deleted an entry");
                var senses = all.SelectMany(e => e.Senses.Select(s => (Entry: e.Id, Sense: s))).ToArray();
                senses.ToDictionary(s => s.Sense.Id, s => s.Entry).Should().BeEquivalentTo(home);
                senses.ToDictionary(s => s.Sense.Id, s => s.Sense.Gloss["en"]).Should().BeEquivalentTo(glosses);
                senses.Where(s => definitions.ContainsKey(s.Sense.Id)).ToDictionary(s => s.Sense.Id, s => s.Sense.Definition["en"].GetPlainText()).Should().BeEquivalentTo(definitions);
            });
            _lexbox.Changes("DeleteChange", "delete:").Should().BeEmpty();
        }
        catch (Exception e)
        {
            throw new Exception($"seed {seed}: {e.Message[..Math.Min(1500, e.Message.Length)]}\\n{string.Join('\\n', log)}", e);
        }
        File.AppendAllText(Environment.GetEnvironmentVariable("STATS") ?? "/dev/null", $"{seed} merged={merged} blocked={blocked} during={during}\\n");
    }
    private readonly List<Guid> pendingFw = [];

'''+s[i:]
open('/home/user/wt/'+W+'/backend/Testing/FwHeadless/Services/RandomFieldWorksTests.cs','w').write(s)
