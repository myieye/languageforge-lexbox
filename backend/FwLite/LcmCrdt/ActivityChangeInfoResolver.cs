using System.Collections.Immutable;
using System.Globalization;
using System.Linq.Expressions;
using System.Text.RegularExpressions;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Comments;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Data;
using LinqToDB;
using LinqToDB.EntityFrameworkCore;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Db;

namespace LcmCrdt;

/// <summary>
/// Batch-resolves context for each change in a page of activity, so summaries
/// can name the entry/sense/possibility a change is about without a per-row lookup.
///
/// In most cases we simply load CURRENT data: (headwords, glosses, possibility names, example-sentence snippets)
/// - From the projected tables
/// - Deleted objects are recovered from their latest snapshot.
/// e.g. CreateEntryChange shows the entry's CURRENT headword - NOT the headword at CREATION time.
/// We don't read from the change payload, since only some changes carry enough data to compute a label
/// and mixed historical/current rows would be worse than uniform drift.
///
/// Comment changes are the exception:
/// - Every change carries the full comment text
///
/// Degradable: leaves <see cref="ActivityChangeInfo.Entry"/> and <see cref="ActivityChangeInfo.ObjectName"/> null for types it doesn't resolve.
/// </summary>
internal static class ActivityChangeInfoResolver
{
    public static async Task<ProjectActivity[]> ResolveAsync(ICrdtDbContext db, IReadOnlyList<UnresolvedActivity> activities, WritingSystems writingSystems,
        IReadOnlyDictionary<(Guid CommitId, Guid EntityId), Guid>? keptFrom = null,
        IReadOnlyDictionary<(Guid CommitId, Guid EntityId), Guid>? movedFrom = null)
    {
        HashSet<Guid> entryIds = [.. keptFrom?.Values ?? [], .. movedFrom?.Values ?? []];
        var senseIds = new HashSet<Guid>();
        var exampleIds = new HashSet<Guid>();
        var componentIds = new HashSet<Guid>();
        var partOfSpeechIds = new HashSet<Guid>();
        var semanticDomainIds = new HashSet<Guid>();
        var publicationIds = new HashSet<Guid>();
        var complexFormTypeIds = new HashSet<Guid>();
        var variantIds = new HashSet<Guid>();
        var variantTypeIds = new HashSet<Guid>();
        var morphTypeIds = new HashSet<Guid>();
        var customFieldIds = new HashSet<Guid>();
        var writingSystemIds = new HashSet<Guid>();
        var reversalEntryIds = new HashSet<Guid>();
        var customViewIds = new HashSet<Guid>();
        var pluginIds = new HashSet<Guid>();
        var commentThreadIds = new HashSet<Guid>();
        var userCommentIds = new HashSet<Guid>();

        foreach (var change in activities.SelectMany(a => a.Changes))
        {
            IdsOf(change.Change.EntityType)?.Add(change.EntityId);

            // Some changes name a referenced item only by id; fold those ids into the same batch-loads so we can label them.
            switch (change.Change)
            {
                case SetPartOfSpeechChange { PartOfSpeechId: { } posId }: partOfSpeechIds.Add(posId); break;
                case AddSemanticDomainChange a: semanticDomainIds.Add(a.SemanticDomain.Id); break;
                case RemoveSemanticDomainChange r: semanticDomainIds.Add(r.SemanticDomainId); break;
                case AddPublicationChange a: publicationIds.Add(a.Publication.Id); break;
                case RemovePublicationChange r: publicationIds.Add(r.PublicationId); break;
                case AddComplexFormTypeChange a: complexFormTypeIds.Add(a.ComplexFormType.Id); break;
                case RemoveComplexFormTypeChange r: complexFormTypeIds.Add(r.ComplexFormTypeId); break;
                case AddVariantTypeChange a: variantTypeIds.Add(a.VariantTypeId); break;
                case RemoveVariantTypeChange r: variantTypeIds.Add(r.VariantTypeId); break;
                case ISetCustomFieldTextChange s: customFieldIds.Add(s.FieldId); break;
                case MergeChange<Entry> m: entryIds.Add(m.IntoId); break;
                case MergeChange<Sense> m: senseIds.Add(m.IntoId); break;
                case UndoMergeChange<Entry> { IntoId: { } intoId }: entryIds.Add(intoId); break;
                case UndoMergeChange<Sense> { IntoId: { } intoId }: senseIds.Add(intoId); break;
                case SetViewAssignmentChange { ViewId: { } viewId } when Guid.TryParse(viewId, out var id): customViewIds.Add(id); break;
                case AddEntryComponentChange a:
                    entryIds.Add(a.ComponentEntryId);
                    entryIds.Add(a.ComplexFormEntryId);
                    break;
                case SetReviewMarkChange r: entryIds.Add(r.EntryId); break;
            }
        }

        // Comments resolve to the entry/sense/example their thread is attached to (subject) plus a snippet of the
        // comment text (target), mirroring example sentences. Load comments and their threads up front so the
        // commented subject's id can join the entry/sense/example batch-loads below (via the cascade further down).
        var userComments = await LoadWithRecovery(db, userCommentIds, LoadUserComments);
        AddOwners(userComments.Values);
        var commentThreads = await LoadWithRecovery(db, commentThreadIds, LoadCommentThreads);
        AddOwners(commentThreads.Values);

        // Walk up to the owning entry. A component link has two, so we can name either end.
        var components = await LoadWithRecovery(db, componentIds, LoadComponents);
        AddOwners(components.Values);
        var variants = await LoadWithRecovery(db, variantIds, LoadVariants);
        AddOwners(variants.Values);
        var examples = await LoadWithRecovery(db, exampleIds, LoadExamples);
        AddOwners(examples.Values);
        var senses = await LoadWithRecovery(db, senseIds, LoadSenses);
        AddOwners(senses.Values);

        var sensesByEntry = await LoadSensesByEntry(db, [.. senses.Values.Select(s => s.EntryId)]);

        var entries = await LoadWithRecovery(db, entryIds, LoadEntries);
        var partsOfSpeech = await LoadNamed<PartOfSpeech>(db, partOfSpeechIds, p => new PartOfSpeech { Id = p.Id, Name = p.Name });
        var semanticDomains = await LoadWithRecovery(db, semanticDomainIds, LoadSemanticDomains);
        var publications = await LoadNamed<Publication>(db, publicationIds, p => new Publication { Id = p.Id, Name = p.Name });
        var complexFormTypes = await LoadNamed<ComplexFormType>(db, complexFormTypeIds, c => new ComplexFormType { Id = c.Id, Name = c.Name });
        var variantTypes = await LoadNamed<VariantType>(db, variantTypeIds, t => new VariantType { Id = t.Id, Name = t.Name });
        var morphTypes = await LoadNamed<MorphType>(db, morphTypeIds, m => new MorphType { Id = m.Id, Kind = m.Kind, Name = m.Name });
        var customFields = await LoadNamed<CustomFieldDefinition>(db, customFieldIds,
            f => new CustomFieldDefinition { Id = f.Id, Class = f.Class, Type = f.Type, Name = f.Name, Label = f.Label });
        var writingSystemsById = await LoadNamed<WritingSystem>(db, writingSystemIds,
            w => new WritingSystem { Id = w.Id, WsId = w.WsId, Name = w.Name, Abbreviation = w.Abbreviation, Font = w.Font, Type = w.Type });
        var reversalEntries = await LoadNamed<ReversalEntry>(db, reversalEntryIds, r => new ReversalEntry { Id = r.Id, WritingSystem = r.WritingSystem, Form = r.Form });
        var customViews = await LoadNamed<CustomView>(db, customViewIds, v => new CustomView { Id = v.Id, Name = v.Name });
        var plugins = await LoadNamed<Plugin>(db, pluginIds, p => new Plugin { Id = p.Id, Name = p.Name, MediaUri = p.MediaUri });

        // Used to render headwords, so skip the load entirely when no entry is being resolved.
        var morphLookup = entryIds.Count == 0
            ? []
            : (await db.Set<MorphType>().Select(m => new MorphType { Kind = m.Kind, Prefix = m.Prefix, Postfix = m.Postfix }).ToListAsyncLinqToDB())
                .GroupBy(m => m.Kind)
                .ToDictionary(g => g.Key, g => g.First());

        // A dictionary for quick order lookup, so we can iterate multi-strings instead of known WS's
        // in case we only have values for "missing"/deleted WS's
        // Words and examples in a vernacular writing system, everything else in an analysis one, as in the rest of the app
        var vernacularFirst = BuildWsOrder(writingSystems.Vernacular.Concat(writingSystems.Analysis));
        var analysisFirst = BuildWsOrder(writingSystems.Analysis.Concat(writingSystems.Vernacular));

        var withPhoto = await LoadEntriesWithPhoto(db, [.. entries.Values.Where(e => PlainHeadword(e) is null).Select(e => e.Id)]);

        // A word that is only recorded so far is recognized by its meaning
        var sensesOfMarkedWithoutHeadword = await LoadSensesByEntry(db, [.. activities.SelectMany(a => a.Changes)
            .Select(c => c.Change).OfType<SetReviewMarkChange>().Select(c => c.EntryId)
            .Where(id => EntryName(id).Headword is null)]);

        return [.. activities.Select(activity => new ProjectActivity(
            activity.CommitId,
            activity.Timestamp,
            [.. activity.Changes.Select(change => new ActivityChange(change, Build(change)))],
            activity.Metadata))];

        HashSet<Guid>? IdsOf(Type? type) => type?.Name switch
        {
            nameof(Entry) => entryIds,
            nameof(Sense) => senseIds,
            nameof(ExampleSentence) => exampleIds,
            nameof(ComplexFormComponent) => componentIds,
            nameof(PartOfSpeech) => partOfSpeechIds,
            nameof(SemanticDomain) => semanticDomainIds,
            nameof(Publication) => publicationIds,
            nameof(ComplexFormType) => complexFormTypeIds,
            nameof(Variant) => variantIds,
            nameof(VariantType) => variantTypeIds,
            nameof(CustomFieldDefinition) => customFieldIds,
            nameof(MorphType) => morphTypeIds,
            nameof(WritingSystem) => writingSystemIds,
            nameof(ReversalEntry) => reversalEntryIds,
            nameof(CustomView) => customViewIds,
            nameof(Plugin) => pluginIds,
            nameof(CommentThread) => commentThreadIds,
            nameof(UserComment) => userCommentIds,
            _ => null
        };

        // Queues what the objects belong to, so load bottom-up: an owner's ids must be complete before it's loaded.
        void AddOwners(IEnumerable<IObjectWithId> objects)
        {
            foreach (var (type, id) in objects.SelectMany(EntryOwnership.GetOwners)) IdsOf(type)?.Add(id);
        }

        ActivityChangeInfo Build(ChangeEntity<IChange> change)
        {
            return ResolveReorder(change) ?? ResolveSubject(change) with
            {
                Target = ResolveTarget(change),
                KeptFrom = keptFrom?.TryGetValue((change.CommitId, change.EntityId), out var mergedId) is true ? EntryName(mergedId) : null,
            };
        }

        // A reorder reads best as "<container> · Reordered <item> <name>": the subject is the parent whose list changed, the target is the moved item.
        ActivityChangeInfo? ResolveReorder(ChangeEntity<IChange> change) => change.Change switch
        {
            Changes.SetOrderChange<Sense> when senses.TryGetValue(change.EntityId, out var sense) =>
                new ActivityChangeInfo(EntryName(sense.EntryId), Target: TextTarget(SenseLabel(sense))),
            Changes.SetOrderChange<ExampleSentence> when examples.TryGetValue(change.EntityId, out var ex) && senses.TryGetValue(ex.SenseId, out var exSense) =>
                new ActivityChangeInfo(EntryName(exSense.EntryId), SenseName(exSense), Target: TextTarget(ExampleSnippet(ex.Sentence, vernacularFirst))),
            Changes.SetOrderChange<ComplexFormComponent> when components.TryGetValue(change.EntityId, out var comp) =>
                new ActivityChangeInfo(EntryName(comp.ComplexFormEntryId), Target: EntryTarget(comp.ComponentEntryId)),
            _ => null
        };

        ActivityChangeInfo ResolveSubject(ChangeEntity<IChange> change)
        {
            var id = change.EntityId;
            switch (change.Change.EntityType?.Name)
            {
                case nameof(Entry):
                    return new ActivityChangeInfo(EntryName(id));
                case nameof(Sense) when senses.TryGetValue(id, out var sense):
                    // Adding or removing a sense is a change to its parent entry's structure, so both read as
                    // entry-level ("headword · Added sense senseN" / "· Removed sense senseN"): the subject is the
                    // parent entry's headword and the sense identifier goes to Target.
                    if (change.Change is CreateSenseChange or DeleteChange<Sense>)
                        return new ActivityChangeInfo(EntryName(sense.EntryId));
                    // Field edits carry the sense so they read as sense-level
                    // (the sense itself is what's constant, a field is what changed).
                    return new ActivityChangeInfo(EntryName(sense.EntryId), SenseName(sense));
                case nameof(ExampleSentence) when examples.TryGetValue(id, out var ex) && senses.TryGetValue(ex.SenseId, out var exSense):
                    // Example edits carry the parent sense.
                    // Unlike senses they don't have a "name" and a 3-level subject would be quite verbose.
                    // Consumers can treat the target as part of the subject if they want
                    return new ActivityChangeInfo(EntryName(exSense.EntryId), SenseName(exSense));
                case nameof(ComplexFormComponent) when components.TryGetValue(id, out var component):
                    return new ActivityChangeInfo(EntryName(component.ComplexFormEntryId));
                case nameof(Variant) when variants.TryGetValue(id, out var variant):
                    return new ActivityChangeInfo(EntryName(variant.VariantEntryId));
                case nameof(PartOfSpeech) when partsOfSpeech.TryGetValue(id, out var pos):
                    return ObjectInfo(Label(pos.Name));
                case nameof(SemanticDomain) when semanticDomains.TryGetValue(id, out var domain):
                    return ObjectInfo(SemanticDomainLabel(domain));
                case nameof(Publication) when publications.TryGetValue(id, out var publication):
                    return ObjectInfo(Label(publication.Name));
                case nameof(ComplexFormType) when complexFormTypes.TryGetValue(id, out var cft):
                    return ObjectInfo(Label(cft.Name));
                case nameof(VariantType) when variantTypes.TryGetValue(id, out var variantType):
                    return ObjectInfo(Label(variantType.Name));
                case nameof(MorphType) when morphTypes.TryGetValue(id, out var morphType):
                    return ObjectInfo(Label(morphType.Name));
                case nameof(CustomFieldDefinition) when customFields.TryGetValue(id, out var customField):
                    return ObjectInfo(CustomFieldLabel(customField));
                case nameof(WritingSystem) when writingSystemsById.TryGetValue(id, out var ws):
                    return ObjectInfo(NullIfEmpty(ws.Name));
                case nameof(ReversalEntry) when reversalEntries.TryGetValue(id, out var reversalEntry):
                    return ObjectInfo(Label(reversalEntry.Form));
                case nameof(CustomView) when customViews.TryGetValue(id, out var view):
                    return ObjectInfo(NullIfEmpty(view.Name));
                case nameof(Plugin) when plugins.TryGetValue(id, out var plugin):
                    return ObjectInfo(NullIfEmpty(plugin.Name));
                case nameof(CommentThread) when commentThreads.TryGetValue(id, out var thread):
                    return CommentSubject(thread);
                case nameof(UserComment) when userComments.TryGetValue(id, out var comment)
                                            && commentThreads.TryGetValue(comment.CommentThreadId, out var commentThread):
                    return CommentSubject(commentThread);
                case nameof(ReviewMark) when change.Change is SetReviewMarkChange mark:
                    return MarkedEntry(mark.EntryId);
                default:
                    return new ActivityChangeInfo(null);
            }
        }

        ActivityChangeInfo ObjectInfo(string? name) => new(null, ObjectName: name);

        ActivityChangeInfo MarkedEntry(Guid entryId)
        {
            var label = sensesOfMarkedWithoutHeadword.GetValueOrDefault(entryId)?.Select(SenseLabel).FirstOrDefault(l => l is not null);
            return new ActivityChangeInfo(EntryName(entryId), label is null ? null : new ActivitySenseName(label, null));
        }

        ActivityChangeInfo CommentSubject(CommentThread thread) => thread.SubjectType switch
        {
            SubjectType.Entry =>
                new ActivityChangeInfo(EntryName(thread.SubjectId)),
            SubjectType.Sense when senses.TryGetValue(thread.SubjectId, out var sense) =>
                new ActivityChangeInfo(EntryName(sense.EntryId), SenseName(sense)),
            SubjectType.ExampleSentence when examples.TryGetValue(thread.SubjectId, out var ex) && senses.TryGetValue(ex.SenseId, out var exSense) =>
                new ActivityChangeInfo(EntryName(exSense.EntryId), SenseName(exSense)),
            _ => new ActivityChangeInfo(null)
        };

        ActivityTarget? ResolveTarget(ChangeEntity<IChange> change) => change.Change switch
        {
            // Component links resolve the component being linked (the change's subject is the complex form).
            AddEntryComponentChange a => EntryTarget(a.ComponentEntryId),
            // The subject is the entry that stays
            // A deleted component link (e.g. "Removed component"): name the component from the recovered link.
            _ when change.Change.EntityType == typeof(ComplexFormComponent)
                   && components.TryGetValue(change.EntityId, out var link) => EntryTarget(link.ComponentEntryId),
            MergeChange<Entry> m => EntryTarget(m.IntoId),
            MoveSenseToEntryChange => movedFrom?.TryGetValue((change.CommitId, change.EntityId), out var fromId) is true ? EntryTarget(fromId) : null,
            UndoMergeChange<Entry> { IntoId: { } intoId } => EntryTarget(intoId),
            AddVariantTypeChange or RemoveVariantTypeChange => TextTarget(TargetLabel(change)),
            // The subject is the variant, so name what it's a variant of
            _ when change.Change.EntityType == typeof(Variant)
                   && variants.TryGetValue(change.EntityId, out var variant) => EntryTarget(variant.MainEntryId),
            _ => TextTarget(TargetLabel(change))
        };

        static ActivityTarget? TextTarget(string? text) => text is null ? null : new ActivityTarget(text);

        ActivityTarget? EntryTarget(Guid entryId) =>
            entries.TryGetValue(entryId, out var entry) && PlainHeadword(entry) is { } headword
                ? new ActivityTarget(headword, entry.HomographNumber)
                : null;

        // The item a change references (the part of speech set, the domain/publication/type removed).
        string? TargetLabel(ChangeEntity<IChange> change) => change.Change switch
        {
            SetPartOfSpeechChange { PartOfSpeechId: { } id } when partsOfSpeech.TryGetValue(id, out var pos) => Label(pos.Name),
            AddSemanticDomainChange a when semanticDomains.TryGetValue(a.SemanticDomain.Id, out var domain) => SemanticDomainLabel(domain),
            RemoveSemanticDomainChange r when semanticDomains.TryGetValue(r.SemanticDomainId, out var domain) => SemanticDomainLabel(domain),
            AddPublicationChange a when publications.TryGetValue(a.Publication.Id, out var publication) => Label(publication.Name),
            RemovePublicationChange r when publications.TryGetValue(r.PublicationId, out var publication) => Label(publication.Name),
            AddComplexFormTypeChange a when complexFormTypes.TryGetValue(a.ComplexFormType.Id, out var cft) => Label(cft.Name),
            RemoveComplexFormTypeChange r when complexFormTypes.TryGetValue(r.ComplexFormTypeId, out var cft) => Label(cft.Name),
            AddVariantTypeChange a when variantTypes.TryGetValue(a.VariantTypeId, out var type) => Label(type.Name),
            RemoveVariantTypeChange r when variantTypes.TryGetValue(r.VariantTypeId, out var type) => Label(type.Name),
            ISetCustomFieldTextChange s when customFields.TryGetValue(s.FieldId, out var customField) => CustomFieldLabel(customField),
            // A view that comes with the app is named by the viewer, which translates it.
            SetViewAssignmentChange { ViewId: { } viewId } when Guid.TryParse(viewId, out var id) && customViews.TryGetValue(id, out var view) => NullIfEmpty(view.Name),
            // Sense create/delete pair with the ResolveSubject override above: subject is the parent entry
            // headword, target names the sense ("gwa₁ · Added sense senseN").
            CreateSenseChange or DeleteChange<Sense> when senses.TryGetValue(change.EntityId, out var sense) => SenseLabel(sense),
            MergeChange<Sense> m when senses.TryGetValue(m.IntoId, out var into) => SenseLabel(into),
            UndoMergeChange<Sense> { IntoId: { } intoId } when senses.TryGetValue(intoId, out var into) => SenseLabel(into),
            // Comment quotes: create and edit both carry the complete new text, so every row can quote what was
            // written at that moment (the subject already names what it's a comment on). Must precede the
            // entity-type fallback below, which would show the current text.
            CreateUserCommentChange c => CommentSnippet(c.Text),
            EditUserCommentChange c => CommentSnippet(c.Text),
            // Any change to an example sentence names the sentence itself as the target: a short truncated
            // snippet of the current text, since the full text is too long and is the example's only identity.
            _ when change.Change.EntityType == typeof(ExampleSentence)
                   && examples.TryGetValue(change.EntityId, out var ex) => ExampleSnippet(ex.Sentence, vernacularFirst),
            // A deleted comment names its last known text, recovered from its final snapshot.
            _ when change.Change.EntityType == typeof(UserComment)
                   && userComments.TryGetValue(change.EntityId, out var comment) => CommentSnippet(comment.Text),
            _ => null
        };

        ActivityEntryName EntryName(Guid entryId) =>
            entries.TryGetValue(entryId, out var entry) && PlainHeadword(entry) is { } headword
                ? new ActivityEntryName(entryId, headword, entry.HomographNumber)
                : new ActivityEntryName(entryId, null, 0, HasRecording(entry), withPhoto.Contains(entryId) ? true : null);

        static bool? HasRecording(Entry? entry) =>
            entry is not null && entry.CitationForm.Values.Concat(entry.LexemeForm.Values).Any(v => v.Key.IsAudio && !string.IsNullOrEmpty(v.Value)) ? true : null;

        string? PlainHeadword(Entry entry) => BestAlternative(
            EntryQueryHelpers.ComputeHeadwords(entry, morphLookup).Values,
            vernacularFirst,
            v => v);

        ActivitySenseName SenseName(Sense sense) => new(SenseLabel(sense), SenseNumber(sense));

        // Current position among the entry's live senses (mirrors FieldWorks). A deleted sense (recovered from its
        // snapshot) is absent from the live list, so it has no number.
        string? SenseNumber(Sense sense)
        {
            var siblings = sensesByEntry.GetValueOrDefault(sense.EntryId) ?? [];
            return siblings.Count <= 1 ? null : SenseNumbers.Of(siblings).GetValueOrDefault(sense.Id);
        }

        // Gloss, else a definition snippet, like the preview's sense anchor. The number is a separate field, so it
        // can't be mistaken for a homograph number.
        string? SenseLabel(Sense sense) =>
            Label(sense.Gloss) ?? BestAlternative(sense.Definition, analysisFirst, d => Truncate(d?.GetPlainText(), TextSnippetBudget));


        // The combination of code + name is the standard label for a semantic domain
        string SemanticDomainLabel(SemanticDomain domain) =>
            Label(domain.Name) is { } name ? $"{domain.Code} {name}" : domain.Code;

        string? Label(MultiString multiString) => BestAlternative(multiString.Values, analysisFirst, v => v);
    }

    private static string? CustomFieldLabel(CustomFieldDefinition field) => NullIfEmpty(field.Label) ?? NullIfEmpty(field.Name);

    /// <summary>The name of an object that a person knows it by, in the first writing system that has one.</summary>
    public static string? PlainName(object? obj, WritingSystems writingSystems)
    {
        if (obj is CustomFieldDefinition field) return CustomFieldLabel(field);
        var name = obj switch
        {
            Entry e => EntryQueryHelpers.ComputeHeadwords(e, new Dictionary<MorphTypeKind, MorphType>()),
            PartOfSpeech p => p.Name,
            SemanticDomain d => d.Name,
            Publication p => p.Name,
            ComplexFormType t => t.Name,
            _ => null
        };
        var label = name is null ? null : BestAlternative(name.Values, BuildWsOrder(obj is Entry ? writingSystems.Vernacular.Concat(writingSystems.Analysis) : writingSystems.Analysis.Concat(writingSystems.Vernacular)), v => v);
        return obj is SemanticDomain { Code: var code } ? $"{code} {label}".Trim() : label;
    }

    // A projected load paired with its deleted-id recovery — the two always go together for a label load, so a
    // deleted object can still be named. (LoadNamed recovers internally.)
    private static async Task<Dictionary<Guid, T>> LoadWithRecovery<T>(ICrdtDbContext db,
        HashSet<Guid> ids,
        Func<ICrdtDbContext, HashSet<Guid>, Task<Dictionary<Guid, T>>> load)
        where T : class, IObjectWithId
    {
        var loaded = await load(db, ids);
        await RecoverDeleted(db, ids, loaded);
        return loaded;
    }

    // Objects the resolver labels only by name (possibilities like parts of speech, plus writing systems,
    // custom views and plugins). Recovers deleted ids like the per-type loads, so a removed item can still be named.
    private static async Task<Dictionary<Guid, T>> LoadNamed<T>(ICrdtDbContext db, HashSet<Guid> ids, Expression<Func<T, T>> project)
        where T : class, IObjectWithId
    {
        if (ids.Count == 0) return [];
        var loaded = await db.Set<T>().Where(o => ids.Contains(o.Id)).Select(project).ToListAsyncLinqToDB();
        var result = loaded.ToDictionary(o => o.Id);
        await RecoverDeleted(db, ids, result);
        return result;
    }

    // Bulk loads snapshots for things not available in the projected tables (because they're deleted),
    // but that we still want to give a name to.
    internal static async Task RecoverDeleted<T>(ICrdtDbContext db, HashSet<Guid> ids, Dictionary<Guid, T> loaded)
        where T : class, IObjectWithId
    {
        var missingIds = ids.Where(id => !loaded.ContainsKey(id)).ToHashSet();
        if (missingIds.Count == 0) return;

        var snapshots = await (
            from row in
                from commit in db.Commits
                from s in db.Snapshots.InnerJoin(s => s.CommitId == commit.Id)
                where missingIds.Contains(s.EntityId)
                select new
                {
                    s,
                    // Same keys as Harmony's Commit.DefaultOrderDescending; must stay in sync (a window's
                    // Over() can't take that IQueryable extension, so the ordering is spelled out here).
                    rn = Sql.Ext.RowNumber().Over()
                    .PartitionBy(s.EntityId)
                    .OrderByDesc(commit.HybridDateTime.DateTime)
                    .ThenByDesc(commit.HybridDateTime.Counter)
                    .ThenByDesc(commit.Id).ToValue()
                }
            where row.rn == 1
            select row.s
        ).ToArrayAsyncLinqToDB();

        foreach (var snapshot in snapshots)
        {
            if (snapshot.Entity.DbObject is T entity) loaded[snapshot.EntityId] = entity;
        }
    }

    // Per-type projected loads: only the columns the resolver uses for labeling

    private static async Task<Dictionary<Guid, Entry>> LoadEntries(ICrdtDbContext db, HashSet<Guid> ids)
    {
        if (ids.Count == 0) return [];
        var loaded = await db.Set<Entry>().Where(e => ids.Contains(e.Id))
            .Select(e => new Entry
            {
                Id = e.Id,
                CitationForm = e.CitationForm,
                LexemeForm = e.LexemeForm,
                MorphType = e.MorphType,
                HomographNumber = e.HomographNumber,
            })
            .ToListAsyncLinqToDB();
        return loaded.ToDictionary(e => e.Id);
    }

    private static async Task<Dictionary<Guid, Sense>> LoadSenses(ICrdtDbContext db, HashSet<Guid> ids)
    {
        if (ids.Count == 0) return [];
        var loaded = await db.Set<Sense>().Where(s => ids.Contains(s.Id))
            .Select(s => new Sense { Id = s.Id, EntryId = s.EntryId, Gloss = s.Gloss, Definition = s.Definition })
            .ToListAsyncLinqToDB();
        return loaded.ToDictionary(s => s.Id);
    }

    private static async Task<Dictionary<Guid, List<Sense>>> LoadSensesByEntry(ICrdtDbContext db, HashSet<Guid> entryIds)
    {
        if (entryIds.Count == 0) return [];
        var loaded = await db.Set<Sense>().Where(s => entryIds.Contains(s.EntryId))
            .Select(s => new Sense { Id = s.Id, EntryId = s.EntryId, ParentSenseId = s.ParentSenseId, Order = s.Order, Gloss = s.Gloss, Definition = s.Definition })
            .ToListAsyncLinqToDB();
        return loaded
            .GroupBy(s => s.EntryId)
            .ToDictionary(g => g.Key, g => g.OrderBy(s => s.Order).ThenBy(s => s.Id).ToList());
    }

    private static async Task<HashSet<Guid>> LoadEntriesWithPhoto(ICrdtDbContext db, HashSet<Guid> entryIds)
    {
        if (entryIds.Count == 0) return [];
        var loaded = await db.Set<Sense>().Where(s => entryIds.Contains(s.EntryId)).Select(s => new { s.EntryId, s.Pictures }).ToListAsyncLinqToDB();
        return [.. loaded.Where(s => s.Pictures.Count > 0).Select(s => s.EntryId)];
    }

    private static async Task<Dictionary<Guid, ExampleSentence>> LoadExamples(ICrdtDbContext db, HashSet<Guid> ids)
    {
        if (ids.Count == 0) return [];
        var loaded = await db.Set<ExampleSentence>().Where(e => ids.Contains(e.Id))
            .Select(e => new ExampleSentence { Id = e.Id, SenseId = e.SenseId, Sentence = e.Sentence })
            .ToListAsyncLinqToDB();
        return loaded.ToDictionary(e => e.Id);
    }

    private static async Task<Dictionary<Guid, ComplexFormComponent>> LoadComponents(ICrdtDbContext db, HashSet<Guid> ids)
    {
        if (ids.Count == 0) return [];
        var loaded = await db.Set<ComplexFormComponent>().Where(c => ids.Contains(c.Id))
            .Select(c => new ComplexFormComponent
            {
                Id = c.Id,
                ComplexFormEntryId = c.ComplexFormEntryId,
                ComponentEntryId = c.ComponentEntryId,
            })
            .ToListAsyncLinqToDB();
        return loaded.ToDictionary(c => c.Id);
    }

    private static async Task<Dictionary<Guid, Variant>> LoadVariants(ICrdtDbContext db, HashSet<Guid> ids)
    {
        if (ids.Count == 0) return [];
        var loaded = await db.Set<Variant>().Where(v => ids.Contains(v.Id))
            .Select(v => new Variant { Id = v.Id, VariantEntryId = v.VariantEntryId, MainEntryId = v.MainEntryId })
            .ToListAsyncLinqToDB();
        return loaded.ToDictionary(v => v.Id);
    }

    private static async Task<Dictionary<Guid, SemanticDomain>> LoadSemanticDomains(ICrdtDbContext db, HashSet<Guid> ids)
    {
        if (ids.Count == 0) return [];
        var loaded = await db.Set<SemanticDomain>().Where(d => ids.Contains(d.Id))
            .Select(d => new SemanticDomain { Id = d.Id, Code = d.Code, Name = d.Name })
            .ToListAsyncLinqToDB();
        return loaded.ToDictionary(d => d.Id);
    }

    private static async Task<Dictionary<Guid, UserComment>> LoadUserComments(ICrdtDbContext db, HashSet<Guid> ids)
    {
        if (ids.Count == 0) return [];
        var loaded = await db.Set<UserComment>().Where(c => ids.Contains(c.Id))
            .Select(c => new UserComment { Id = c.Id, CommentThreadId = c.CommentThreadId, Text = c.Text })
            .ToListAsyncLinqToDB();
        return loaded.ToDictionary(c => c.Id);
    }

    // Only the thread's subject (what it's attached to) is used to label the thread; not its comments.
    private static async Task<Dictionary<Guid, CommentThread>> LoadCommentThreads(ICrdtDbContext db, HashSet<Guid> ids)
    {
        if (ids.Count == 0) return [];
        var loaded = await db.Set<CommentThread>().Where(t => ids.Contains(t.Id))
            .Select(t => new CommentThread { Id = t.Id, SubjectId = t.SubjectId, SubjectType = t.SubjectType })
            .ToListAsyncLinqToDB();
        return loaded.ToDictionary(t => t.Id);
    }

    // Rank each writing system by the project's configured display order (GetWritingSystems already sorts by
    // Order), so a label shows the alternative the editor lists first. A WsId shared by a vernacular and an
    // analysis system keeps its first rank; cross-type interleaving doesn't really matter since a field holds one type.
    private static Dictionary<WritingSystemId, int> BuildWsOrder(IEnumerable<WritingSystem> writingSystems)
    {
        var rank = new Dictionary<WritingSystemId, int>();
        foreach (var ws in writingSystems)
            rank.TryAdd(ws.WsId, rank.Count);
        return rank;
    }

    /// iterates alternatives in WS-order rather than just WS's just in case there's only data for a "missing" WS
    /// <returns>the best (based on WS order) non-empty alternative or null</returns>
    private static string? BestAlternative<T>(
        IEnumerable<KeyValuePair<WritingSystemId, T>> alternatives,
        IReadOnlyDictionary<WritingSystemId, int> wsOrder,
        Func<T, string?> render)
    {
        foreach (var kvp in alternatives
            .Where(kvp => !kvp.Key.IsAudio)
            .OrderBy(kvp => wsOrder.GetValueOrDefault(kvp.Key, int.MaxValue))
            .ThenBy(kvp => kvp.Key.Code))
        {
            var text = render(kvp.Value)?.Trim();
            if (!string.IsNullOrEmpty(text)) return text;
        }
        return null;
    }

    // A plain (non-multi-string) display name, degraded to null when blank so it matches the null-when-empty
    // convention the MultiString labels use (the frontend renders a placeholder rather than an empty subject).
    private static string? NullIfEmpty(string? name) => string.IsNullOrWhiteSpace(name) ? null : name;

    // Max grapheme clusters shown in an example-sentence snippet before it's truncated.
    // Small on purpose: it acts as a name/summary for the entity.
    // Truncation should arguably be handled in CSS. We'll see.
    internal const int TextSnippetBudget = 20;

    private static readonly Regex WhitespaceRun = new(@"\s+", RegexOptions.Compiled);

    internal static string? ExampleSnippet(RichMultiString sentence,
        IReadOnlyDictionary<WritingSystemId, int>? wsOrder = null)
    {
        return BestAlternative(sentence, wsOrder ?? ImmutableDictionary<WritingSystemId, int>.Empty,
            richString => Truncate(richString?.GetPlainText(), TextSnippetBudget));
    }

    private static string? CommentSnippet(string? text) => Truncate(text, TextSnippetBudget);

    // Truncate to at most `budget` grapheme clusters (never splitting a surrogate pair or combining mark),
    // appending an ellipsis when text is dropped. For space-separated scripts, back off to the last space in the
    // kept window so a word isn't cut mid-way; scripts without spaces (Thai, CJK, …) get a clean grapheme cut.
    // Works in logical order — visual placement of the ellipsis for RTL text is the renderer's job.
    private static string Truncate(string? text, int budget)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var collapsed = WhitespaceRun.Replace(text, " ").Trim();
        var clusterStarts = new List<int>();
        var enumerator = StringInfo.GetTextElementEnumerator(collapsed);
        while (enumerator.MoveNext()) clusterStarts.Add(enumerator.ElementIndex);
        if (clusterStarts.Count <= budget) return collapsed;

        var window = collapsed[..clusterStarts[budget]];
        var lastSpace = window.LastIndexOf(' ');
        // Only honour a space past the halfway point, so a long leading token can't collapse the snippet to almost nothing.
        if (lastSpace > window.Length / 2) window = window[..lastSpace];
        return window.TrimEnd() + "…";
    }
}
