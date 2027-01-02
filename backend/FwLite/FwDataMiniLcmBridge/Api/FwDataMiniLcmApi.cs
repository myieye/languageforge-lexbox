using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using FluentValidation;
using FwDataMiniLcmBridge.Api.UpdateProxy;
using FwDataMiniLcmBridge.Collation;
using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Media;
using Gridify;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Culture;
using MiniLcm.Exceptions;
using MiniLcm.Filtering;
using MiniLcm.Media;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using MiniLcm.Validators;
using SIL.LCModel;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Core.WritingSystems;
using SIL.LCModel.DomainServices;
using SIL.WritingSystems;
using CollectionExtensions = SIL.Extensions.CollectionExtensions;

namespace FwDataMiniLcmBridge.Api;

public partial class FwDataMiniLcmApi(
    Lazy<LcmCache> cacheLazy,
    bool onCloseSave,
    ILogger<FwDataMiniLcmApi> logger,
    FwDataProject project,
    IMediaAdapter mediaAdapter,
    IOptions<FwDataBridgeConfig> config,
    Action? onDispose = null) : IMiniLcmApi, IMiniLcmSaveApi, IRemembersMerges
{
    /// <summary>All windows of a project share its cache</summary>
    private static readonly ConditionalWeakTable<LcmCache, ConcurrentDictionary<Guid, Guid>> MergesSinceOpened = [];
    private Action? _onDispose = onDispose;
    private FwDataBridgeConfig Config => config.Value;
    public const string AudioVisualFolder = "AudioVisual";
    public const string PicturesFolder = "Pictures";
    private readonly Lazy<LfLcmUi?> _lcmUi = new(() => cacheLazy.Value.ServiceLocator.GetInstance<ILcmUI>() as LfLcmUi);
    public LcmCache Cache
    {
        get
        {
            var cache = cacheLazy.Value;
            // Guard against use-after-dispose (e.g. "Open in FieldWorks" closed the cache mid-request).
            if (cache.IsDisposed) throw Closed();
            LfLcmUi? lcmUi;
            try
            {
                lcmUi = _lcmUi.Value;
            }
            catch (Exception) // it's being closed right now
            {
                throw Closed();
            }
            if (lcmUi?.LoadError is { } error) throw error;
            return cache;

            ObjectDisposedException Closed() => new(nameof(LcmCache),
                $"FwData project '{Project.FileName}' was closed during this request (likely opened in FieldWorks or evicted from cache).");
        }
    }
    private bool HasLoadError => !cacheLazy.Value.IsDisposed && _lcmUi.Value?.LoadError is not null;
    public FwDataProject Project { get; } = project;
    public Guid ProjectId => Cache.LangProject.Guid;
    private string LinkedFilesFolder => mediaAdapter.LinkedFilesFolder(Cache);

    private IWritingSystemContainer WritingSystemContainer => Cache.ServiceLocator.WritingSystems;
    internal ILexEntryRepository EntriesRepository => Cache.ServiceLocator.GetInstance<ILexEntryRepository>();
    internal ILexSenseRepository SenseRepository => Cache.ServiceLocator.GetInstance<ILexSenseRepository>();
    private ILexExampleSentenceRepository ExampleSentenceRepository => Cache.ServiceLocator.GetInstance<ILexExampleSentenceRepository>();
    private ICmPictureRepository PictureRepository => Cache.ServiceLocator.GetInstance<ICmPictureRepository>();
    private ILexEntryFactory LexEntryFactory => Cache.ServiceLocator.GetInstance<ILexEntryFactory>();
    private ILexSenseFactory LexSenseFactory => Cache.ServiceLocator.GetInstance<ILexSenseFactory>();
    private ILexExampleSentenceFactory LexExampleSentenceFactory => Cache.ServiceLocator.GetInstance<ILexExampleSentenceFactory>();
    private ICmPictureFactory LcmPictureFactory => Cache.ServiceLocator.GetInstance<ICmPictureFactory>();
    private IMoFormRepository FormRepository => Cache.ServiceLocator.GetInstance<IMoFormRepository>();
    private IMoMorphTypeRepository MorphTypeRepository => Cache.ServiceLocator.GetInstance<IMoMorphTypeRepository>();
    private IPartOfSpeechRepository PartOfSpeechRepository => Cache.ServiceLocator.GetInstance<IPartOfSpeechRepository>();
    private IReversalIndexEntryRepository ReversalIndexEntryRepository => Cache.ServiceLocator.GetInstance<IReversalIndexEntryRepository>();
    private ILexEntryTypeRepository LexEntryTypeRepository => Cache.ServiceLocator.GetInstance<ILexEntryTypeRepository>();
    private ICmSemanticDomainRepository SemanticDomainRepository => Cache.ServiceLocator.GetInstance<ICmSemanticDomainRepository>();
    private ICmTranslationFactory CmTranslationFactory => Cache.ServiceLocator.GetInstance<ICmTranslationFactory>();
    private ICmPossibilityRepository CmPossibilityRepository => Cache.ServiceLocator.GetInstance<ICmPossibilityRepository>();
    private ICmPossibilityList ComplexFormTypes => Cache.LangProject.LexDbOA.ComplexEntryTypesOA;
    internal IEnumerable<ILexEntryType> ComplexFormTypesFlattened => ComplexFormTypes.PossibilitiesOS.Cast<ILexEntryType>().Flatten();

    private ICmPossibilityList VariantTypes => Cache.LangProject.LexDbOA.VariantEntryTypesOA;
    internal IEnumerable<ILexEntryType> VariantTypesFlattened => VariantTypes.PossibilitiesOS.Cast<ILexEntryType>().Flatten();
    private ICmPossibilityList Publications => Cache.LangProject.LexDbOA.PublicationTypesOA;

    public void Dispose()
    {
        try
        {
            // Save would only repeat the load error
            if (onCloseSave && cacheLazy is { IsValueCreated: true, Value.IsDisposed: false } && !HasLoadError)
            {
                Save();
            }
        }
        finally
        {
            Interlocked.Exchange(ref _onDispose, null)?.Invoke();
        }
    }

    public void Save()
    {
        logger.LogInformation("Saving FW data file {Name}", Project.Name);
        // Cache throws when the project was only read in part, and that must never be saved
        (cacheLazy.Value.IsDisposed ? cacheLazy.Value : Cache).Save();
    }

    /// <summary>From now on, only <see cref="Save"/> writes the project, until it's loaded again</summary>
    public void StopAutoSave() => Cache.ServiceLocator.GetInstance<IUndoStackManager>().StopSaveTimer();

    /// <summary>
    /// liblcm only loads what is asked for. This throws if any of the lexicon, or a link to it from a text, can't be read, before a sync has changed something.
    /// </summary>
    public void ReadWholeLexicon()
    {
        int[] classes =
        [
            LangProjectTags.kClassId,
            LexDbTags.kClassId,
            LexEntryTags.kClassId,
            LexEntryRefTags.kClassId,
            LexEtymologyTags.kClassId,
            LexPronunciationTags.kClassId,
            LexSenseTags.kClassId,
            LexExampleSentenceTags.kClassId,
            LexReferenceTags.kClassId,
            MoFormTags.kClassId,
            MoMorphSynAnalysisTags.kClassId,
            CmTranslationTags.kClassId,
            CmPictureTags.kClassId,
            CmFileTags.kClassId,
            CmPossibilityListTags.kClassId,
            CmPossibilityTags.kClassId,
            ReversalIndexEntryTags.kClassId,
            // Deleting or merging a sense changes the words in texts that link to it
            WfiAnalysisTags.kClassId,
            WfiMorphBundleTags.kClassId,
        ];
        var objects = Cache.ServiceLocator.GetInstance<ICmObjectRepository>();
        foreach (var classId in classes)
        foreach (var _ in objects.AllInstances(classId)) { }
    }

    public int EntryCount => EntriesRepository.Count;

    internal WritingSystemId GetWritingSystemId(int ws)
    {
        return Cache.GetWritingSystemId(ws);
    }

    internal int GetWritingSystemHandle(WritingSystemId ws, WritingSystemType? type = null)
    {
        return Cache.GetWritingSystemHandle(ws, type);
    }

    public Task<WritingSystems> GetWritingSystems()
    {
        var writingSystems = Cache.Read(() => new WritingSystems
        {
            Vernacular = Current(Cache.LangProject.CurVernWss, WritingSystemType.Vernacular),
            Analysis = Current(Cache.LangProject.CurAnalysisWss, WritingSystemType.Analysis),
        });
        // Not used and not implemented in CRDT (also not done in GetWritingSystem())
        // CompleteExemplars(writingSystems);
        return Task.FromResult(writingSystems);

        // Leaving out one that liblcm couldn't load would make it look removed, and a sync would remove it
        WritingSystem[] Current(string codes, WritingSystemType type) =>
            SplitCodes(codes).Select((code, index) => FromLcmWritingSystem(LoadedWritingSystem(code), type, index)).ToArray();
    }

    /// <summary>
    /// The codes of all writing systems of the project, also of those that are hidden in FieldWorks.
    /// Throws if one couldn't be loaded, because its text is then missing from everything we read.
    /// </summary>
    public string[] GetAllWritingSystemCodes()
    {
        var project = Cache.LangProject;
        return [.. SplitCodes($"{project.CurVernWss} {project.CurAnalysisWss} {project.VernWss} {project.AnalysisWss}")
            .Distinct().Select(code => LoadedWritingSystem(code).Id)];
    }

    /// <summary>
    /// Whether the project folder has settings for exactly this code, also when no list has it. FieldWorks then uses the code as it is,
    /// even an old one that it would shorten when making it, e.g. en-Latn.
    /// </summary>
    public bool HasSettingsForWritingSystem(string code) =>
        Cache.ServiceLocator.WritingSystemManager.TryGet(code, out var ws) && ws.Id == code;

    private static string[] SplitCodes(string codes) => codes.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private CoreWritingSystemDefinition LoadedWritingSystem(string code) =>
        Cache.ServiceLocator.WritingSystemManager.TryGet(code, out var ws) ? ws : throw new MissingWritingSystemException(code);

    private WritingSystem FromLcmWritingSystem(CoreWritingSystemDefinition ws, WritingSystemType type, int index = default)
    {
        var (icuCollationRules, systemCollationLocale) = WritingSystemCollationExtractor.Extract(ws);
        return new WritingSystem
        {
            Id = Guid.Empty,
            // todo: Order probably shouldn't be relied on in fwdata, because it's implicit,
            // so it probably shouldn't be used or set at all
            Order = index,
            Type = type,
            //todo determine current and create a property for that.
            WsId = ws.Id,
            // Both can be empty in FLEx, but we require them
            Name = string.IsNullOrEmpty(ws.LanguageName) ? ws.Id : ws.LanguageName,
            Abbreviation = string.IsNullOrEmpty(ws.Abbreviation) ? ws.Id : ws.Abbreviation,
            Font = ws.DefaultFontName,
            Exemplars = ws.CharacterSets.FirstOrDefault(s => s.Type == "index")?.Characters.ToArray() ?? [],
            IcuCollationRules = icuCollationRules,
            SystemCollationLocale = systemCollationLocale,
        };
    }

    public Task<WritingSystem?> GetWritingSystem(WritingSystemId id, WritingSystemType type)
    {
        var lcmWs = Cache.TryGetCoreWritingSystem(id, type);
        if (lcmWs is null) return Task.FromResult<WritingSystem?>(null);
        var ws = FromLcmWritingSystem(lcmWs, type);
        return Task.FromResult<WritingSystem?>(ws);
    }

    internal void CompleteExemplars(WritingSystems writingSystems)
    {
        var wsExemplars = writingSystems.Vernacular.Concat(writingSystems.Analysis)
            .DistinctBy(ws => ws.WsId)
            .ToDictionary(ws => ws, ws => ws.Exemplars.Select(s => s[0]).ToHashSet());
        var wsExemplarsByHandle = wsExemplars.ToFrozenDictionary(kv => GetWritingSystemHandle(kv.Key.WsId), kv => kv.Value);

        foreach (var entry in EntriesRepository.AllInstances())
        {
            if (entry.CitationForm is not null)
                LcmHelpers.ContributeExemplars(entry.CitationForm, wsExemplarsByHandle);
            if (entry.LexemeFormOA is { Form: not null })
                LcmHelpers.ContributeExemplars(entry.LexemeFormOA.Form, wsExemplarsByHandle);
        }

        foreach (var ws in wsExemplars.Keys)
        {
            ws.Exemplars = [.. wsExemplars[ws].Order().Select(s => s.ToString())];
        }
    }

    public async Task<WritingSystem> CreateWritingSystem(WritingSystem writingSystem, BetweenPosition<WritingSystemId?>? between = null)
    {
        var type = writingSystem.Type;
        // One that is only hidden in FieldWorks is shown again. The sync doesn't ask for that if FieldWorks hid it since the last one
        var exitingWs = type == WritingSystemType.Analysis ? WritingSystemContainer.CurrentAnalysisWritingSystems : WritingSystemContainer.CurrentVernacularWritingSystems;
        if (exitingWs.Any(ws => ws.Id == writingSystem.WsId))
        {
            throw new DuplicateObjectException($"Writing system '{writingSystem.WsId.Code}' already exists");
        }
        CoreWritingSystemDefinition? ws = null;
        await Cache.DoUsingNewOrCurrentUOW("Create Writing System",
            "Remove writing system",
            async () =>
            {
                // Asking the manager isn't enough: it also finds definitions that are left over in the project folder
                var isNew = !WritingSystemContainer.VernacularWritingSystems.Concat(WritingSystemContainer.AnalysisWritingSystems)
                    .Any(existing => existing.Id == writingSystem.WsId);
                if (isNew && FindTextFor(writingSystem) is { } text)
                {
                    // Exactly what FieldWorks does for "Add Audio": https://github.com/sillsdev/FieldWorks/blob/develop/Src/FwCoreDlgs/FwWritingSystemSetupModel.cs
                    ws = new CoreWritingSystemDefinition(text) { IsVoice = true };
                    Cache.ServiceLocator.WritingSystemManager.Replace(ws);
                }
                else
                {
                    Cache.ServiceLocator.WritingSystemManager.GetOrSet(writingSystem.WsId.Code, out ws);
                }
                // One FieldWorks already has (in the other list, or hidden) keeps its details
                if (isNew) ws.Abbreviation = writingSystem.Abbreviation;
                // FieldWorks only knows the names of registered languages, not of private-use ones.
                if (isNew && writingSystem.HasName()) ws.Language = new LanguageSubtag(ws.Language, writingSystem.Name);
                // A user deleted it in FieldWorks, and FwLite may be the only one that still has its sorting rules
                if (isNew && !writingSystem.IsAudio && (WritingSystemCollationExtractor.OfDeleted(ws, Project.ProjectFolder) ?? WritingSystemCollationExtractor.ToCollation(writingSystem)) is { } collation)
                    ws.DefaultCollation = collation;
                // writingSystem.Font is intentionally not applied: we want to default to liblcm's per-language default.
                // If FwLite ever lets users pick fonts, revisit this and UpdateWritingSystemProxy.Font (which already applies changes)
                switch (type)
                {
                    case WritingSystemType.Analysis:
                        Cache.ServiceLocator.WritingSystems.AddToCurrentAnalysisWritingSystems(ws);
                        break;
                    case WritingSystemType.Vernacular:
                        Cache.ServiceLocator.WritingSystems.AddToCurrentVernacularWritingSystems(ws);
                        break;
                    default:
                        throw new ArgumentOutOfRangeException(nameof(type), type, null);
                }

                if (between is not null && (between.Previous is not null || between.Next is not null))
                    await MoveWritingSystem(writingSystem.WsId, type, between);
            });
        if (ws is null) throw new InvalidOperationException("Writing system not found");
        var index = type switch
        {
            WritingSystemType.Analysis => WritingSystemContainer.CurrentAnalysisWritingSystems.Count,
            WritingSystemType.Vernacular => WritingSystemContainer.CurrentVernacularWritingSystems.Count,
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
        } - 1;
        return FromLcmWritingSystem(ws, type, index);
    }

    /// <summary>The text that an audio writing system is for, among those in use</summary>
    private CoreWritingSystemDefinition? FindTextFor(WritingSystem writingSystem)
    {
        if (!writingSystem.IsAudio) return null;
        var current = writingSystem.Type == WritingSystemType.Analysis
            ? WritingSystemContainer.CurrentAnalysisWritingSystems
            : WritingSystemContainer.CurrentVernacularWritingSystems;
        return AudioWritingSystems.FindTextFor(writingSystem.WsId, current, ws => ws.Id);
    }

    public async Task<WritingSystem> UpdateWritingSystem(WritingSystemId id, WritingSystemType type, UpdateObjectInput<WritingSystem> update)
    {
        if (!Cache.ServiceLocator.WritingSystemManager.TryGet(id.Code, out var lcmWritingSystem))
        {
            throw new InvalidOperationException($"Writing system '{id.Code}' not found");
        }
        await Cache.DoUsingNewOrCurrentUOW("Update WritingSystem",
            "Revert WritingSystem",
            () =>
            {
                var updateProxy = new UpdateWritingSystemProxy(lcmWritingSystem)
                {
                    Id = Guid.Empty,
                    Type = type,
                };
                update.Apply(updateProxy);
                return ValueTask.CompletedTask;
            });
        return await GetWritingSystem(id, type) ?? throw new NullReferenceException($"unable to find writing system with id {id}");
    }

    public async Task<WritingSystem> UpdateWritingSystem(WritingSystem before,
        WritingSystem after,
        IMiniLcmApi? api)
    {
        await Cache.DoUsingNewOrCurrentUOW("Update WritingSystem",
            "Revert WritingSystem",
            async () =>
            {
                await WritingSystemSync.Sync(before, after, api ?? this);
            });
        return await GetWritingSystem(after.WsId, after.Type) ?? throw new NullReferenceException($"unable to find {after.Type} writing system with id {after.WsId}");
    }

    public async Task MoveWritingSystem(WritingSystemId id, WritingSystemType type, BetweenPosition<WritingSystemId?> between)
    {
        var wsToUpdate = GetNonDefaultLexWritingSystem(id, type);
        if (wsToUpdate is null) throw new NullReferenceException($"unable to find writing system with id {id}");
        var previousWs = between.Previous is null ? null : GetNonDefaultLexWritingSystem(between.Previous.Value, type);
        var nextWs = between.Next is null ? null : GetNonDefaultLexWritingSystem(between.Next.Value, type);
        if (nextWs is null && previousWs is null) throw new NullReferenceException($"unable to find writing system with id {between.Previous} or {between.Next}");
        await Cache.DoUsingNewOrCurrentUOW("Move WritingSystem",
            "Revert Move WritingSystem",
            () =>
            {
                var exitingWs = type == WritingSystemType.Analysis
                    ? WritingSystemContainer.AnalysisWritingSystems
                    : WritingSystemContainer.VernacularWritingSystems;
                var currentExistingWs = type == WritingSystemType.Analysis
                    ? WritingSystemContainer.CurrentAnalysisWritingSystems
                    : WritingSystemContainer.CurrentVernacularWritingSystems;
                MoveWs(wsToUpdate, previousWs, nextWs, exitingWs);
                MoveWs(wsToUpdate, previousWs, nextWs, currentExistingWs);

                void MoveWs(CoreWritingSystemDefinition ws,
                    CoreWritingSystemDefinition? previous,
                    CoreWritingSystemDefinition? next,
                    ICollection<CoreWritingSystemDefinition> list)
                {
                    var index = -1;
                    if (previous is not null)
                    {
                        index = CollectionExtensions.IndexOf(list, previous);
                        if (index >= 0) index++;
                    }

                    if (index < 0 && next is not null)
                    {
                        index = CollectionExtensions.IndexOf(list, next);
                    }

                    if (index < 0)
                        throw new InvalidOperationException("unable to find writing system with id " + between.Previous + " or " + between.Next);

                    // Taking it out of its old place shifts everything after it
                    var oldIndex = CollectionExtensions.IndexOf(list, ws);
                    if (oldIndex >= 0 && oldIndex < index) index--;

                    LcmHelpers.AddOrMoveInList(list, index, ws);
                }

                return ValueTask.CompletedTask;
            });
    }

    private CoreWritingSystemDefinition? GetNonDefaultLexWritingSystem(WritingSystemId id, WritingSystemType type)
    {
        if (id == default) throw new ArgumentException("Cannot use default writing system ID", nameof(id));
        return Cache.TryGetCoreWritingSystem(id, type);
    }

    /// <summary>All at once: these lists are small, and an item that is deleted in between can't be read</summary>
    private IAsyncEnumerable<T> ReadList<T>(Func<IEnumerable<T>> read) => Cache.Read(() => read().ToArray()).ToAsyncEnumerable();

    public IAsyncEnumerable<PartOfSpeech> GetPartsOfSpeech()
    {
        return ReadList(() => Cache.LangProject.AllPartsOfSpeech
            .OrderBy(p => p.Name.BestAnalysisAlternative.Text)
            .Select(FromLcmPartOfSpeech));
    }

    public Task<PartOfSpeech?> GetPartOfSpeech(Guid id)
    {
        return Task.FromResult(
            PartOfSpeechRepository
            .TryGetObject(id, out var partOfSpeech)
            ? FromLcmPartOfSpeech(partOfSpeech) : null);
    }

    public Task<PartOfSpeech> CreatePartOfSpeech(PartOfSpeech partOfSpeech)
    {
        IPartOfSpeech? lcmPartOfSpeech = null;
        if (partOfSpeech.Id == default) partOfSpeech.Id = Guid.NewGuid();
        Cache.DoUsingNewOrCurrentUOW("Create Part of Speech",
            "Remove part of speech",
            () =>
            {
                lcmPartOfSpeech = Cache.ServiceLocator.GetInstance<IPartOfSpeechFactory>()
                    .Create(partOfSpeech.Id, Cache.LangProject.PartsOfSpeechOA);
                UpdateLcmMultiString(lcmPartOfSpeech.Name, partOfSpeech.Name);
                // FieldWorks shows a part of speech by its abbreviation, and *** without one
                UpdateLcmMultiString(lcmPartOfSpeech.Abbreviation, partOfSpeech.Name);
                // FieldWorks recognizes its catalog's items by this, and would add this one again with the same guid
                if (PartOfSpeechCatalog.GetSourceId(partOfSpeech.Id) is { } sourceId)
                    lcmPartOfSpeech.CatalogSourceId = sourceId;
            });
        return Task.FromResult(FromLcmPartOfSpeech(
            lcmPartOfSpeech ?? throw new InvalidOperationException("Part of speech was not created")));
    }

    public Task<PartOfSpeech> UpdatePartOfSpeech(Guid id, UpdateObjectInput<PartOfSpeech> update)
    {
        var lcmPartOfSpeech = PartOfSpeechRepository.GetObject(id);
        Cache.DoUsingNewOrCurrentUOW("Update Part of Speech",
            "Revert Part of Speech",
            () =>
            {
                var updateProxy = new UpdatePartOfSpeechProxy(lcmPartOfSpeech, this);
                update.Apply(updateProxy);
            });
        return Task.FromResult(FromLcmPartOfSpeech(lcmPartOfSpeech));
    }

    public async Task<PartOfSpeech> UpdatePartOfSpeech(PartOfSpeech before, PartOfSpeech after, IMiniLcmApi? api = null)
    {
        await PartOfSpeechSync.Sync(before, after, api ?? this);
        return await GetPartOfSpeech(after.Id) ?? throw new NullReferenceException($"unable to find part of speech with id {after.Id}");
    }

    public Task DeletePartOfSpeech(Guid id)
    {
        if (!PartOfSpeechRepository.TryGetObject(id, out var lcmPartOfSpeech)) return Task.CompletedTask;
        Cache.DoUsingNewOrCurrentUOW("Delete Part of Speech",
            "Revert delete",
            () =>
            {
                PromoteSubPossibilities(lcmPartOfSpeech);
                lcmPartOfSpeech.Delete();
            });
        return Task.CompletedTask;
    }

    /// <summary>
    /// LCM's Delete() also deletes a possibility's sub-possibilities, but MiniLcm models possibilities as a flat list,
    /// so deleting one must not delete the others. Move them up into the possibility's place, in order.
    /// </summary>
    private static void PromoteSubPossibilities(ICmPossibility possibility)
    {
        var subPossibilities = possibility.SubPossibilitiesOS.ToArray();
        if (subPossibilities.Length == 0) return;
        var siblings = possibility.Owner switch
        {
            ICmPossibility parent => parent.SubPossibilitiesOS,
            ICmPossibilityList list => list.PossibilitiesOS,
            _ => throw new InvalidOperationException($"Unexpected owner of possibility {possibility.Guid}: {possibility.Owner?.ClassName}")
        };
        var index = possibility.IndexInOwner;
        for (var i = 0; i < subPossibilities.Length; i++)
        {
            siblings.Insert(index + 1 + i, subPossibilities[i]);
        }
    }

    public async Task<Publication> CreatePublication(Publication pub)
    {
        if (pub.Id == default) pub.Id = Guid.NewGuid();
        ICmPossibility? lcmPublication = null;
        Cache.DoUsingNewOrCurrentNonUndoableUOW(() =>
            {
                lcmPublication = Cache.ServiceLocator.GetInstance<ICmPossibilityFactory>().Create(pub.Id, Cache.LangProject.LexDbOA.PublicationTypesOA);
                UpdateLcmMultiString(lcmPublication.Name, pub.Name);
            }
        );
        return await Task.FromResult(FromLcmPossibility(
            lcmPublication ?? throw new InvalidOperationException("Failed to create publication")));
    }

    private Publication FromLcmPossibility(ICmPossibility lcmPossibility)
    {
        var possibility = new Publication
        {
            Id = lcmPossibility.Guid,
            Name = FromLcmMultiString(lcmPossibility.Name),
            IsMain = lcmPossibility.IsProtected
        };

        return possibility;
    }

    // The Main Dictionary is the publication FieldWorks protects from deletion (IsProtected). LibLCM treats anything
    // other than exactly one protected publication as an error; we mirror that for >1 but tolerate 0 so a project
    // without a Main Dictionary can still create entries (it just won't auto-add one).
    private ICmPossibility? FindMainPublication()
    {
        var protectedPublications = Publications.PossibilitiesOS.Where(pub => pub.IsProtected).ToArray();
        if (protectedPublications.Length > 1)
            throw new InvalidOperationException(
                $"Expected at most one protected (main) publication but found {protectedPublications.Length}.");
        return protectedPublications.FirstOrDefault();
    }

    public Task<Publication> UpdatePublication(Guid id, UpdateObjectInput<Publication> update)
    {
        var lcmPublication = GetLcmPublication(id);
        if (lcmPublication is null) throw new InvalidOperationException("Tried to update a non-existent publication");
        Cache.DoUsingNewOrCurrentUOW("Update publication",
            "Revert publication",
            () =>
            {
                var updateProxy = new UpdatePublicationProxy(lcmPublication, this);
                update.Apply(updateProxy);
            });
        return Task.FromResult(FromLcmPossibility(lcmPublication));
    }

    public async Task<Publication> UpdatePublication(Publication before, Publication after, IMiniLcmApi? api = null)
    {
        await PublicationSync.Sync(before, after, api ?? this);
        return await GetPublication(after.Id) ?? throw new NullReferenceException($"Unable to find publication with id {after.Id}");
    }

    public Task DeletePublication(Guid id)
    {
        var lcmPublication = GetLcmPublication(id);
        if (lcmPublication is null) return Task.CompletedTask;
        Cache.DoUsingNewOrCurrentNonUndoableUOW(() =>
            {
                lcmPublication.Delete();
            }
        );
        return Task.CompletedTask;
    }

    internal SemanticDomain FromLcmSemanticDomain(ICmSemanticDomain semanticDomain)
    {
        var result = SemanticDomainReference(semanticDomain);
        result.Description = FromLcmMultiString(semanticDomain.Description);
        return result;
    }

    /// <summary>What a sense holds, see <see cref="SemanticDomain.ToReference"/></summary>
    private SemanticDomain SemanticDomainReference(ICmSemanticDomain semanticDomain)
    {
        return new SemanticDomain
        {
            Id = semanticDomain.Guid,
            Name = FromLcmMultiString(semanticDomain.Name),
            Abbreviation = FromLcmMultiString(semanticDomain.Abbreviation),
            Code = LcmHelpers.GetSemanticDomainCode(semanticDomain),
            OcmCodes = semanticDomain.OcmCodes,
            LouwNidaCodes = semanticDomain.LouwNidaCodes,
            Predefined = CanonicalGuidsSemanticDomain.CanonicalSemDomGuids.Contains(semanticDomain.Guid),
        };
    }

    public IAsyncEnumerable<SemanticDomain> GetSemanticDomains()
    {
        return ReadList(() => SemanticDomainRepository
            .AllInstances()
            .OrderBy(LcmHelpers.GetSemanticDomainCode)
            .Select(FromLcmSemanticDomain));
    }

    public Task<SemanticDomain?> GetSemanticDomain(Guid id)
    {
        var semDom = GetLcmSemanticDomain(id);
        return Task.FromResult(semDom is null ? null : FromLcmSemanticDomain(semDom));
    }

    public async Task<SemanticDomain> CreateSemanticDomain(SemanticDomain semanticDomain)
    {
        if (semanticDomain.Id == Guid.Empty) semanticDomain.Id = Guid.NewGuid();
        Cache.DoUsingNewOrCurrentUOW("Create Semantic Domain",
            "Remove semantic domain",
            () =>
            {
                var lcmSemanticDomain = Cache.ServiceLocator.GetInstance<ICmSemanticDomainFactory>()
                    .Create(semanticDomain.Id, Cache.LangProject.SemanticDomainListOA);
                UpdateLcmMultiString(lcmSemanticDomain.Name, semanticDomain.Name);
                UpdateLcmMultiString(lcmSemanticDomain.Abbreviation, semanticDomain.Abbreviation);
                UpdateLcmMultiString(lcmSemanticDomain.Description, semanticDomain.Description);
                lcmSemanticDomain.OcmCodes = semanticDomain.OcmCodes;
                lcmSemanticDomain.LouwNidaCodes = semanticDomain.LouwNidaCodes;
            });
        return await GetSemanticDomain(semanticDomain.Id) ?? throw new InvalidOperationException("Semantic domain was not created");
    }

    public Task<SemanticDomain> UpdateSemanticDomain(Guid id, UpdateObjectInput<SemanticDomain> update)
    {
        var lcmSemanticDomain = SemanticDomainRepository.GetObject(id);
        Cache.DoUsingNewOrCurrentUOW("Update Semantic Domain",
            "Revert Semantic Domain",
            () =>
            {
                var updateProxy = new UpdateSemanticDomainProxy(lcmSemanticDomain, this);
                update.Apply(updateProxy);
            });
        return Task.FromResult(FromLcmSemanticDomain(lcmSemanticDomain));
    }

    public async Task<SemanticDomain> UpdateSemanticDomain(SemanticDomain before, SemanticDomain after, IMiniLcmApi? api = null)
    {
        await SemanticDomainSync.Sync(before, after, api ?? this);
        return await GetSemanticDomain(after.Id) ?? throw new NullReferenceException($"unable to find semantic domain with id {after.Id}");
    }

    public Task DeleteSemanticDomain(Guid id)
    {
        if (!SemanticDomainRepository.TryGetObject(id, out var semanticDomain)) return Task.CompletedTask;
        Cache.DoUsingNewOrCurrentUOW("Delete Semantic Domain",
            "Revert delete",
            () =>
            {
                PromoteSubPossibilities(semanticDomain);
                semanticDomain.Delete();
            });
        return Task.CompletedTask;
    }

    internal ICmSemanticDomain? GetLcmSemanticDomain(Guid semanticDomainId)
    {
        SemanticDomainRepository.TryGetObject(semanticDomainId, out var semanticDomain);
        return semanticDomain;
    }

    public IAsyncEnumerable<ComplexFormType> GetComplexFormTypes()
    {
        return ReadList(() => ComplexFormTypesFlattened.Select(ToComplexFormType));
    }

    public Task<ComplexFormType?> GetComplexFormType(Guid id)
    {
        var lexEntryType = ComplexFormTypesFlattened.SingleOrDefault(c => c.Guid == id);
        if (lexEntryType is null) return Task.FromResult<ComplexFormType?>(null);
        return Task.FromResult<ComplexFormType?>(ToComplexFormType(lexEntryType));
    }

    private ComplexFormType ToComplexFormType(ILexEntryType t)
    {
        return new ComplexFormType() { Id = t.Guid, Name = FromLcmMultiString(t.Name) };
    }

    public Task<ComplexFormType> CreateComplexFormType(ComplexFormType complexFormType)
    {
        if (complexFormType.Id == default) complexFormType.Id = Guid.NewGuid();
        Cache.DoUsingNewOrCurrentUOW("Create complex form type",
            "Remove complex form type",
            () =>
            {
                var lexComplexFormType = Cache.ServiceLocator
                    .GetInstance<ILexEntryTypeFactory>()
                    .Create(complexFormType.Id);
                ComplexFormTypes.PossibilitiesOS.Add(lexComplexFormType);
                UpdateLcmMultiString(lexComplexFormType.Name, complexFormType.Name);
            });
        return Task.FromResult(ToComplexFormType(ComplexFormTypesFlattened.Single(c => c.Guid == complexFormType.Id)));
    }

    public Task<ComplexFormType> UpdateComplexFormType(Guid id, UpdateObjectInput<ComplexFormType> update)
    {
        var type = ComplexFormTypesFlattened.SingleOrDefault(c => c.Guid == id);
        if (type is null) throw new NullReferenceException($"unable to find complex form type with id {id}");
        Cache.DoUsingNewOrCurrentUOW("Update Complex Form Type",
            "Revert Complex Form Type",
            () =>
            {
                var updateProxy = new UpdateComplexFormTypeProxy(type, this);
                update.Apply(updateProxy);
            });
        return Task.FromResult(ToComplexFormType(type));
    }

    public async Task<ComplexFormType> UpdateComplexFormType(ComplexFormType before, ComplexFormType after, IMiniLcmApi? api = null)
    {
        await ComplexFormTypeSync.Sync(before, after, api ?? this);
        return ToComplexFormType(ComplexFormTypesFlattened.Single(c => c.Guid == after.Id));
    }

    public async Task DeleteComplexFormType(Guid id)
    {
        var type = ComplexFormTypesFlattened.SingleOrDefault(c => c.Guid == id);
        if (type is null) return;
        await Cache.DoUsingNewOrCurrentUOW("Delete Complex Form Type",
            "Revert delete",
            () =>
            {
                PromoteSubPossibilities(type);
                type.Delete();
                return ValueTask.CompletedTask;
            });
    }

    public IAsyncEnumerable<MorphType> GetMorphTypes()
    {
        return ReadList(() => MorphTypeRepository
            .AllInstances()
            .Select(FromLcmMorphType));
    }

    public Task<MorphType?> GetMorphType(Guid id)
    {
        MorphTypeRepository.TryGetObject(id, out var lcmMorphType);
        if (lcmMorphType is null) return Task.FromResult<MorphType?>(null);
        return Task.FromResult<MorphType?>(FromLcmMorphType(lcmMorphType));
    }

    public Task<MorphType?> GetMorphType(MorphTypeKind kind)
    {
        var guid = LcmHelpers.ToLcmMorphTypeId(kind);
        if (guid is null) return Task.FromResult<MorphType?>(null);
        MorphTypeRepository.TryGetObject(guid.Value, out var lcmMorphType);
        if (lcmMorphType is null) return Task.FromResult<MorphType?>(null);
        return Task.FromResult<MorphType?>(FromLcmMorphType(lcmMorphType));
    }

    public Task<Dictionary<MorphTypeKind, int>> CountEntriesByMorphType()
    {
        //the morph type FromLexEntry reads an entry with
        var counts = Cache.Read(() => EntriesRepository.AllInstances()
            .GroupBy(e => LcmHelpers.FromLcmMorphType(e.PrimaryMorphType))
            .ToDictionary(g => g.Key, g => g.Count()));
        return Task.FromResult(counts);
    }

    internal MorphType FromLcmMorphType(IMoMorphType morphType)
    {
        return new MorphType
        {
            Id = morphType.Guid,
            Kind = LcmHelpers.FromLcmMorphType(morphType),
            Name = FromLcmMultiString(morphType.Name),
            Abbreviation = FromLcmMultiString(morphType.Abbreviation),
            Description = FromLcmMultiString(morphType.Description),
            Prefix = morphType.Prefix,
            Postfix = morphType.Postfix,
            SecondaryOrder = morphType.SecondaryOrder,
        };
    }

    public Task<MorphType> CreateMorphType(MorphType morphType)
    {
        throw new NotSupportedException("Morph types cannot be created in fwdata; they are predefined");
    }

    public Task<MorphType> UpdateMorphType(Guid id, UpdateObjectInput<MorphType> update)
    {
        var lcmMorphType = MorphTypeRepository.GetObject(id);
        if (lcmMorphType is null) throw new NullReferenceException($"unable to find morph type with id {id}");
        Cache.DoUsingNewOrCurrentUOW("Update Morph Type",
            "Revert Morph Type",
            () =>
            {
                var updateProxy = new UpdateMorphTypeProxy(lcmMorphType, this);
                update.Apply(updateProxy);
            });
        return Task.FromResult(FromLcmMorphType(lcmMorphType));
    }

    public async Task<MorphType> UpdateMorphType(MorphType before, MorphType after, IMiniLcmApi? api = null)
    {
        await MorphTypeSync.Sync(before, after, api ?? this);
        return await GetMorphType(after.Id) ?? throw new NullReferenceException("unable to find morph type with id " + after.Id);
    }

    public IAsyncEnumerable<VariantType> GetVariantTypes()
    {
        return ReadList(() => VariantTypesFlattened.Select(ToVariantType));
    }

    public Task<VariantType?> GetVariantType(Guid id)
    {
        return Task.FromResult(FindVariantType(id) is { } type ? ToVariantType(type) : null);
    }

    private ILexEntryType? FindVariantType(Guid id) => VariantTypesFlattened.FirstOrDefault(t => t.Guid == id);

    private VariantType ToVariantType(ILexEntryType t)
    {
        return new VariantType { Id = t.Guid, Name = FromLcmMultiString(t.Name) };
    }

    public Task<VariantType> CreateVariantType(VariantType variantType)
    {
        if (variantType.Id == default) variantType.Id = Guid.NewGuid();
        if (FindVariantType(variantType.Id) is { } existing) return Task.FromResult(ToVariantType(existing));
        var lexVariantType = null as ILexEntryType;
        Cache.DoUsingNewOrCurrentUOW("Create variant type",
            "Remove variant type",
            () =>
            {
                lexVariantType = Cache.ServiceLocator
                    .GetInstance<ILexEntryTypeFactory>()
                    .Create(variantType.Id);
                VariantTypes.PossibilitiesOS.Add(lexVariantType);
                UpdateLcmMultiString(lexVariantType.Name, variantType.Name);
            });
        return Task.FromResult(ToVariantType(lexVariantType!));
    }

    public Task<VariantType> UpdateVariantType(Guid id, UpdateObjectInput<VariantType> update)
    {
        var type = FindVariantType(id) ?? throw NotFoundException.ForType<VariantType>(id);
        Cache.DoUsingNewOrCurrentUOW("Update Variant Type",
            "Revert Variant Type",
            () =>
            {
                var updateProxy = new UpdateVariantTypeProxy(type, this);
                update.Apply(updateProxy);
            });
        return Task.FromResult(ToVariantType(type));
    }

    public async Task<VariantType> UpdateVariantType(VariantType before, VariantType after, IMiniLcmApi? api = null)
    {
        await VariantTypeSync.Sync(before, after, api ?? this);
        return ToVariantType(FindVariantType(after.Id) ?? throw NotFoundException.ForType<VariantType>(after.Id));
    }

    public Task DeleteVariantType(Guid id)
    {
        var type = FindVariantType(id);
        if (type is null) return Task.CompletedTask;
        if (type.IsProtected)
        {
            // The next sync brings it back in the CRDT
            logger.LogWarning("Not deleting variant type {Id}, because FieldWorks protects it", id);
            return Task.CompletedTask;
        }
        Cache.DoUsingNewOrCurrentUOW("Delete Variant Type",
            "Revert delete",
            () =>
            {
                // Deleting would take the sub-types with it, and take them off every link
                var siblings = type.Owner is ICmPossibility parent ? parent.SubPossibilitiesOS : VariantTypes.PossibilitiesOS;
                var index = siblings.IndexOf(type);
                foreach (var subType in type.SubPossibilitiesOS.ToArray()) siblings.Insert(++index, subType);
                type.Delete();
            });
        return Task.CompletedTask;
    }

    public IAsyncEnumerable<Publication> GetPublications()
    {
        return ReadList(() => Publications.PossibilitiesOS
            .Select(FromLcmPossibility));
    }
    public Task<Publication?> GetPublication(Guid id)
    {
        var publication = GetLcmPublication(id);
        return Task.FromResult(publication is null ? null : FromLcmPossibility(publication));
    }

    internal ICmPossibility? GetLcmPublication(Guid id)
    {
        return Publications.PossibilitiesOS.FirstOrDefault(p => p.Guid == id);
    }

    private PartOfSpeech FromLcmPartOfSpeech(IPartOfSpeech lcmPos)
    {
        return new PartOfSpeech
        {
            Id = lcmPos.Guid,
            Name = FromLcmMultiString(lcmPos.Name),
            // TODO: Abreviation = FromLcmMultiString(partOfSpeech.Abreviation),
            Predefined = CanonicalGuidsPartOfSpeech.CanonicalPosGuids.Contains(lcmPos.Guid),
        };
    }

    public IAsyncEnumerable<ReversalEntry> GetReversalEntries(WritingSystemId? writingSystem = null)
    {
        return ReadList(() => ReadReversalEntries(writingSystem).Entries);
    }

    /// <param name="UnreadIds">
    /// Entries of an index that can't be read, for example because its writing system isn't valid. They exist, so a sync must not delete them.
    /// </param>
    public record ReversalEntriesResult(ReversalEntry[] Entries, Guid[] UnreadIds);

    public ReversalEntriesResult ReadReversalEntries(WritingSystemId? writingSystem = null)
    {
        List<ReversalEntry> entries = [];
        List<Guid> unreadIds = [];
        // LibLCM allows two indexes with the same writing system, so don't stop at the first one
        foreach (var index in Cache.LangProject.LexDbOA.ReversalIndexesOC)
        {
            // compared as text, because the code of an index can be missing or invalid
            if (writingSystem is not null && !string.Equals(index.WritingSystem, writingSystem.Value.Code, StringComparison.OrdinalIgnoreCase)) continue;
            var lcmEntries = index.EntriesOC.SelectMany(WithSubentries).ToArray();
            try
            {
                entries.AddRange(lcmEntries.Select(FromLcmReversalEntry).ToArray());
            }
            catch (Exception e)
            {
                logger.LogError(e, "Skipped the reversal index {IndexId} with {Count} entries, because it can't be read", index.Guid, lcmEntries.Length);
                unreadIds.AddRange(lcmEntries.Select(entry => entry.Guid));
            }
        }
        return new([.. entries], [.. unreadIds]);

        static IEnumerable<IReversalIndexEntry> WithSubentries(IReversalIndexEntry entry)
        {
            return entry.SubentriesOS.SelectMany(WithSubentries).Prepend(entry);
        }
    }

    /// <summary>Only for the sync, when it creates a deleted sense again</summary>
    /// <param name="senseIds">All senses in order, to know where the added ones go</param>
    public void AddReversalLinks(Guid reversalEntryId, IReadOnlyList<Guid> senseIds, IReadOnlyCollection<Guid> added)
    {
        Cache.DoUsingNewOrCurrentUOW("Add Reversal Links",
            "Remove reversal links",
            () =>
            {
                var links = ReversalIndexEntryRepository.GetObject(reversalEntryId).SensesRS;
                foreach (var (i, senseId) in senseIds.Index().Where(s => added.Contains(s.Item)))
                {
                    var previous = i == 0 ? -1 : links.IndexOf(SenseRepository.GetObject(senseIds[i - 1]));
                    links.Insert(previous + 1, SenseRepository.GetObject(senseId));
                }
            });
    }

    public Task<ReversalEntry?> GetReversalEntry(Guid id)
    {
        return Task.FromResult(ReversalIndexEntryRepository.TryGetObject(id, out var entry)
            ? FromLcmReversalEntry(entry)
            : null);
    }

    public IAsyncEnumerable<ReversalEntry> GetReversalEntriesForSense(Guid senseId)
    {
        if (!SenseRepository.TryGetObject(senseId, out var sense)) return AsyncEnumerable.Empty<ReversalEntry>();
        return ReadList(() => sense.ReferringReversalIndexEntries
            .Distinct()
            .Select(FromLcmReversalEntry));
    }

    public Task<ReversalIndex[]> GetReversalIndexes()
    {
        return Task.FromResult(Cache.Read(() => Cache.LangProject.LexDbOA.ReversalIndexesOC
            .Where(HasValidWritingSystem)
            .GroupBy(index => new WritingSystemId(index.WritingSystem), index => index.EntriesOC.Sum(CountWithSubentries))
            .Select(counts => new ReversalIndex(counts.Key, counts.Sum()))
            .Where(index => index.EntryCount > 0)
            .OrderBy(index => index.WritingSystem.Code, StringComparer.Ordinal)
            .ToArray()));

        static int CountWithSubentries(IReversalIndexEntry entry) => 1 + entry.SubentriesOS.Sum(CountWithSubentries);

        static bool HasValidWritingSystem(IReversalIndex index)
        {
            try
            {
                _ = new WritingSystemId(index.WritingSystem);
                return true;
            }
            catch (Exception e) when (e is ArgumentException)
            {
                return false;
            }
        }
    }

    public Task<Guid[]> FindReversalEntries(WritingSystemId writingSystem, string? query = null, bool matchDiacritics = false)
    {
        var nodes = Cache.Read(() => ReadReversalEntries(writingSystem)).Entries.Select(e => new ReversalIndexReader.Node(e.Id, e.ParentId, e.Form)).ToArray();
        // 0 if the project no longer has the writing system
        var wsHandle = Cache.WritingSystemFactory.GetWsFromStr(writingSystem.Code);
        var comparer = wsHandle == 0 ? StringComparer.CurrentCulture : GetHeadwordComparer(wsHandle);
        return Task.FromResult(ReversalIndexReader.Find(nodes, writingSystem, comparer, query, matchDiacritics));
    }

    public Task<ReversalIndexRow[]> GetReversalIndexRows(WritingSystemId writingSystem, IReadOnlyCollection<Guid> ids) =>
        Task.FromResult(Cache.Read(() => ReadReversalIndexRows(writingSystem, ids)));

    private ReversalIndexRow[] ReadReversalIndexRows(WritingSystemId writingSystem, IReadOnlyCollection<Guid> ids)
    {
        var lcmEntries = new List<IReversalIndexEntry>();
        foreach (var id in ids)
        {
            if (ReversalIndexEntryRepository.TryGetObject(id, out var entry)
                && string.Equals(entry.ReversalIndex.WritingSystem, writingSystem.Code, StringComparison.OrdinalIgnoreCase)) AddWithSubentries(entry);
        }
        var words = lcmEntries.SelectMany(e => e.SensesRS).Distinct().ToDictionary(s => s.Guid, s => new ReversalWord
        {
            EntryId = s.Entry.Guid,
            SenseId = s.Guid,
            LexemeForm = FromLcmMultiString(s.Entry.LexemeFormOA?.Form),
            CitationForm = FromLcmMultiString(s.Entry.CitationForm),
            MorphType = LcmHelpers.FromLcmMorphType(s.Entry.PrimaryMorphType),
            HomographNumber = s.Entry.HomographNumber,
            Gloss = FromLcmMultiString(s.Gloss),
            Definition = FromLcmMultiString(s.Definition),
        });
        return ReversalIndexReader.ToRows(ids, [.. lcmEntries.Select(FromLcmReversalEntry)], words, writingSystem);

        void AddWithSubentries(IReversalIndexEntry entry)
        {
            lcmEntries.Add(entry);
            foreach (var subentry in entry.SubentriesOS) AddWithSubentries(subentry);
        }
    }

    private ReversalEntry FromLcmReversalEntry(IReversalIndexEntry entry)
    {
        return new ReversalEntry
        {
            Id = entry.Guid,
            WritingSystem = entry.ReversalIndex.WritingSystem,
            ParentId = (entry.Owner as IReversalIndexEntry)?.Guid,
            Order = entry.Owner is IReversalIndexEntry ? entry.OwnOrd + 1 : 0,
            Form = FromLcmMultiString(entry.ReversalForm),
            PartOfSpeechId = entry.PartOfSpeechRA?.Guid,
            // merging two senses in FieldWorks can leave the surviving sense in the list twice
            SenseIds = [.. entry.SensesRS.Select(s => s.Guid).Distinct()],
        };
    }

    private Entry FromLexEntry(ILexEntry entry)
    {
        try
        {
            var result = new Entry
            {
                Id = entry.Guid,
                Note = FromLcmMultiString(entry.Comment),
                LexemeForm = FromLcmMultiString(entry.LexemeFormOA?.Form),
                CitationForm = FromLcmMultiString(entry.CitationForm),
                LiteralMeaning = FromLcmMultiString(entry.LiteralMeaning),
                MorphType = LcmHelpers.FromLcmMorphType(entry.PrimaryMorphType), // TODO: Decide what to do about entries with *mixed* morph types
                HomographNumber = entry.HomographNumber,
                Senses = [.. entry.SensesOnce().Select(FromLexSense)],
                ComplexFormTypes = ToComplexFormTypes(entry),
                Components = [.. ToComplexFormComponents(entry)],
                ComplexForms = [
                    ..entry.ComplexFormEntries.Select(complexEntry => ToEntryReference(entry, complexEntry)),
                    ..entry.SensesOnce().SelectMany(sense => sense.ComplexFormEntries
                        .Where(complexEntry => complexEntry != entry)
                        .Select(complexEntry => ToSenseReference(sense, complexEntry)))
                ],
                VariantOf = ToVariantOf(entry),
                Variants = ToVariants(entry),
                // ILexEntry.PublishIn is a virtual property that inverts DoNotPublishInRC against all publications
                PublishIn = entry.PublishIn.Select(FromLcmPossibility).ToList(),
                CustomFields = ReadCustomFields(entry),
            };
            result.SortComplexForms(ComplexFormHeadwordComparer());
            return result;
        }
        catch (Exception e) when (e is not UnreadableFwDataException)
        {
            var headword = entry.LexEntryHeadwordOrUnknown();
            throw new InvalidOperationException($"Failed to map FW entry to MiniLCM entry '{headword}' ({entry.Guid})", e);
        }
    }

    private List<ComplexFormType> ToComplexFormTypes(ILexEntry entry)
    {
        return entry.ComplexFormEntryRefs
            .SelectMany(r => r.ComplexEntryTypesRS, (_, type) => ToComplexFormType(type))
            .DistinctBy(c => c.Id)
            .ToList();
    }
    /// <summary>
    /// Without components that are senses of the complex form itself, like the variants: liblcm refuses to add those, but keeps them when the
    /// sense moves there. The CRDT refuses them too, and a sync would delete what the CRDT doesn't hold.
    /// </summary>
    private IEnumerable<ComplexFormComponent> ToComplexFormComponents(ILexEntry entry)
    {
        return entry.ComplexFormEntryRefs.SelectMany(r => r.ComponentLexemesRS)
            .Where(o => (o as ILexSense)?.Entry != entry)
            .Select(o => o switch
            {
                ILexEntry component => ToEntryReference(component, entry),
                ILexSense s => ToSenseReference(s, entry),
                _ => throw new NotSupportedException($"object type {o.ClassName} not supported")
            }).DistinctBy(c => (c.ComponentEntryId, c.ComplexFormEntryId, c.ComponentSenseId));
    }

    private List<Variant> ToVariantOf(ILexEntry entry)
    {
        return [.. entry.VariantEntryRefs
            .SelectMany(r => r.ComponentLexemesRS)
            .Distinct()
            .Select(target => ToVariant(entry, target))
            .OfType<Variant>()
            .Order(Variant.VariantOfOrder)];
    }

    private List<Variant> ToVariants(ILexEntry entry)
    {
        return [.. entry.SensesOnce().Prepend<ICmObject>(entry)
            .SelectMany(target => VariantBackRefs(target).Select(r => r.OwningEntry).Distinct()
                .Select(variantEntry => ToVariant(variantEntry, target)))
            .OfType<Variant>()
            .Order(Variant.VariantsOrder)];
    }

    internal static IEnumerable<ILexEntryRef> VariantBackRefs(ICmObject target) => target switch
    {
        ILexEntry entry => entry.VariantFormEntryBackRefs,
        ILexSense sense => sense.VariantFormEntryBackRefs,
        _ => []
    };

    private Variant? ToVariant(ILexEntry variantEntry, ICmObject target)
    {
        var mainEntry = target as ILexEntry ?? (target as ILexSense)?.Entry;
        if (mainEntry is null || VariantRefFor(variantEntry, target) is not { } variantRef) return null;
        if (mainEntry == variantEntry || (target == mainEntry && IsReachableThroughEntries(mainEntry, variantEntry))) return null;
        return new Variant
        {
            VariantEntryId = variantEntry.Guid,
            VariantHeadword = variantEntry.LexEntryHeadwordOrUnknown(),
            MainEntryId = mainEntry.Guid,
            MainSenseId = (target as ILexSense)?.Guid,
            MainHeadword = mainEntry.LexEntryHeadwordOrUnknown(),
            Types = [.. variantRef.VariantEntryTypesRS
                // A type from another list isn't one of ours, so a sync must not see it and take it off
                .Where(t => t.OwningList == VariantTypes)
                .DistinctBy(t => t.Guid)
                .Select(t => new VariantTypeRef { Id = t.Guid })],
            HideMinorEntry = variantRef.HideMinorEntry != 0,
            Comment = FromLcmMultiString(variantRef.Summary),
        };
    }

    /// <summary>
    /// liblcm refuses such loops, but a merge can make them. The CRDT can't hold them, and a sync would delete what it doesn't hold,
    /// so links in them aren't read.
    /// </summary>
    private static bool IsReachableThroughEntries(ILexEntry from, ILexEntry to)
    {
        var seen = new HashSet<ILexEntry> { from };
        var toVisit = new Stack<ILexEntry>(seen);
        while (toVisit.TryPop(out var entry))
        {
            foreach (var next in entry.EntryRefsOS.SelectMany(r => r.ComponentLexemesRS).OfType<ILexEntry>())
            {
                if (next == to) return true;
                if (seen.Add(next)) toVisit.Push(next);
            }
        }
        return false;
    }

    /// <summary>
    /// The LexEntryRef that holds the fields of a link. FLEx can have several with the same target: always the same one must be
    /// used, or an edit is never seen and the sync never settles. The first stays the first when another target leaves its ref.
    /// </summary>
    internal static ILexEntryRef? VariantRefFor(ILexEntry variantEntry, ICmObject target)
    {
        return variantEntry.VariantEntryRefs.FirstOrDefault(r => r.ComponentLexemesRS.Contains(target));
    }

    private ComplexFormComponent ToEntryReference(ILexEntry component, ILexEntry complexEntry)
    {
        return new ComplexFormComponent
        {
            ComponentEntryId = component.Guid,
            ComponentHeadword = component.LexEntryHeadwordOrUnknown(),
            ComplexFormEntryId = complexEntry.Guid,
            ComplexFormHeadword = complexEntry.LexEntryHeadwordOrUnknown(),
            Order = Order(component, complexEntry)
        };
    }

    private ComplexFormComponent ToSenseReference(ILexSense componentSense, ILexEntry complexEntry)
    {
        return new ComplexFormComponent
        {
            ComponentEntryId = componentSense.Entry.Guid,
            ComponentSenseId = componentSense.Guid,
            ComponentHeadword = componentSense.Entry.LexEntryHeadwordOrUnknown(),
            ComplexFormEntryId = complexEntry.Guid,
            ComplexFormHeadword = complexEntry.LexEntryHeadwordOrUnknown(),
            Order = Order(componentSense, complexEntry)
        };
    }

    private static int Order(ICmObject component, ILexEntry complexEntry)
    {
        var order = 0;
        foreach (var entryRef in complexEntry.ComplexFormEntryRefs)
        {
            var foundIndex = entryRef.ComponentLexemesRS.IndexOf(component);
            if (foundIndex == -1)
            {
                order += entryRef.ComponentLexemesRS.Count;
            }
            else
            {
                order += foundIndex + 1;
                break;
            }
        }

        return order;
    }

    /// <summary>The parent of every subsense in the project.</summary>
    public Dictionary<Guid, Guid> GetSenseParents()
    {
        return SenseRepository.AllInstances()
            .Where(s => s.Owner is ILexSense)
            .ToDictionary(s => s.Guid, s => s.Owner.Guid);
    }

    private Sense FromLexSense(ILexSense sense)
    {
        var pos = sense.MorphoSyntaxAnalysisRA?.GetPartOfSpeech();
        var s = new Sense
        {
            Id = sense.Guid,
            EntryId = sense.Entry.Guid,
            ParentSenseId = (sense.Owner as ILexSense)?.Guid,
            Gloss = FromLcmMultiString(sense.Gloss),
            Definition = FromLcmMultiString(sense.Definition),
            PartOfSpeech = pos is null ? null : FromLcmPartOfSpeech(pos),
            PartOfSpeechId = pos?.Guid,
            Pictures = [.. sense.PicturesOS.Select(picture => FromLcmPicture(sense.Guid, picture))],
            SemanticDomains = [.. sense.SemanticDomainsRC.Select(SemanticDomainReference)],
            ExampleSentences = [.. sense.ExamplesOS.Select(sentence => FromLexExampleSentence(sense.Guid, sentence))],
            CustomFields = ReadCustomFields(sense)
        };
        return s;
    }

    private ExampleSentence FromLexExampleSentence(Guid senseGuid, ILexExampleSentence sentence)
    {
        return new ExampleSentence
        {
            Id = sentence.Guid,
            SenseId = senseGuid,
            Sentence = FromLcmMultiString(sentence.Example),
            Reference = ToRichString(sentence.Reference),
            Translations = sentence.TranslationsOC.Select(t => new Translation
            {
                Id = t.Guid,
                Text = t.Translation is null ? [] : FromLcmMultiString(t.Translation),
            }).ToList(),
            CustomFields = ReadCustomFields(sentence)
        };
    }

    internal MediaUri MediaUriFromLcmPicture(ICmPicture picture)
    {
        var internalPath = picture.PictureFileRA?.InternalPath;
        if (!string.IsNullOrEmpty(internalPath))
        {
            // the same as AbsoluteInternalPath, but for our folder
            var mediaFilePath = LinkedFilesRelativePathHelper.GetFullPathFromRelativeLFPath(internalPath, LinkedFilesFolder);
            return mediaAdapter.MediaUriFromPath(mediaFilePath, Cache);
        }
        return MediaUri.NotFound;
    }

    private Picture FromLcmPicture(Guid senseGuid, ICmPicture picture)
    {
        return new Picture
        {
            Id = picture.Guid,
            Caption = FromLcmMultiString(picture.Caption),
            MediaUri = MediaUriFromLcmPicture(picture),
            Order = picture.IndexInOwner + 1, // Order property in CRDT indexes from 1
        };
    }

    private MultiString FromLcmMultiString(ITsMultiString? multiString)
    {
        if (multiString is null) return [];
        var result = new MultiString(multiString.StringCount);
        for (var i = 0; i < multiString.StringCount; i++)
        {
            var tsString = multiString.GetStringFromIndex(i, out var ws);
            // Text is null if TsStringUtils.MakeString was called with an empty string. Empty means absent
            // everywhere else in MiniLcm (the json converter drops empties, the validators reject them), so
            // don't surface one here.
            if (string.IsNullOrEmpty(tsString.Text)) continue;
            var wsId = GetWritingSystemId(ws);
            if (!wsId.IsAudio)
            {
                result.Values.Add(wsId, tsString.Text);
            }
            else
            {
                result.Values.Add(wsId, ToMediaUri(tsString.Text));
            }
        }

        return result;
    }

    private RichMultiString FromLcmMultiString(IMultiString multiString)
    {
        var result = new RichMultiString(multiString.StringCount);
        for (var i = 0; i < multiString.StringCount; i++)
        {
            var tsString = multiString.GetStringFromIndex(i, out var ws);

            var richString = ToRichString(tsString);
            if (richString is null) continue;
            var wsId = GetWritingSystemId(ws);
            result.Add(wsId, WithMediaUri(richString, wsId));
        }

        return result;
    }

    private RichString WithMediaUri(RichString richString, WritingSystemId wsId)
    {
        if (wsId.IsAudio && richString.Spans.Count == 1)
        {
            var span = richString.Spans[0];
            richString.Spans[0] = span with { Text = ToMediaUri(span.Text) };
        }
        return richString;
    }

    internal string ToMediaUri(string tsString)
    {
        var audioVisualRoot = Path.Join(LinkedFilesFolder, AudioVisualFolder);
        string fullFilePath;
        if (Path.IsPathRooted(tsString))
        {
            // Normalize-then-classify (ticket 13): a rooted path under AudioVisual is a managed file
            // expressed absolutely — resolve it normally. A genuinely out-of-tree path can't be resolved
            // to a managed media file, so it becomes the not-found sentinel (never crash on read).
            // GetRelativePath is case-insensitive on Windows and separator-aware, so it won't misclassify a
            // managed file (which would turn a real reference into the sentinel = data loss). The path escapes
            // AudioVisual only when the relative result begins with a parent-directory (..) SEGMENT or is rooted
            // (a different drive). Match the segment, not a raw ".." prefix, so a filename that merely starts
            // with ".." (e.g. "..foo.wav") stays resolvable.
            var relative = Path.GetRelativePath(audioVisualRoot, tsString);
            if (relative == ".."
                || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                || relative.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal)
                || Path.IsPathRooted(relative))
                return MediaUri.NotFound.ToString();
            fullFilePath = tsString;
        }
        else
        {
            fullFilePath = Path.Join(audioVisualRoot, tsString);
        }
        return mediaAdapter.MediaUriFromPath(fullFilePath, Cache).ToString();
    }

    /// <summary>Whether there is a path to write for it. The file itself may still be missing.</summary>
    public bool CanResolve(MediaUri mediaUri) => MediaPath(mediaUri) is not null;

    // A file can arrive during a sync. What was left out before that stays unresolved until the next one, or the snapshot would say that FwData has it.
    private readonly HashSet<MediaUri> _unresolvedMedia = [];

    private string? MediaPath(MediaUri mediaUri)
    {
        if (mediaUri == MediaUri.NotFound || _unresolvedMedia.Contains(mediaUri)) return null;
        var path = mediaAdapter.PathFromMediaUri(mediaUri, Cache);
        if (path is null) _unresolvedMedia.Add(mediaUri);
        return path;
    }

    internal string? FromMediaUri(string mediaUriString)
    {
        //path includes `AudioVisual` currently
        var path = MediaPath(new MediaUri(mediaUriString));
        // An unresolvable reference (no Files row / not on disk) is skipped on write, not a crash
        // the entry otherwise syncs and the field heals on a later sync once the binary is resolvable.
        if (path is null) return null;
        return Path.GetRelativePath(Path.Join(LinkedFilesFolder, AudioVisualFolder), path);
    }

    internal RichString? ToRichString(ITsString? tsString)
    {
        /// Same null mapping logic as <see cref="RichStringConverter"/>
        if (tsString is null or { Length: 0 }) return null;
        return RichTextMapping.FromTsString(tsString,
            h =>
            {
                if (h is null) return null;
                return GetWritingSystemId(h.Value);
            });
    }

    public Task<int> CountEntries(string? query = null, FilterQueryOptions? options = null)
    {
        if (options?.HasFilter == true || query?.Length is > 0)
            return Task.FromResult(Cache.Read(() => GetLexEntries(EntrySearchPredicate(query, options), options).Take(options?.CountLimit ?? int.MaxValue).Count()));
        return Task.FromResult(Math.Min(EntriesRepository.Count, options?.CountLimit ?? int.MaxValue));
    }

    public IAsyncEnumerable<Entry> GetEntries(QueryOptions? options = null)
    {
        return GetEntries(null, options);
    }

    public IEnumerable<ILexEntry> GetLexEntries(
        Func<ILexEntry, bool>? predicate, FilterQueryOptions? options = null)
    {
        if (options?.NeedsReview == true) throw new NotSupportedException("Reviews are only supported by CRDT projects");
        var entries = EntriesRepository.AllInstances();

        options ??= FilterQueryOptions.Default;
        if (predicate is not null) entries = entries.Where(predicate);
        if (!string.IsNullOrEmpty(options.Filter?.GridifyFilter))
        {
            EntryFilter.ThrowIfInvalid(options.Filter.GridifyFilter, config.Value.Mapper);
            var query = new GridifyQuery() { Filter = ResolveCustomFields(options.Filter.GridifyFilter) };
            var filter = query.GetFilteringExpression(config.Value.Mapper).Compile();
            entries = entries.Where(filter);
        }

        if (options.Exemplar is not null)
        {
            var ws = GetWritingSystemHandle(options.Exemplar.WritingSystem, WritingSystemType.Vernacular);
            var exemplar = options.Exemplar.Value.Normalize(NormalizationForm.FormD);//LCM data is NFD so the should be as well
            entries = entries.Where(e =>
            {
                var value = (e.CitationForm.get_String(ws).Text ?? e.LexemeFormOA.Form.get_String(ws).Text)?
                    .Trim(LcmHelpers.WhitespaceAndFormattingChars);
                if (value is null || value.Length < exemplar.Length) return false;
                //exemplar is normalized, so we can use StartsWith
                //there may still be cases where value.StartsWith(value[0].ToString()) == false (e.g. "آبراهام")
                //another example is "เพือ" does not start with "เ"
                //but I don't have the data to test that
                return CultureInfo.InvariantCulture.CompareInfo.IsPrefix(value, exemplar, CompareOptions.IgnoreCase);
            });
        }
        return entries;
    }

    public IAsyncEnumerable<Entry> GetEntries(
        Func<ILexEntry, bool>? predicate, QueryOptions? options = null, string? query = null)
    {
        options ??= QueryOptions.Default;
        var entries = Cache.Read(() => options.ApplyPaging(GetFilteredAndSortedEntries(predicate, options, options.Order, query)).ToArray());

        // One at a time, so that an edit doesn't have to wait for all of them. Some may be deleted by then
        return entries.ToAsyncEnumerable()
            .Select(entry => Cache.Read(() => entry.IsValidObject ? FromLexEntry(entry) : null))
            .OfType<Entry>();
    }

    private IEnumerable<ILexEntry> GetFilteredAndSortedEntries(Func<ILexEntry, bool>? predicate, FilterQueryOptions? filterOptions, SortOptions order, string? query)
    {
        var entries = GetLexEntries(predicate, filterOptions);
        var matchDiacritics = filterOptions?.MatchDiacritics ?? false;
        Func<ILexEntry, int>? otherMatchRank = null;
        if (order.Field == SortField.SearchRelevance && !string.IsNullOrEmpty(query))
        {
            var definitionMatch = ExtraFieldsSearchPredicate(query, filterOptions is null ? null : filterOptions with { SearchFields = filterOptions.SearchFields & ExtraSearchFields.Definition });
            otherMatchRank = entry => FormOrGlossMatchRank(entry, query, matchDiacritics)
                ?? (definitionMatch?.Invoke(entry, entry.AllSenses) == true ? StringExtensions.DefinitionMatchRank : StringExtensions.OtherFieldMatchRank);
        }
        return ApplySorting(order, entries, query, matchDiacritics, otherMatchRank);
    }

    private IEnumerable<ILexEntry> ApplySorting(SortOptions order, IEnumerable<ILexEntry> entries, string? query, bool matchDiacritics, Func<ILexEntry, int>? otherMatchRank = null)
    {
        var sortWs = GetWritingSystemHandle(order.WritingSystem, WritingSystemType.Vernacular);
        var headwordComparer = GetHeadwordComparer(sortWs);
        var stemSecondaryOrder = MorphTypeRepository.GetObject(MoMorphTypeTags.kguidMorphStem).SecondaryOrder;
        if (order.Field == SortField.SearchRelevance)
        {
            return entries.ApplyRoughBestMatchOrder(order, sortWs, headwordComparer, stemSecondaryOrder, query, matchDiacritics, otherMatchRank);
        }

        return entries.ApplyHeadwordOrder(order, sortWs, headwordComparer, stemSecondaryOrder);
    }

    /// <summary>
    /// Sorts with the writing system's own collation, like FLEx's RecordSorter, so fwdata and CRDT order match.
    /// FLEx swaps in a system collation when the rules are empty or invalid; we do the same without modifying the project.
    /// https://github.com/sillsdev/FieldWorks/blob/32068b620/Src/Common/Filters/RecordSorter.cs#L2213-L2217
    /// </summary>
    private IComparer<string?> GetHeadwordComparer(int wsHandle)
    {
        var ws = Cache.ServiceLocator.WritingSystemManager.Get(wsHandle);
        IComparer<string> collator;
        try
        {
            var collation = ws.DefaultCollation;
            collator = collation is RulesCollationDefinition rules && (!rules.Validate(out _) || string.IsNullOrEmpty(rules.CollationRules))
                ? new SystemCollationDefinition { LanguageTag = ws.LanguageTag }.Collator
                : collation.Collator;
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Failed to create collator for writing system {WsId}; using culture sort", ws.Id);
            collator = StringComparer.CurrentCulture;
        }

        return Comparer<string?>.Create((x, y) => collator.Compare(x ?? string.Empty, y ?? string.Empty));
    }

    private sealed record CachedHeadwordComparer(CoreWritingSystemDefinition Ws, CollationDefinition? Collation, IComparer<string?> Comparer);
    private CachedHeadwordComparer? _complexFormHeadwordComparer;

    // Cached because every entry read needs it and building a collator is slow
    private IComparer<string?> ComplexFormHeadwordComparer()
    {
        var ws = Cache.LangProject.DefaultVernacularWritingSystem;
        var cached = _complexFormHeadwordComparer;
        if (cached is null || cached.Ws != ws || cached.Collation != ws.DefaultCollation)
            _complexFormHeadwordComparer = cached = new(ws, ws.DefaultCollation, GetHeadwordComparer(ws.Handle));
        return cached.Comparer;
    }

    public IAsyncEnumerable<Entry> SearchEntries(string query, QueryOptions? options = null)
    {
        var entries = GetEntries(EntrySearchPredicate(query, options), options, query);
        return entries;
    }

    private Func<ILexEntry, bool>? EntrySearchPredicate(string? query, FilterQueryOptions? options)
    {
        return SearchPredicate(query, options) is { } matches ? entry => matches(entry, entry.AllSenses) : null;
    }

    /// <summary>Whether an entry matches by its own fields or by the given senses: all it has, or the one of a gloss row.</summary>
    private Func<ILexEntry, IList<ILexSense>, bool>? SearchPredicate(string? query, FilterQueryOptions? options)
    {
        if (string.IsNullOrEmpty(query)) return null;
        var matchDiacritics = options?.MatchDiacritics ?? false;
        var extraMatch = ExtraFieldsSearchPredicate(query, options);
        var extraOnly = options?.SearchFields.HasFlag(ExtraSearchFields.ExcludeCoreMatches) ?? false;
        if (extraMatch is null && extraOnly) return (_, _) => false;
        if (extraMatch is null) return (entry, senses) => CoreSearchMatch(entry, senses, query, matchDiacritics);
        if (options!.SearchFields.HasFlag(ExtraSearchFields.ExcludeCoreMatches))
            return (entry, senses) => extraMatch(entry, senses) && !CoreSearchMatch(entry, senses, query, matchDiacritics);
        return (entry, senses) => CoreSearchMatch(entry, senses, query, matchDiacritics) || extraMatch(entry, senses);
    }

    private static bool CoreSearchMatch(ILexEntry entry, IList<ILexSense> senses, string query, bool matchDiacritics)
    {
        return entry.SearchHeadWord(query, matchDiacritics) || // CitationForm.SearchValue would be redundant
               entry.LexemeFormOA?.Form.SearchValue(entry.Cache, query, matchDiacritics) is true ||
               entry.SearchAllomorphs(query, matchDiacritics) ||
               senses.Any(s => s.Gloss.SearchValue(entry.Cache, query, matchDiacritics));
    }

    // null if neither the word nor a gloss matches, see EntryQueryHelpers.FormOrGlossMatchRank in LcmCrdt
    private static int? FormOrGlossMatchRank(ILexEntry entry, string query, bool matchDiacritics)
    {
        if (entry.SearchHeadWord(query, matchDiacritics) || entry.LexemeFormOA?.Form.SearchValue(entry.Cache, query, matchDiacritics) is true
            || entry.SearchAllomorphs(query, matchDiacritics)) return 0;
        return entry.AllSenses.Min(s => s.Gloss.GlossMatchRank(entry.Cache, query, matchDiacritics));
    }

    // null unless the options ask for extra fields and the query is long enough for them (same rule as LcmCrdt)
    private Func<ILexEntry, IList<ILexSense>, bool>? ExtraFieldsSearchPredicate(string? query, FilterQueryOptions? options)
    {
        var extraFields = options?.SearchFields ?? ExtraSearchFields.None;
        if (extraFields == ExtraSearchFields.None || !SearchQuery.SupportsExtraFields(query)) return null;
        var matchDiacritics = options?.MatchDiacritics ?? false;
        var definition = extraFields.HasFlag(ExtraSearchFields.Definition);
        var examples = extraFields.HasFlag(ExtraSearchFields.Examples);
        var notes = extraFields.HasFlag(ExtraSearchFields.Notes);
        var customFields = extraFields.HasFlag(ExtraSearchFields.CustomFields) ? GetSearchedCustomFields() : null;
        return (entry, senses) => senses.Any(s =>
            (definition && s.Definition.SearchValue(entry.Cache, query!, matchDiacritics)) ||
            (examples && s.ExamplesOS.Any(e =>
                e.Example.SearchValue(entry.Cache, query!, matchDiacritics) ||
                e.TranslationsOC.Any(t => t.Translation.SearchValue(entry.Cache, query!, matchDiacritics)))))
            || (notes && entry.Comment.SearchValue(entry.Cache, query!, matchDiacritics))
            || customFields?.Match(entry, senses, query!, matchDiacritics) == true;
    }

    /// <summary>The headword form and all allomorphs of an entry</summary>
    public MultiString[] GetForms(Guid entryId)
    {
        var entry = EntriesRepository.GetObject(entryId);
        return [.. entry.AlternateFormsOS.Prepend(entry.LexemeFormOA).Where(f => f is not null).Select(f => FromLcmMultiString(f.Form))];
    }

    public Task<Entry?> GetEntry(Guid id)
    {
        return Task.FromResult(Cache.Read(() => EntriesRepository.TryGetObject(id, out var lexEntry) ? FromLexEntry(lexEntry) : null));
    }

    public Task<Entry[]> GetEntriesByIds(IReadOnlyCollection<Guid> ids)
    {
        return Task.FromResult(Cache.Read(() => ids.Distinct()
            .Select(id => EntriesRepository.TryGetObject(id, out var lexEntry) ? FromLexEntry(lexEntry) : null)
            .OfType<Entry>()
            .ToArray()));
    }

    public Task<EntryOutline[]> GetEntryOutlines(int offset, int count)
    {
        return Task.FromResult(Cache.Read(() => EntriesRepository.AllInstances()
            .OrderBy(e => e.Guid)
            .Skip(offset)
            .Take(count)
            .Select(e => new EntryOutline(
                e.Guid,
                FromLcmMultiString(e.LexemeFormOA?.Form),
                FromLcmMultiString(e.CitationForm),
                LcmHelpers.FromLcmMorphType(e.PrimaryMorphType),
                [.. e.SensesOnce().Select(s => new SenseOutline(FromLcmMultiString(s.Gloss), s.MorphoSyntaxAnalysisRA?.GetPartOfSpeech()?.Guid))]))
            .ToArray()));
    }

    public Task<int> GetEntryIndex(Guid entryId, string? query = null, IndexQueryOptions? options = null)
    {
        var predicate = EntrySearchPredicate(query, options);
        var entries = Cache.Read(() => GetFilteredAndSortedEntries(predicate, options, options?.Order ?? SortOptions.Default, query).Select(e => e.Guid).ToArray());

        var rowIndex = 0;
        foreach (var entry in entries)
        {
            if (entry == entryId)
            {
                return Task.FromResult(rowIndex);
            }
            rowIndex++;
        }

        return Task.FromResult(-1);
    }

    public Task<EntryLetter[]> GetEntryLetters(string? query = null, IndexQueryOptions? options = null)
    {
        var order = options?.Order ?? SortOptions.Default;
        if (order.Field != SortField.Headword) return Task.FromResult<EntryLetter[]>([]);
        var sortWs = GetWritingSystemHandle(order.WritingSystem, WritingSystemType.Vernacular);
        var headwords = Cache.Read(() => GetFilteredAndSortedEntries(EntrySearchPredicate(query, options), options, order, query)
            .Select(e => e.LexEntryHeadword(sortWs, applyMorphTokens: false))
            .ToArray());
        return Task.FromResult(LetterFinder.FindLetters(headwords, GetHeadwordComparer(sortWs), order.Ascending));
    }

    public IAsyncEnumerable<GlossRow> GetGlossRows(string? query = null, GlossRowOptions? options = null)
    {
        options ??= GlossRowOptions.Default;
        var rows = SortedGlossRows(query, options).Select(r => r.Row).Skip(options.Offset);
        if (options.Count != QueryOptions.QueryAll) rows = rows.Take(options.Count);
        return rows.ToAsyncEnumerable()
            .Select(r => Cache.Read(() => r.Entry.IsValidObject && r.Sense?.IsValidObject != false ? new GlossRow(FromLexEntry(r.Entry), r.Sense?.Guid) : null))
            .OfType<GlossRow>();
    }

    public Task<GlossRowCount> CountGlossRows(string? query = null, GlossRowOptions? options = null)
    {
        options ??= GlossRowOptions.Default;
        var glossWs = GetWritingSystemHandle(options.WritingSystem, WritingSystemType.Analysis);
        var hasGloss = Cache.Read(() => FilteredSenseRows(query, options).Take(options.CountLimit ?? int.MaxValue)
            .Select(r => GlossOf(r, glossWs) is not null).ToArray());
        return Task.FromResult(new GlossRowCount(hasGloss.Length, hasGloss.Count(has => has)));
    }

    public Task<int> GetGlossRowIndex(Guid entryId, Guid? senseId = null, string? query = null, GlossRowOptions? options = null)
    {
        var index = 0;
        foreach (var (row, _) in SortedGlossRows(query, options ?? GlossRowOptions.Default))
        {
            if (row.Entry.Guid == entryId && (senseId is null || row.Sense?.Guid == senseId)) return Task.FromResult(index);
            index++;
        }

        return Task.FromResult(-1);
    }

    public Task<EntryLetter[]> GetGlossLetters(string? query = null, GlossRowOptions? options = null)
    {
        options ??= GlossRowOptions.Default;
        var glosses = SortedGlossRows(query, options).Select(r => r.Gloss).TakeWhile(gloss => gloss is not null).ToArray();
        var glossWs = GetWritingSystemHandle(options.WritingSystem, WritingSystemType.Analysis);
        return Task.FromResult(LetterFinder.FindLetters(glosses, GetHeadwordComparer(glossWs), ascending: true));
    }

    private IEnumerable<LexSenseRow> FilteredSenseRows(string? query, GlossRowOptions options)
    {
        var rows = GetLexEntries(null, options with { Filter = null })
            .SelectMany(e => e.SensesOnce().DefaultIfEmpty(), (entry, sense) => new LexSenseRow(entry, sense));
        if (SearchPredicate(query, options) is { } searchMatch) rows = rows.Where(row => searchMatch(row.Entry, row.Senses));
        if (string.IsNullOrEmpty(options.Filter?.GridifyFilter)) return rows;

        var mapper = config.Value.SenseRowMapper;
        EntryFilter.ThrowIfInvalid(options.Filter.GridifyFilter, mapper);
        return rows.Where(new GridifyQuery { Filter = ResolveCustomFields(options.Filter.GridifyFilter) }.GetFilteringExpression(mapper).Compile());
    }

    private IEnumerable<(LexSenseRow Row, string? Gloss)> SortedGlossRows(string? query, GlossRowOptions options)
    {
        var glossWs = GetWritingSystemHandle(options.WritingSystem, WritingSystemType.Analysis);
        var headwordWs = GetWritingSystemHandle(options.HeadwordWritingSystem, WritingSystemType.Vernacular);
        var stemSecondaryOrder = MorphTypeRepository.GetObject(MoMorphTypeTags.kguidMorphStem).SecondaryOrder;
        // OrderBy is stable, so an entry's senses with the same gloss stay in their order
        return Cache.Read(() => FilteredSenseRows(query, options)
            .Select(row => (Row: row, Gloss: GlossOf(row, glossWs)))
            .OrderBy(r => r.Gloss is null)
            .ThenBy(r => r.Gloss, GetHeadwordComparer(glossWs))
            .ThenBy(r => r.Row.Entry.LexEntryHeadword(headwordWs, applyMorphTokens: false), GetHeadwordComparer(headwordWs))
            .ThenBy(r => r.Row.Entry.PrimaryMorphType?.SecondaryOrder ?? stemSecondaryOrder)
            .ThenBy(r => r.Row.Entry.HomographNumber)
            .ThenBy(r => r.Row.Entry.Id.Guid)
            .ToArray());
    }

    private static string? GlossOf(LexSenseRow row, int ws)
    {
        var gloss = row.Sense?.Gloss.get_String(ws).Text;
        return string.IsNullOrEmpty(gloss) ? null : gloss;
    }

    public Task<WordLetters[]> GetWordLetters()
    {
        var counter = new LetterCounter();
        return Task.FromResult(Cache.Read(() =>
        {
            foreach (var entry in EntriesRepository.AllInstances())
                counter.AddWord(FromLcmMultiString(entry.LexemeFormOA?.Form), FromLcmMultiString(entry.CitationForm));
            return counter.GetResult();
        }));
    }

    public async Task<Entry> CreateEntry(Entry entry, CreateEntryOptions? options = null)
    {
        options ??= CreateEntryOptions.WithMainPublication;
        entry.Id = entry.Id == default ? Guid.NewGuid() : entry.Id;
        if (options.AutoAddMainPublication)
        {
            var mainPublication = FindMainPublication();
            if (mainPublication is not null && entry.PublishIn.All(pub => pub.Id != mainPublication.Guid))
            {
                entry.PublishIn.Add(FromLcmPossibility(mainPublication));
            }
        }
        try
        {
            Cache.DoUsingNewOrCurrentUOW("Create Entry",
                "Remove entry",
                () =>
                {
                    if (options is { AllowExistingIds: false, LeaveOutExistingParts: false }) ThrowIfInUse(CreatedIds.Of(entry));
                    if (options.LeaveOutExistingParts)
                    {
                        if (EntriesRepository.TryGetObject(entry.Id, out _)) return;
                        entry = WithoutExistingParts(entry);
                        // Subsenses come after their parents
                        foreach (var sense in entry.Senses)
                        {
                            if (sense.ParentSenseId is { } parentId && entry.Senses.Exists(s => s.Id == parentId)) _absentSubsenseParents[sense.Id] = parentId;
                        }
                    }
                    var lexEntry = Cache.CreateEntry(entry.Id, entry.MorphType);
                    UpdateLcmMultiString(lexEntry.LexemeFormOA.Form, entry.LexemeForm);
                    if (entry.MorphType == MorphTypeKind.Circumfix) LcmHelpers.AddCircumfixParts(lexEntry, Cache);
                    UpdateLcmMultiString(lexEntry.CitationForm, entry.CitationForm);
                    UpdateLcmMultiString(lexEntry.LiteralMeaning, entry.LiteralMeaning);
                    UpdateLcmMultiString(lexEntry.Comment, entry.Note);
                    WriteCustomFieldTexts(lexEntry, CustomFieldValues.All(entry.CustomFields));
                    lexEntry.HomographNumber = entry.HomographNumber;
                    EntriesRepository.CorrectHomographNumbers(lexEntry);

                    foreach (var sense in entry.Senses)
                    {
                        CreateSense(lexEntry, sense);
                    }

                    foreach (var complexFormType in entry.ComplexFormTypes)
                    {
                        AddComplexFormType(lexEntry, complexFormType.Id);
                    }

                    if (options.IncludeComplexFormsAndComponents)
                    {
                        foreach (var component in entry.Components)
                        {
                            AddComplexFormComponent(lexEntry, component);
                        }

                        foreach (var complexForm in entry.ComplexForms)
                        {
                            var complexLexEntry = EntriesRepository.GetObject(complexForm.ComplexFormEntryId);
                            AddComplexFormComponent(complexLexEntry, complexForm);
                        }

                        foreach (var variant in entry.VariantOf.Concat(entry.Variants))
                        {
                            AddVariant(variant with
                            {
                                VariantEntryId = variant.VariantEntryId == default ? entry.Id : variant.VariantEntryId,
                                MainEntryId = variant.MainEntryId == default ? entry.Id : variant.MainEntryId
                            });
                        }
                    }
                    // Remove publications not in entry.PublishIn from lexEntry.PublishIn
                    foreach (var lcmPub in Publications.PossibilitiesOS.Where(p => entry.PublishIn.All(ep => ep.Id != p.Guid)))
                    {
                        lexEntry.PublishIn.Remove(lcmPub);
                    }
                });
        }
        catch (Exception e) when (e is not DuplicateObjectException)
        {
            throw new CreateObjectException($"Failed to create entry {entry}", e);
        }

        if (options.OnHomographRenumbered is { } onRenumbered)
        {
            var created = EntriesRepository.GetObject(entry.Id);
            // The first entry only gets its number once there is a second one
            if (created.HomographNumber == 2)
            {
                foreach (var homograph in EntriesRepository.CollectHomographs(created.HomographFormKey, created.PrimaryMorphType))
                {
                    if (homograph.HomographNumber == 1) onRenumbered(homograph.Guid);
                }
            }
        }

        return await GetEntry(entry.Id) ?? throw new InvalidOperationException("Entry was not created");
    }

    /// <summary>liblcm refuses a second object with the same id, and then nothing of the entry is created</summary>
    private Entry WithoutExistingParts(Entry entry)
    {
        entry = entry.Copy();
        var objects = Cache.ServiceLocator.ObjectRepository;
        entry.Senses.RemoveAll(s => objects.IsValidObjectId(s.Id));
        foreach (var sense in entry.Senses)
        {
            sense.ExampleSentences.RemoveAll(e => objects.IsValidObjectId(e.Id));
            foreach (var example in sense.ExampleSentences) example.Translations = [.. example.Translations.Where(t => !objects.IsValidObjectId(t.Id))];
            sense.Pictures.RemoveAll(p => objects.IsValidObjectId(p.Id));
        }
        // Links to a sense that was moved went along with it
        entry.ComplexForms.RemoveAll(c => IsMoved(c.ComponentSenseId));
        entry.Variants.RemoveAll(v => IsMoved(v.MainSenseId));
        return entry;

        bool IsMoved(Guid? senseId) => senseId is not null && entry.Senses.All(s => s.Id != senseId);
    }

    // LCM accepts a reused entry id without complaint. It keeps no trace of deleted objects, so unlike CRDT this only catches live ones.
    // Must be called in the edit that creates the object, or two creates at the same moment both pass.
    private void ThrowIfInUse(IEnumerable<Guid> ids)
    {
        foreach (var id in ids)
        {
            if (Cache.ServiceLocator.ObjectRepository.IsValidObjectId(id)) throw DuplicateObjectException.ForId(id);
        }
    }

    public Task<ComplexFormComponent> CreateComplexFormComponent(ComplexFormComponent complexFormComponent, BetweenPosition<ComplexFormComponent>? position = null)
    {
        Cache.DoUsingNewOrCurrentUOW("Create Complex Form Component",
            "Remove Complex Form Component",
            () =>
            {
                var lexEntry = EntriesRepository.GetObject(complexFormComponent.ComplexFormEntryId);
                AddComplexFormComponent(lexEntry, complexFormComponent, position);
            });
        return Task.FromResult(ToComplexFormComponents(EntriesRepository.GetObject(complexFormComponent.ComplexFormEntryId))
            .Single(c => c.ComponentSenseId == complexFormComponent.ComponentSenseId
                && (c.ComponentSenseId is not null || c.ComponentEntryId == complexFormComponent.ComponentEntryId)));
    }

    public Task MoveComplexFormComponent(ComplexFormComponent component, BetweenPosition<ComplexFormComponent> between)
    {
        if (!EntriesRepository.TryGetObject(component.ComplexFormEntryId, out var lexComplexFormEntry))
            throw new InvalidOperationException("Entry not found");

        var lexComponent = FindSenseOrEntryComponent(component);

        Cache.DoUsingNewOrCurrentUOW("Move Complex Form Component",
            "Move Complex Form Component back",
            () =>
            {
                InsertComplexFormComponent(lexComplexFormEntry, lexComponent, between);
            });
        return Task.CompletedTask;
    }

    private ICmObject FindSenseOrEntryComponent(ComplexFormComponent component)
    {
        return component.ComponentSenseId is not null
            ? SenseRepository.GetObject(component.ComponentSenseId.Value)
            : EntriesRepository.GetObject(component.ComponentEntryId);
    }

    public Task DeleteComplexFormComponent(ComplexFormComponent complexFormComponent)
    {
        //complex form entry has been deleted, so this component relationship is gone already
        if (!EntriesRepository.TryGetObject(complexFormComponent.ComplexFormEntryId, out var lexEntry))
            return Task.CompletedTask;

        Cache.DoUsingNewOrCurrentUOW("Delete Complex Form Component",
            "Add Complex Form Component",
            () =>
            {
                RemoveComplexFormComponent(lexEntry, complexFormComponent);
            });
        return Task.CompletedTask;
    }

    public Task AddComplexFormType(Guid entryId, Guid complexFormTypeId)
    {
        Cache.DoUsingNewOrCurrentUOW("Add Complex Form Type",
            "Remove Complex Form Type",
            () =>
            {
                AddComplexFormType(EntriesRepository.GetObject(entryId), complexFormTypeId);
            });
        return Task.CompletedTask;
    }

    public Task RemoveComplexFormType(Guid entryId, Guid complexFormTypeId)
    {
        if (!EntriesRepository.TryGetObject(entryId, out var lexEntry)) return Task.CompletedTask;
        Cache.DoUsingNewOrCurrentUOW("Remove Complex Form Type",
            "Add Complex Form Type",
            () =>
            {
                RemoveComplexFormType(lexEntry, complexFormTypeId);
            });
        return Task.CompletedTask;
    }

    /// <summary>
    /// must be called as part of an lcm action
    /// </summary>
    internal void AddComplexFormComponent(ILexEntry lexComplexForm, ComplexFormComponent component, BetweenPosition<ComplexFormComponent>? between = null)
    {
        var lexComponent = FindSenseOrEntryComponent(component);
        InsertComplexFormComponent(lexComplexForm, lexComponent, between);
        //match the behavior of Crdt to satisfy tests
        component.Order = Order(lexComponent, lexComplexForm);
    }

    internal void InsertComplexFormComponent(ILexEntry lexComplexForm, ICmObject lexComponent, BetweenPosition<ComplexFormComponent>? between = null)
    {
        // If AddComponent creates the reference, it also adds the first complex form type and turns a root into a stem.
        // For a person's edit that is up to MiniLcmApiComplexFormDefaultsWrapper, and the sync shouldn't do it.
        if (!lexComplexForm.ComplexFormEntryRefs.Any()) AddComplexFormLexEntryRef(lexComplexForm);
        var previousComponentId = between?.Previous?.ComponentSenseId ?? between?.Previous?.ComponentEntryId;
        var nextComponentId = between?.Next?.ComponentSenseId ?? between?.Next?.ComponentEntryId;

        // Prevents adding duplicates (which ComponentLexemesRS.Insert is susceptible to)
        if (lexComplexForm.ComplexFormEntryRefs.FirstOrDefault(r => r.ComponentLexemesRS.Contains(lexComponent)) is { } currentRef)
        {
            if (previousComponentId is null && nextComponentId is null) return;
            ThrowIfFieldWorksRefuses(lexComplexForm, lexComponent);
            MoveComponent(lexComplexForm, currentRef, lexComponent, previousComponentId, nextComponentId);
            return;
        }

        //there could be multiple valid refs, but we have no way of selecting which one to use so just use the first as that's what LCM does
        //we want to prefer the component which has the same guid as the previous or next component, if it exists
        var entryRef = lexComplexForm.ComplexFormEntryRefs
            .FirstOrDefault(entryRef => entryRef.ComponentLexemesRS.Any(o => o.Guid == previousComponentId || o.Guid == nextComponentId))
            ?? lexComplexForm.ComplexFormEntryRefs.FirstOrDefault();
        ThrowIfFieldWorksRefuses(lexComplexForm, lexComponent);
        if (entryRef is null)
        {
            lexComplexForm.AddComponent(lexComponent);
            return;
        }

        var components = entryRef.ComponentLexemesRS;
        if (components.FirstOrDefault(c => c.Guid == previousComponentId) is { } previousComponent)
            components.Insert(components.IndexOf(previousComponent) + 1, lexComponent);
        else if (components.FirstOrDefault(c => c.Guid == nextComponentId) is { } nextComponent)
            components.Insert(components.IndexOf(nextComponent), lexComponent);
        else
            components.Add(lexComponent);
        ShowComplexFormUnder(entryRef, lexComponent);
    }

    /// <summary>
    /// What FLEx does when a user adds a component (EntrySequenceReferenceLauncher.AddNewObjectsToProperty). LexEntry.AddComponent does the same,
    /// but only at the end of the first reference, and it throws when the project has no derivative type.
    /// </summary>
    private static void ShowComplexFormUnder(ILexEntryRef entryRef, ICmObject component)
    {
        // LCM also adds a primary component to ShowComplexFormsIn
        if (entryRef.PrimaryLexemesRS.Count == 0) entryRef.PrimaryLexemesRS.Add(component);
        var isDerivative = entryRef.ComplexEntryTypesRS.Any(t => t.Guid == LexEntryTypeTags.kguidLexTypDerivation);
        if (!isDerivative && !entryRef.ShowComplexFormsInRS.Contains(component)) entryRef.ShowComplexFormsInRS.Add(component);
    }

    /// <summary>
    /// The rule liblcm applies when a component or a variant's main entry is added: it refuses loops, and some loops through
    /// a sense depending on the order the links are added. It also applies when putting back an existing link to reorder it.
    /// </summary>
    internal static bool FieldWorksRefusesLink(ILexEntry owner, ICmObject target)
    {
        var targetEntry = target as ILexEntry ?? ((ILexSense)target).Entry;
        return targetEntry == owner || targetEntry.IsComponent(owner);
    }

    private static void ThrowIfFieldWorksRefuses(ILexEntry owner, ICmObject target)
    {
        if (FieldWorksRefusesLink(owner, target))
            throw RefusedLinkException();
    }

    private static ValidationException RefusedLinkException() =>
        new("FieldWorks refuses this link, because it would create a loop.");

    private bool _skippedRefusedLink;

    /// <summary>
    /// A sync must not fail on a link FieldWorks refuses. Skipping it is enough: the next sync finds it missing here and undoes it in the CRDT.
    /// <see cref="UpdateEntry(Entry, Entry, IMiniLcmApi?)"/> does tell the user.
    /// </summary>
    private bool SkipRefusedLink(ILexEntry owner, ICmObject target)
    {
        if (!FieldWorksRefusesLink(owner, target)) return false;
        logger.LogWarning("Skipped a change of a component or variant link that FieldWorks refuses because of a loop: {OwnerEntryId} to {TargetId}",
            owner.Guid, target.Guid);
        _skippedRefusedLink = true;
        return true;
    }

    /// <summary>
    /// Keeps the component in PrimaryLexemes and ShowComplexFormsIn, which decide where FieldWorks shows the complex form.
    /// LCM takes it out of both when it leaves ComponentLexemes.
    /// </summary>
    private static void MoveComponent(ILexEntry lexComplexForm, ILexEntryRef currentRef, ICmObject component, Guid? previousId, Guid? nextId)
    {
        // We show the components of all references as one list, each at its first place, so the new neighbours can be in another reference
        var previousRef = FirstReferenceWith(previousId);
        var nextRef = FirstReferenceWith(nextId);
        var newRef = previousRef == currentRef || nextRef == currentRef ? currentRef : previousRef ?? nextRef ?? currentRef;
        var components = newRef.ComponentLexemesRS;
        var newIndex = previousRef == newRef ? IndexOf(previousId) + 1
            : nextRef == newRef ? IndexOf(nextId)
            : components.Count;
        var oldIndex = components.IndexOf(component);
        var isPrimary = currentRef.PrimaryLexemesRS.Contains(component);
        var isShown = currentRef.ShowComplexFormsInRS.Contains(component) || newRef.ShowComplexFormsInRS.Contains(component);
        // Inserted before it's removed: LCM leaves the two lists alone while the component is still there
        components.Insert(newIndex, component);
        if (oldIndex >= 0) components.RemoveAt(oldIndex < newIndex ? oldIndex : oldIndex + 1);
        if (newRef == currentRef) return;

        if (isPrimary && !newRef.PrimaryLexemesRS.Contains(component)) newRef.PrimaryLexemesRS.Add(component);
        // LCM also shows the complex form under a component that becomes primary
        var isShownNow = newRef.ShowComplexFormsInRS.Contains(component);
        if (isShown && !isShownNow) newRef.ShowComplexFormsInRS.Add(component);
        if (!isShown && isShownNow) newRef.ShowComplexFormsInRS.Remove(component);
        // Any that is left before the new place would still be the first one
        foreach (var entryRef in lexComplexForm.ComplexFormEntryRefs.Where(r => r != newRef)) RemoveAll(entryRef.ComponentLexemesRS, component);

        ILexEntryRef? FirstReferenceWith(Guid? id) => lexComplexForm.ComplexFormEntryRefs.FirstOrDefault(r => r.ComponentLexemesRS.Any(c => c.Guid == id));
        int IndexOf(Guid? id) => components.IndexOf(components.First(c => c.Guid == id));
    }

    private bool SkipRefusedLink(ComplexFormComponent component) =>
        SkipRefusedLink(EntriesRepository.GetObject(component.ComplexFormEntryId), FindSenseOrEntryComponent(component));

    internal void RemoveComplexFormComponent(ILexEntry lexEntry, ComplexFormComponent component)
    {
        ICmObject lexComponent;
        if (component.ComponentSenseId is not null)
        {
            //sense has been deleted, so this complex form has been deleted already
            if (!SenseRepository.TryGetObject(component.ComponentSenseId.Value, out var sense)) return;
            lexComponent = sense;
        }
        else
        {
            //entry has been deleted, so this complex form has been deleted already
            if (!EntriesRepository.TryGetObject(component.ComponentEntryId, out var entry)) return;
            lexComponent = entry;
        }

        foreach (var entryRef in lexEntry.ComplexFormEntryRefs)
        {
            RemoveAll(entryRef.ComponentLexemesRS, lexComponent);
        }
        //not throwing to match CRDT behavior
    }

    public Task<Variant> CreateVariant(Variant variant)
    {
        Cache.DoUsingNewOrCurrentUOW("Create Variant",
            "Remove Variant",
            () => AddVariant(variant));
        return Task.FromResult(GetVariant(variant));
    }

    private Variant GetVariant(Variant variant)
    {
        return (TryFindVariantEnds(variant, out var variantEntry, out var target) ? ToVariant(variantEntry, target) : null)
            ?? throw NotFoundException.ForType<Variant>(variant.VariantEntryId);
    }

    /// <summary>A sense is enough to find the link: it may have moved to another entry since</summary>
    private bool TryFindVariantEnds(Variant variant, [NotNullWhen(true)] out ILexEntry? variantEntry, [NotNullWhen(true)] out ICmObject? target)
    {
        target = null;
        if (!EntriesRepository.TryGetObject(variant.VariantEntryId, out variantEntry)) return false;
        if (variant.MainSenseId is { } senseId)
            target = SenseRepository.TryGetObject(senseId, out var sense) ? sense : null;
        else
            target = EntriesRepository.TryGetObject(variant.MainEntryId, out var entry) ? entry : null;
        return target is not null;
    }

    /// <summary>
    /// must be called as part of an lcm action
    /// </summary>
    private void AddVariant(Variant variant)
    {
        if (!TryFindVariantEnds(variant, out var variantEntry, out var target))
            throw NotFoundException.ForType<Variant>(variant.VariantEntryId);
        if (VariantRefFor(variantEntry, target) is not null) return;
        ThrowIfFieldWorksRefuses(variantEntry, target);
        // Not MakeVariantOf: it adds the type "Unspecified Variant" when there is none
        var entryRef = EmptyVariantRefFor(variantEntry, variant) ?? CreateVariantRef(variantEntry, variantEntry.EntryRefsOS.Count);
        if (entryRef.HideMinorEntry != 0 != variant.HideMinorEntry) entryRef.HideMinorEntry = variant.HideMinorEntry ? 1 : 0;
        UpdateLcmMultiString(entryRef.Summary, variant.Comment);
        foreach (var typeRef in variant.Types)
        {
            // The type may have been deleted
            if (FindVariantType(typeRef.Id) is { } type && !entryRef.VariantEntryTypesRS.Contains(type)) entryRef.VariantEntryTypesRS.Add(type);
        }
        entryRef.ComponentLexemesRS.Add(target);
    }

    /// <summary>
    /// A ref that lost its main entry, see <see cref="DeleteWithEmptiedVariantRefs"/>. Without this, a restored main entry would leave it beside the new ref.
    /// It must say nothing that the link doesn't say too: Lite doesn't show it, so nobody would notice what it loses.
    /// </summary>
    private ILexEntryRef? EmptyVariantRefFor(ILexEntry variantEntry, Variant variant)
    {
        return variantEntry.VariantEntryRefs
            .Where(r => r.ComponentLexemesRS.Count == 0
                && r.HideMinorEntry != 0 == variant.HideMinorEntry
                && r.VariantEntryTypesRS.All(t => variant.Types.Any(v => v.Id == t.Guid))
                && FromLcmMultiString(r.Summary).All(c => variant.Comment.TryGetValue(c.Key, out var comment) && comment.Equals(c.Value)))
            .MaxBy(r => r.VariantEntryTypesRS.Count + r.Summary.StringCount);
    }

    private ILexEntryRef CreateVariantRef(ILexEntry variantEntry, int index)
    {
        var entryRef = Cache.ServiceLocator.GetInstance<ILexEntryRefFactory>().Create();
        variantEntry.EntryRefsOS.Insert(index, entryRef);
        entryRef.RefType = LexEntryRefTags.krtVariant;
        return entryRef;
    }

    public async Task<Variant> UpdateVariant(Variant before, Variant after, IMiniLcmApi? api = null)
    {
        await Cache.DoUsingNewOrCurrentUOW("Update Variant",
            "Revert Variant",
            async () =>
            {
                _skippedRefusedLink = false;
                await VariantSync.Sync(before, after, api ?? this);
                if (_skippedRefusedLink) throw RefusedLinkException();
            });
        return GetVariant(after);
    }

    public Task DeleteVariant(Variant variant)
    {
        if (!TryFindVariantEnds(variant, out var variantEntry, out var target)) return Task.CompletedTask;
        Cache.DoUsingNewOrCurrentUOW("Delete Variant",
            "Add Variant",
            () =>
            {
                foreach (var entryRef in variantEntry.VariantEntryRefs.Where(r => r.ComponentLexemesRS.Contains(target)).ToArray())
                {
                    RemoveAll(entryRef.ComponentLexemesRS, target);
                    DeleteIfEmpty(entryRef);
                }
            });
        return Task.CompletedTask;
    }

    // FLEx data can hold the same object twice
    internal static void RemoveAll<T>(IList<T> list, T item)
    {
        while (list.Remove(item)) { }
    }

    internal static void DeleteIfEmpty(ILexEntryRef entryRef)
    {
        if (entryRef.IsValidObject && entryRef.ComponentLexemesRS.Count == 0) entryRef.Delete();
    }

    /// <summary>FLEx deletes a ref without a target and a type too, as soon as the user goes to another word</summary>
    private static void DeleteIfNothingIsLeft(ILexEntryRef entryRef)
    {
        if (!entryRef.IsValidObject || entryRef.VariantEntryTypesRS.Count > 0 || entryRef.ComplexEntryTypesRS.Count > 0) return;
        // A cleared comment still counts in StringCount
        if (entryRef.HideMinorEntry != 0 || entryRef.Summary.AvailableWritingSystemIds.Any(ws => entryRef.Summary.get_String(ws).Length > 0)) return;
        DeleteIfEmpty(entryRef);
    }

    /// <summary>
    /// Edits the ref of one link, if the link still exists. The fields are on the ref, so when it has other targets,
    /// this one gets a ref of its own first: the other links must not change.
    /// </summary>
    private void EditVariantRef(string action, Variant variant, Action<ILexEntryRef> edit, Func<ILexEntryRef, bool>? isNeeded = null)
    {
        if (!TryFindVariantEnds(variant, out var variantEntry, out var target)) return;
        if (VariantRefFor(variantEntry, target) is not { } entryRef || isNeeded?.Invoke(entryRef) is false) return;
        var isShared = entryRef.ComponentLexemesRS.Any(o => o != target);
        if (isShared && SkipRefusedLink(variantEntry, target)) return;
        Cache.DoUsingNewOrCurrentUOW(action,
            "Revert " + action,
            () =>
            {
                if (isShared) entryRef = MoveToOwnRef(variantEntry, entryRef, target);
                edit(entryRef);
            });
    }

    internal ILexEntryRef MoveToOwnRef(ILexEntry variantEntry, ILexEntryRef sharedRef, ICmObject target)
    {
        var newRef = CreateVariantRef(variantEntry, variantEntry.EntryRefsOS.IndexOf(sharedRef) + 1);
        newRef.HideMinorEntry = sharedRef.HideMinorEntry;
        newRef.Summary.CopyAlternatives(sharedRef.Summary);
        foreach (var type in sharedRef.VariantEntryTypesRS) newRef.VariantEntryTypesRS.Add(type);
        RemoveAll(sharedRef.ComponentLexemesRS, target);
        newRef.ComponentLexemesRS.Add(target);
        return newRef;
    }

    public Task AddVariantType(Variant variant, Guid variantTypeId)
    {
        // The type may have been deleted
        if (FindVariantType(variantTypeId) is not { } type) return Task.CompletedTask;
        EditVariantRef("Add Variant Type", variant,
            entryRef => entryRef.VariantEntryTypesRS.Add(type),
            entryRef => !entryRef.VariantEntryTypesRS.Contains(type));
        return Task.CompletedTask;
    }

    public Task RemoveVariantType(Variant variant, Guid variantTypeId)
    {
        if (FindVariantType(variantTypeId) is not { } type) return Task.CompletedTask;
        EditVariantRef("Remove Variant Type", variant,
            entryRef => RemoveAll(entryRef.VariantEntryTypesRS, type),
            entryRef => entryRef.VariantEntryTypesRS.Contains(type));
        return Task.CompletedTask;
    }

    internal void AddComplexFormType(ILexEntry lexEntry, Guid complexFormTypeId)
    {
        // Add would put it in the list a second time
        if (lexEntry.ComplexFormEntryRefs.Any(r => r.ComplexEntryTypesRS.Any(t => t.Guid == complexFormTypeId))) return;
        //do the same thing as LCM, use the first when adding if there's more than one
        var entryRef = lexEntry.ComplexFormEntryRefs.FirstOrDefault()
            ?? AddComplexFormLexEntryRef(lexEntry);

        var lexEntryType = ComplexFormTypesFlattened.Single(c => c.Guid == complexFormTypeId);
        entryRef.ComplexEntryTypesRS.Add(lexEntryType);
    }

    internal ILexEntryRef AddComplexFormLexEntryRef(ILexEntry lexEntry)
    {
        var entryRef = Cache.ServiceLocator.GetInstance<ILexEntryRefFactory>().Create();
        lexEntry.EntryRefsOS.Add(entryRef);
        entryRef.RefType = LexEntryRefTags.krtComplexForm;
        entryRef.HideMinorEntry = 0;
        ChangeRootAllomorphsToStem(lexEntry);
        return entryRef;
    }

    /// <summary>
    /// In FLEx a complex form has no root allomorphs. FW Lite doesn't show them, so they follow the lexeme form:
    /// if that is still a root, nobody has turned this entry into a stem.
    /// </summary>
    private static void ChangeRootAllomorphsToStem(ILexEntry lexEntry)
    {
        if (!LcmHelpers.FromLcmMorphType(lexEntry.PrimaryMorphType).IsRoot()) lexEntry.ChangeRootToStem();
    }

    internal void RemoveComplexFormType(ILexEntry lexEntry, Guid complexFormTypeId)
    {
        foreach (var entryRef in lexEntry.ComplexFormEntryRefs)
        {
            var lexEntryType = entryRef.ComplexEntryTypesRS.FirstOrDefault(c => c.Guid == complexFormTypeId);
            if (lexEntryType is null) continue;
            RemoveAll(entryRef.ComplexEntryTypesRS, lexEntryType);
        }
    }

    private IList<ITsString> MultiStringToTsStrings(MultiString? multiString)
    {
        if (multiString is null) return [];
        var result = new List<ITsString>(multiString.Values.Count);
        foreach (var (ws, value) in multiString.Values)
        {
            result.Add(TsStringUtils.MakeString(value, GetWritingSystemHandle(ws)));
        }

        return result;
    }

    public Task AddPublication(Guid entryId, Guid publicationId)
    {
        Cache.DoUsingNewOrCurrentUOW("Add Publication",
            "Remove Publication",
            () =>
            {
                AddPublication(EntriesRepository.GetObject(entryId), publicationId);
            });
        return Task.CompletedTask;
    }

    internal void AddPublication(ILexEntry entry, Guid publicationId)
    {
        var lcmPublication = GetLcmPublication(publicationId);
        NotFoundException.ThrowIfNull<Publication>(lcmPublication, publicationId);
        entry.PublishIn.Add(lcmPublication);
    }

    public Task RemovePublication(Guid entryId, Guid publicationId)
    {
        if (!EntriesRepository.TryGetObject(entryId, out var lexEntry)) return Task.CompletedTask;
        Cache.DoUsingNewOrCurrentUOW("Remove Publication",
            "Add Publication",
            () =>
            {
                RemovePublication(lexEntry, publicationId);
            });
        return Task.CompletedTask;
    }

    internal void RemovePublication(ILexEntry entry, Guid publicationId)
    {
        var lcmPublication = GetLcmPublication(publicationId);
        // a deleted publication no longer has the entry in it
        if (lcmPublication is null) return;
        entry.PublishIn.Remove(lcmPublication);
    }

    private void UpdateLcmMultiString(ITsMultiString multiString, MultiString newMultiString)
    {
        foreach (var (ws, value) in newMultiString.Values)
        {
            multiString.SetString(this, ws, value);
        }
    }

    private void UpdateLcmMultiString(ITsMultiString multiString, RichMultiString newMultiString)
    {
        foreach (var (ws, value) in newMultiString)
        {
            multiString.SetString(this, ws, value);
        }
    }

    public Task<Entry> UpdateEntry(Guid id, UpdateObjectInput<Entry> update)
    {
        var lexEntry = EntriesRepository.GetObject(id);
        Cache.DoUsingNewOrCurrentUOW("Update Entry",
            "Revert entry",
            () =>
            {
                var updateProxy = new UpdateEntryProxy(lexEntry, this);
                update.Apply(updateProxy);
            });
        return Task.FromResult(FromLexEntry(lexEntry));
    }

    /// <summary>
    /// Keeps the current type instead of throwing when FieldWorks would have to replace the form,
    /// because older app versions can still sync such a change.
    /// Components don't block a root here: the sync writes the morph type before it removes components.
    /// </summary>
    internal void SetMorphType(ILexEntry lexEntry, MorphTypeKind morphType)
    {
        var current = LcmHelpers.FromLcmMorphType(lexEntry.PrimaryMorphType);
        if (current == morphType) return;
        var form = lexEntry.LexemeFormOA;
        // Unknown can also stand for a morph type that the project added itself
        var isOwnType = current == MorphTypeKind.Unknown && lexEntry.PrimaryMorphType is not null;
        // PrimaryMorphType can come from an allomorph, so also check the lexeme form itself
        if (form is null || isOwnType || !current.CanChangeTo(morphType) || form is IMoAffixForm != morphType.IsAffix())
        {
            logger.LogWarning("Kept morph type {Current} of entry {EntryId}, changing it to {MorphType} is not supported",
                current, lexEntry.Guid, morphType);
            return;
        }
        form.MorphTypeRA = MorphTypeRepository.GetObject(LcmHelpers.ToLcmMorphTypeId(morphType)!.Value);
        if (current.IsRoot() && lexEntry.ComplexFormEntryRefs.Any()) ChangeRootAllomorphsToStem(lexEntry);
    }

    public async Task<Entry> UpdateEntry(Entry before, Entry after, IMiniLcmApi? api, Entry? onlyIfStill)
    {
        await Cache.DoUsingNewOrCurrentUOW("Update Entry",
            "Revert entry",
            async () =>
            {
                if (onlyIfStill is not null)
                {
                    var current = await ReplacedValues.WithWhatMoved(before, await GetEntry(after.Id), GetSense, GetExampleSentence);
                    ReplacedValues.ThrowIfAny(before, after, onlyIfStill, current, await ReplacedValues.SingleTexts(GetCustomFieldDefinitions()));
                }
                _skippedRefusedLink = false;
                await EntrySync.SyncFull(before, after, api ?? this);
                if (_skippedRefusedLink) throw RefusedLinkException();
            });
        return await GetEntry(after.Id) ?? throw new NullReferenceException("unable to find entry with id " + after.Id);
    }

    /// <summary>The id of the lexeme form by entry id, without entries that have none</summary>
    public Dictionary<Guid, Guid> GetLexemeFormIds() => EntriesRepository.AllInstances()
        .Where(e => e.LexemeFormOA is not null)
        .ToDictionary(e => e.Guid, e => e.LexemeFormOA.Guid);

    /// <summary>The ids of all allomorphs of all entries, without the lexeme forms</summary>
    public Guid[] GetAllomorphIds() => [.. EntriesRepository.AllInstances().SelectMany(e => e.AlternateFormsOS).Select(f => f.Guid)];

    /// <summary>The texts of a lexeme form or allomorph, null if it doesn't exist</summary>
    public MultiString? GetFormText(Guid formId) =>
        FormRepository.TryGetObject(formId, out var form) ? FromLcmMultiString(form.Form) : null;

    public void SetFormText(Guid formId, WritingSystemId ws, string text) =>
        Cache.DoUsingNewOrCurrentUOW("Update form",
            "Revert form",
            () => FormRepository.GetObject(formId).Form.SetString(this, ws, text));

    public Task DeleteEntry(Guid id, Entry? onlyIfStill)
    {
        if (!EntriesRepository.TryGetObject(id, out var lexEntry)) return Task.CompletedTask;
        Cache.DoUsingNewOrCurrentUOW("Delete Entry",
            "Revert delete",
            () =>
            {
                if (onlyIfStill is not null) ReplacedValues.ThrowIfNotStill(onlyIfStill, FromLexEntry(lexEntry));
                lexEntry.KeepMsasWithinTheirEntries();
                DeleteWithEmptiedVariantRefs(lexEntry, lexEntry.AllSenses);
            });
        return Task.CompletedTask;
    }

    /// <summary>
    /// liblcm takes a deleted object out of the variant refs that point to it. Like FLEx, this keeps a ref without a target for its types and comment.
    /// </summary>
    private static void DeleteWithEmptiedVariantRefs(ICmObject lexObject, IEnumerable<ILexSense> senses)
    {
        var variantRefs = senses.Prepend(lexObject).SelectMany(VariantBackRefs).ToHashSet();
        lexObject.Delete();
        foreach (var variantRef in variantRefs) DeleteIfNothingIsLeft(variantRef);
    }

    public Guid? GetMergedInto(Guid entryId)
    {
        if (!MergesSinceOpened.TryGetValue(Cache, out var merges) || EntriesRepository.TryGetObject(entryId, out _)) return null;
        while (merges.TryGetValue(entryId, out entryId))
        {
            if (EntriesRepository.TryGetObject(entryId, out _)) return entryId;
        }
        return null;
    }

    public Task<Entry> MergeEntries(Entry source, Entry target, Entry result, IReadOnlyDictionary<Guid, Guid>? combinedSenses = null, bool customTextsChosen = false)
    {
        // It reads what it merges first, and an edit in between would be replaced
        return Cache.WithoutOtherEdits(() => MergeEntriesNow(source, target, result, combinedSenses, customTextsChosen));
    }

    private Task<Entry> MergeEntriesNow(Entry source, Entry target, Entry result, IReadOnlyDictionary<Guid, Guid>? combinedSenses, bool customTextsChosen)
    {
        if (source.Id == target.Id) throw new ArgumentException("An entry can't be merged into itself", nameof(source));
        var (lexSource, lexTarget) = (FindEntry(source.Id), FindEntry(target.Id));
        var lexSenses = (combinedSenses ?? new Dictionary<Guid, Guid>()).ToDictionary(c => FindSense(c.Key), c => FindSense(c.Value));
        // Only what differs from what the user saw, so that an edit since then stays
        var chosen = FromLexEntry(lexTarget);
        EntrySync.EntryDiffToUpdate(target, result)?.Apply(chosen);
        chosen.Senses.AddRange(lexSource.SensesOnce().Select(FromLexSense));
        foreach (var sense in result.Senses)
        {
            var before = target.Senses.Concat(source.Senses).FirstOrDefault(s => s.Id == sense.Id);
            if (before is null || chosen.Senses.Find(s => s.Id == sense.Id) is not { } chosenSense) continue;
            SenseSync.SenseDiffToUpdate(before, sense)?.Apply(chosenSense);
            if (before.PartOfSpeechId != sense.PartOfSpeechId) chosenSense.PartOfSpeechId = sense.PartOfSpeechId;
        }
        var chosenCustomTexts = customTextsChosen ? ChosenCustomTexts(source, target, result, combinedSenses, chosen) : [];
        try
        {
            Cache.DoUsingNewOrCurrentUOW("Merge Entries",
                "Revert merge",
                () =>
                {
                    new LexEntryMerge(this).Merge(lexSource, lexTarget, lexSenses, chosen);
                    WriteCustomTexts(lexTarget, target, result);
                    foreach (var sense in result.Senses)
                    {
                        if (target.Senses.Concat(source.Senses).FirstOrDefault(s => s.Id == sense.Id) is { } before && SenseRepository.TryGetObject(sense.Id, out var lexSense))
                            WriteCustomTexts(lexSense, before, sense);
                    }
                });
        }
        catch
        {
            LexEntryMerge.ForgetEmptiedFields(Cache);
            throw;
        }
        var merges = MergesSinceOpened.GetOrCreateValue(Cache);
        // It exists, so an earlier merge of it doesn't count any more. That also keeps out loops
        merges.TryRemove(target.Id, out _);
        merges[source.Id] = target.Id;
        return Task.FromResult(FromLexEntry(lexTarget));

        // FieldWorks' merge has added the texts of the other one by now
        void WriteCustomTexts(ICmObject obj, IHasCustomFields before, IHasCustomFields after) => WriteCustomFieldTexts(obj, chosenCustomTexts.TryGetValue(obj.Guid, out var all)
            ? CustomFieldValues.Diff(ReadCustomFields(obj), all)
            : CustomFieldValues.Diff(before.CustomFields, after.CustomFields));

        ILexEntry FindEntry(Guid id) => EntriesRepository.TryGetObject(id, out var entry) ? entry : throw NotFoundException.ForType<Entry>(id);
        ILexSense FindSense(Guid id) => SenseRepository.TryGetObject(id, out var sense) && (sense.Entry == lexSource || sense.Entry == lexTarget)
            ? sense
            : throw NotFoundException.ForType<Sense>(id);
    }

    /// <summary>All custom texts of the remaining entry and senses, by their id. Only of those where the user saw the texts of everything that is merged</summary>
    /// <param name="current">the entry and all senses as they are before the merge</param>
    private Dictionary<Guid, CustomFieldValues> ChosenCustomTexts(Entry source, Entry target, Entry result, IReadOnlyDictionary<Guid, Guid>? combinedSenses, Entry current)
    {
        var fields = GetCustomFieldDefinitions().ToBlockingEnumerable().Where(f => f.IsText).ToDictionary(f => f.Id);
        var shown = target.Senses.Concat(source.Senses).ToDictionary(s => s.Id);
        Dictionary<Guid, CustomFieldValues> chosen = [];
        Add(target.Id, current.CustomFields, target.CustomFields, result.CustomFields, [source.CustomFields]);
        foreach (var sense in result.Senses)
        {
            if (!shown.TryGetValue(sense.Id, out var before)) continue;
            var merged = combinedSenses?.Where(c => c.Value == sense.Id).Select(c => shown.GetValueOrDefault(c.Key)?.CustomFields) ?? [];
            Add(sense.Id, current.Senses.Find(s => s.Id == sense.Id)?.CustomFields, before.CustomFields, sense.CustomFields, merged);
        }
        return chosen;

        void Add(Guid id, CustomFieldValues? now, CustomFieldValues? before, CustomFieldValues? after, IEnumerable<CustomFieldValues?> merged)
        {
            if (now is null || before is null || after is null || merged.Contains(null)) return;
            var texts = now.Copy();
            foreach (var (fieldId, ws, text) in CustomFieldValues.Diff(before, after))
            {
                if (fields.TryGetValue(fieldId, out var field)) texts.SetText(field, ws, text);
            }
            chosen[id] = texts;
        }
    }

    /// <param name="result">the texts and part of speech that the remaining sense gets</param>
    public async Task CombineSenses(Guid senseId, Guid intoId, Sense result)
    {
        var (sense, into) = (SenseRepository.GetObject(senseId), SenseRepository.GetObject(intoId));
        try
        {
            await Cache.DoUsingNewOrCurrentUOW("Merge Senses",
                "Revert merge",
                async () =>
                {
                    sense.Entry.KeepMsasWithinTheirEntries();
                    if (sense.Entry != into.Entry) await MoveSense(into.Entry.Guid, senseId, new BetweenPosition(null, null), MoveKind.Reparent);
                    // liblcm only takes it along when neither is a subsense
                    into.Entry.KeepMsasWithinTheirEntries();
                    new LexEntryMerge(this).CombineSenses(sense, into, result);
                    WriteTexts(into, result);
                });
        }
        catch
        {
            LexEntryMerge.ForgetEmptiedFields(Cache);
            throw;
        }
    }

    public Task<Entry[]> UndoMergeEntries(Guid mergedEntryId)
    {
        throw new NotSupportedException("Undoing a merge is only supported by CRDT projects");
    }

    /// <summary>
    /// must be called as part of an lcm action
    /// </summary>
    internal void WriteTexts(ILexEntry lexEntry, Entry entry)
    {
        var now = FromLexEntry(lexEntry);
        // If the lexeme form has none, the morph type is that of an allomorph, which the merge may have added
        if (lexEntry.LexemeFormOA is { } form && (now.MorphType != entry.MorphType || form.MorphTypeRA is null) && LcmHelpers.ToLcmMorphTypeId(entry.MorphType) is { } morphTypeId)
            form.MorphTypeRA = MorphTypeRepository.GetObject(morphTypeId);
        EntrySync.EntryDiffToUpdate(now, entry with { MorphType = now.MorphType, HomographNumber = now.HomographNumber })
            ?.Apply(new UpdateEntryProxy(lexEntry, this));
        foreach (var lexSense in lexEntry.AllSenses)
        {
            if (entry.Senses.Find(s => s.Id == lexSense.Guid) is { } sense) WriteTexts(lexSense, sense);
        }
    }

    private void WriteTexts(ILexSense lexSense, Sense sense)
    {
        var now = FromLexSense(lexSense);
        SenseSync.SenseDiffToUpdate(now, sense)?.Apply(new UpdateSenseProxy(lexSense, this));
        if (now.PartOfSpeechId != sense.PartOfSpeechId) SetSensePartOfSpeech(lexSense, sense.PartOfSpeechId);
    }

    /// <summary>Usually the default vernacular one. FieldWorks asks its user when that changes</summary>
    public WritingSystemId HomographWritingSystem => Cache.LangProject.HomographWs;

    /// <summary>
    /// Sets the homograph numbers these entries have, and lets liblcm correct them only when all are set. One at a time, a new order wouldn't
    /// survive: after the first one, two entries have the same number, and liblcm numbers all of them again.
    /// Where liblcm has other entries together, its own numbers stay: these don't fit, and correcting them could lose the order somebody chose.
    /// </summary>
    /// <returns>how many were different, and the numbers liblcm has where it didn't take these</returns>
    public (int Changes, IReadOnlyDictionary<Guid, int> Refused) SetHomographNumbers(IReadOnlyCollection<Entry> entries)
    {
        var repository = EntriesRepository;
        var different = FindDifferent();
        if (different.Length == 0 && FindEqual().Length == 0) return (0, new Dictionary<Guid, int>());
        var before = entries.Where(e => repository.TryGetObject(e.Id, out _)).ToDictionary(e => e.Id, e => repository.GetObject(e.Id).HomographNumber);
        var numbers = entries.ToDictionary(e => e.Id, e => e.HomographNumber);
        Cache.DoUsingNewOrCurrentUOW("Set homograph numbers", "Revert homograph numbers", () =>
        {
            foreach (var (lexEntry, number) in different.Where(d => FitsItsHomographs(d.LexEntry))) lexEntry.HomographNumber = number;
            foreach (var (lexEntry, _) in different) repository.CorrectHomographNumbers(lexEntry);
            foreach (var homographs in FindEqual())
                foreach (var (index, lexEntry) in homographs.Index()) lexEntry.HomographNumber = index + 1;
        });
        var changes = before.Count(e => repository.GetObject(e.Key).HomographNumber != e.Value);
        return (Math.Max(changes, different.Length), FindDifferent().ToDictionary(e => e.LexEntry.Guid, e => e.LexEntry.HomographNumber));

        (ILexEntry LexEntry, int Number)[] FindDifferent() =>
            [.. entries.Where(e => repository.TryGetObject(e.Id, out _)).Select(e => (repository.GetObject(e.Id), e.HomographNumber))
                .Where(e => e.Item1.HomographNumber != e.HomographNumber)];

        // A stopped sync or a Send/Receive can leave the same number twice, and liblcm doesn't always notice.
        // One without a morph type can be in more than one group, so those are left alone
        ILexEntry[][] FindEqual() =>
            [.. repository.AllInstances().Where(e => e.HomographNumber > 0 && e.PrimaryMorphType is not null)
                .GroupBy(e => (e.HomographFormKey, e.HomographNumber)).Where(g => g.Count() > 1)
                .SelectMany(g => g.Select(e => repository.CollectHomographs(e.HomographFormKey, e.PrimaryMorphType)))
                .Where(homographs => homographs.All(e => e.PrimaryMorphType is not null) && homographs.CountBy(e => e.HomographNumber).Any(n => n.Value > 1))
                .Select(homographs => homographs.OrderBy(e => e.HomographNumber).ThenBy(e => e.Guid).ToArray())
                .DistinctBy(homographs => homographs[0].Guid)];

        // 1, 2, 3 and so on, or 0 for one that is alone
        bool FitsItsHomographs(ILexEntry lexEntry)
        {
            var homographs = repository.CollectHomographs(lexEntry.HomographFormKey, lexEntry.PrimaryMorphType);
            return homographs.Select(h => numbers.GetValueOrDefault(h.Guid)).Order().SequenceEqual(Enumerable.Range(homographs.Count == 1 ? 0 : 1, homographs.Count));
        }
    }

    internal void CreateSense(ILexEntry lexEntry, Sense sense, BetweenPosition? between = null)
    {
        if (sense.Id == default) sense.Id = Guid.NewGuid();
        var lexSense = LexSenseFactory.Create(sense.Id);
        InsertSense(lexEntry, lexSense, TakeAbsentSubsenseParent(lexSense.Guid, lexEntry), between);
        ApplySenseToLexSense(sense, lexSense);
    }

    /// <summary>
    /// The parents of subsenses that aren't in their parent's entry now: one of the two moved to another entry, or the subsense is about to be restored.
    /// If a subsense comes to the entry of its parent, it goes back under it.
    /// </summary>
    private readonly Dictionary<Guid, Guid> _absentSubsenseParents = [];

    private ILexSense? TakeAbsentSubsenseParent(Guid senseId, ILexEntry lexEntry)
    {
        if (!_absentSubsenseParents.TryGetValue(senseId, out var parentId)) return null;
        // the parent can still move here
        if (!SenseRepository.TryGetObject(parentId, out var parent) || parent.Entry != lexEntry) return null;
        _absentSubsenseParents.Remove(senseId);
        return parent;
    }

    /// <summary>A new entry gets its new senses before the ones that move into it, so a subsense can be there before its parent.</summary>
    private void TakeSubsensesThatCameFirst(ILexEntry lexEntry, ILexSense parent)
    {
        var subsenses = lexEntry.AllSenses.SkipWhile(s => s != parent)
            .Where(s => s.Owner == lexEntry && _absentSubsenseParents.TryGetValue(s.Guid, out var parentId) && parentId == parent.Guid)
            .ToArray();
        foreach (var subsense in subsenses)
        {
            _absentSubsenseParents.Remove(subsense.Guid);
            InsertSense(lexEntry, subsense, parent);
        }
    }

    /// <summary>For the sync, before it writes FW Lite's changes: they are ordered for the tree that this leaves.</summary>
    /// <param name="leaving">senses that FW Lite deleted or moved to another entry; their subsenses stay</param>
    /// <param name="restored">the parents of subsenses that FW Lite has and FieldWorks doesn't</param>
    public void PrepareSenseTree(IEnumerable<Guid> leaving, IReadOnlyDictionary<Guid, Guid> restored)
    {
        _absentSubsenseParents.Clear();
        foreach (var (senseId, parentId) in restored) _absentSubsenseParents[senseId] = parentId;
        var parents = leaving.Select(SenseRepository.GetObject).Where(s => s.SensesOS.Count > 0).ToArray();
        if (parents.Length == 0) return;
        Cache.DoUsingNewOrCurrentUOW("Separate subsenses",
            "Put subsenses back",
            () =>
            {
                foreach (var parent in parents) SeparateSubsenses(parent);
            });
    }

    private void SeparateSubsenses(ILexSense sense)
    {
        foreach (var subsense in sense.SensesOS) _absentSubsenseParents[subsense.Guid] = sense.Guid;
        PromoteSubsenses(sense);
    }

    /// <summary>
    /// Puts the sense, with its subsenses, under the parent or at the top level. MiniLcm has a flat list, so the neighbors can be anywhere in the tree:
    /// they only choose the place among the parent's subsenses. A sense goes past all subsenses of the one it is put behind.
    /// </summary>
    internal void InsertSense(ILexEntry lexEntry, ILexSense lexSense, ILexSense? parent, BetweenPosition? between = null)
    {
        ICmObject owner = parent is null ? lexEntry : parent;
        var siblings = parent?.SensesOS ?? lexEntry.SensesOS;
        var allSenses = lexEntry.AllSenses;
        var previous = between?.Previous is { } previousId ? allSenses.Find(s => s.Guid == previousId) : null;
        var neighbor = previous ?? (between?.Next is { } nextId ? allSenses.Find(s => s.Guid == nextId) : null);

        var index = siblings.Count;
        if (neighbor is not null)
        {
            var sibling = neighbor;
            while (sibling is not null && sibling.Owner != owner) sibling = sibling.Owner as ILexSense;
            // It is already next to itself or its own subsenses. (LCM would put it inside itself and then loop forever.)
            if (sibling == lexSense) return;

            if (sibling is not null) index = sibling.IndexInOwner + (previous is null ? 0 : 1);
            else if (allSenses.IndexOf(neighbor) <= allSenses.IndexOf(parent!)) index = 0;
        }
        // Not Add: that lists a sense that is already last a second time. An insert moves it.
        siblings.Insert(index, lexSense);
    }

    /// <summary>Liblcm moves an item that is already in the sequence, except the last one: that one is then in it twice</summary>
    private static void AddOrMoveToEnd<T>(ILcmOwningSequence<T> sequence, T item) where T : class, ICmObject
    {
        if (sequence.LastOrDefault() != item) sequence.Add(item);
    }

    // inserting/adding also re-parents an example currently owned by a different sense (LCM owning sequences move on insert)
    internal void InsertExampleSentence(ILexSense lexSense, ILexExampleSentence lexExample, BetweenPosition? between = null)
    {
        var previousExampleId = between?.Previous;
        var nextExampleId = between?.Next;

        var previousExample = previousExampleId.HasValue ? lexSense.ExamplesOS.FirstOrDefault(s => s.Guid == previousExampleId) : null;
        if (previousExample is not null)
        {
            var insertI = lexSense.ExamplesOS.IndexOf(previousExample) + 1;
            // ILcmOwningSequence treats an insert as a move if the item is already in it
            lexSense.ExamplesOS.Insert(insertI, lexExample);
            return;
        }

        var nextExample = nextExampleId.HasValue ? lexSense.ExamplesOS.FirstOrDefault(s => s.Guid == nextExampleId) : null;
        if (nextExample is not null)
        {
            var insertI = lexSense.ExamplesOS.IndexOf(nextExample);
            // ILcmOwningSequence treats an insert as a move if the item is already in it
            lexSense.ExamplesOS.Insert(insertI, lexExample);
            return;
        }

        AddOrMoveToEnd(lexSense.ExamplesOS, lexExample);
    }

    private void ApplySenseToLexSense(Sense sense, ILexSense lexSense)
    {
        if (sense.PartOfSpeechId is null) lexSense.AddEmptyGrammaticalInfo();
        else SetSensePartOfSpeech(lexSense, sense.PartOfSpeechId);
        UpdateLcmMultiString(lexSense.Gloss, sense.Gloss);
        UpdateLcmMultiString(lexSense.Definition, sense.Definition);
        WriteCustomFieldTexts(lexSense, CustomFieldValues.All(sense.CustomFields));
        foreach (var senseSemanticDomain in sense.SemanticDomains)
        {
            var lcmSemanticDomain = GetLcmSemanticDomain(senseSemanticDomain.Id);
            if (lcmSemanticDomain is not null) lexSense.SemanticDomainsRC.Add(lcmSemanticDomain);
        }

        foreach (var exampleSentence in sense.ExampleSentences)
        {
            CreateExampleSentence(lexSense, exampleSentence);
        }

        foreach (var picture in sense.Pictures)
        {
            CreatePicture(lexSense, picture);
        }
    }

    public Task<Sense?> GetSense(Guid id)
    {
        return Task.FromResult(Cache.Read(() => SenseRepository.TryGetObject(id, out var lcmSense) ? FromLexSense(lcmSense) : null));
    }

    public Task<Sense?> GetSense(Guid entryId, Guid id)
    {
        return Task.FromResult(Cache.Read(() =>
        {
            if (!SenseRepository.TryGetObject(id, out var lcmSense)) return null;
            ValidateOwnership(entryId, lcmSense);
            return FromLexSense(lcmSense);
        }));
    }

    private void ValidateOwnership(Guid entryId, ILexSense sense)
    {
        if (sense.Entry.Guid != entryId) throw ParentMismatchException.ForType<Sense>(sense.Guid, entryId, sense.Entry.Guid);
    }

    public Task<Sense> CreateSense(Guid entryId, Sense sense, BetweenPosition? between = null)
    {
        if (sense.Id == default) sense.Id = Guid.NewGuid();
        if (!EntriesRepository.TryGetObject(entryId, out var lexEntry))
            throw new InvalidOperationException("Entry not found");
        Cache.DoUsingNewOrCurrentUOW("Create Sense",
            "Remove sense",
            () =>
            {
                ThrowIfInUse(CreatedIds.Of(sense));
                CreateSense(lexEntry, sense, between);
            });
        return Task.FromResult(FromLexSense(SenseRepository.GetObject(sense.Id)));
    }

    public Task<Sense> UpdateSense(Guid entryId, Guid senseId, UpdateObjectInput<Sense> update)
    {
        var lexSense = SenseRepository.GetObject(senseId);
        ValidateOwnership(entryId, lexSense);
        Cache.DoUsingNewOrCurrentUOW("Update Sense",
            "Revert sense",
            () =>
            {
                var updateProxy = new UpdateSenseProxy(lexSense, this);
                update.Apply(updateProxy);
            });
        return Task.FromResult(FromLexSense(lexSense));
    }

    public async Task<Sense> UpdateSense(Guid entryId, Sense before, Sense after, IMiniLcmApi? api = null)
    {
        var lexSense = SenseRepository.GetObject(after.Id);
        ValidateOwnership(entryId, lexSense);
        await Cache.DoUsingNewOrCurrentUOW("Update Sense",
            "Revert Sense",
            async () =>
            {
                await SenseSync.Sync(entryId, before, after, api ?? this,
                    SyncContext.For(before, after, deferDeletes: false));
            });
        return await GetSense(entryId, after.Id) ?? throw NotFoundException.ForType<Sense>(after.Id);
    }

    // repositioning and re-parenting are the same operation here: inserting into an LCM owning
    // sequence moves the sense out of whatever entry currently owns it, so a plain reorder needs the ownership guard
    public Task MoveSense(Guid entryId, Guid senseId, BetweenPosition between, MoveKind kind = MoveKind.Reorder)
    {
        if (!EntriesRepository.TryGetObject(entryId, out var lexEntry))
            throw new InvalidOperationException("Entry not found");
        if (!SenseRepository.TryGetObject(senseId, out var lexSense))
            throw new InvalidOperationException("Sense not found");
        if (kind == MoveKind.Reorder) ValidateOwnership(entryId, lexSense);

        Cache.DoUsingNewOrCurrentUOW("Move Sense",
            "Move Sense back",
            () =>
            {
                if (lexSense.Entry == lexEntry)
                {
                    InsertSense(lexEntry, lexSense, lexSense.Owner as ILexSense, between);
                    return;
                }
                SeparateSubsenses(lexSense);
                var parent = TakeAbsentSubsenseParent(lexSense.Guid, lexEntry);
                lexSense.MoveToEntry(lexEntry, () =>
                {
                    // LibLCM gives the words of texts a form of the new entry only if the sense goes
                    // straight from the top level of one entry to that of another
                    var oldSenses = lexSense.Entry.SensesOS;
                    if (lexSense.Owner is ILexSense) oldSenses.Insert(oldSenses.Count, lexSense);
                    // It clears the words that use a form of another entry, such as a variant, but not those without a form.
                    // Clearing one also deletes grammatical info that only words name
                    var wordsWithOtherForms = lexSense.ReferringObjects.OfType<IWfiMorphBundle>()
                        .Where(word => word.MorphRA is { } form && form.Owner != lexSense.Entry)
                        .Select(word => (Word: word, Form: word.MorphRA)).ToArray();
                    foreach (var (word, _) in wordsWithOtherForms) word.MorphRA = null;
                    lexEntry.SensesOS.Insert(0, lexSense);
                    foreach (var (word, form) in wordsWithOtherForms) word.MorphRA = form;
                    InsertSense(lexEntry, lexSense, parent, between);
                });
                TakeSubsensesThatCameFirst(lexEntry, lexSense);
            });
        return Task.CompletedTask;
    }

    public Task AddSemanticDomainToSense(Guid senseId, SemanticDomain semanticDomain)
    {
        Cache.DoUsingNewOrCurrentUOW("Add Semantic Domain to Sense",
            "Remove Semantic Domain from Sense",
            () =>
            {
                var lexSense = SenseRepository.GetObject(senseId);
                lexSense.SemanticDomainsRC.Add(GetLcmSemanticDomain(semanticDomain.Id));
            });
        return Task.CompletedTask;
    }

    public Task RemoveSemanticDomainFromSense(Guid senseId, Guid semanticDomainId)
    {
        Cache.DoUsingNewOrCurrentUOW("Remove Semantic Domain from Sense",
            "Add Semantic Domain to Sense",
            () =>
            {
                if (!SenseRepository.TryGetObject(senseId, out var lexSense)) return;
                var semanticDomain = lexSense.SemanticDomainsRC.FirstOrDefault(sd => sd.Guid == semanticDomainId);
                if (semanticDomain is not null) lexSense.SemanticDomainsRC.Remove(semanticDomain);
            });
        return Task.CompletedTask;
    }

    public Task SetSensePartOfSpeech(Guid senseId, Guid? partOfSpeechId)
    {
        Cache.DoUsingNewOrCurrentUOW("Set Sense Part Of Speech",
            "Revert Sense Part Of Speech",
            () =>
            {
                var lexSense = SenseRepository.GetObject(senseId);
                SetSensePartOfSpeech(lexSense, partOfSpeechId);
            });
        return Task.CompletedTask;
    }

    private void SetSensePartOfSpeech(ILexSense lexSense, Guid? partOfSpeechId)
    {
        IPartOfSpeech? partOfSpeech = null;
        if (partOfSpeechId.HasValue && !PartOfSpeechRepository.TryGetObject(partOfSpeechId.Value, out partOfSpeech))
            throw new InvalidOperationException($"Part of speech not found ({partOfSpeechId.Value})");

        lexSense.SetPartOfSpeech(partOfSpeech);
    }

    public Task DeleteSense(Guid entryId, Guid senseId)
    {
        if (!SenseRepository.TryGetObject(senseId, out var lexSense)) return Task.CompletedTask;
        ValidateOwnership(entryId, lexSense);
        Cache.DoUsingNewOrCurrentUOW("Delete Sense",
            "Revert delete",
            () =>
            {
                lexSense.Entry.KeepMsasWithinTheirEntries();
                PromoteSubsenses(lexSense);
                DeleteWithEmptiedVariantRefs(lexSense, lexSense.AllSenses);
            });
        return Task.CompletedTask;
    }

    /// <summary>
    /// Like <see cref="PromoteSubPossibilities"/>: LCM deletes and moves the subsenses too, but in MiniLcm's flat list only the sense itself goes.
    /// </summary>
    private static void PromoteSubsenses(ILexSense sense)
    {
        var subsenses = sense.SensesOS.ToArray();
        if (subsenses.Length == 0) return;
        var siblings = sense.Owner switch
        {
            ILexSense parent => parent.SensesOS,
            ILexEntry entry => entry.SensesOS,
            _ => throw new InvalidOperationException($"Unexpected owner of sense {sense.Guid}: {sense.Owner?.ClassName}")
        };
        var index = sense.IndexInOwner;
        for (var i = 0; i < subsenses.Length; i++)
        {
            siblings.Insert(index + 1 + i, subsenses[i]);
        }
    }

    public Task<ExampleSentence?> GetExampleSentence(Guid entryId, Guid senseId, Guid id)
    {
        if (!ExampleSentenceRepository.TryGetObject(id, out var lcmExampleSentence))
            return Task.FromResult<ExampleSentence?>(null);
        ValidateOwnership(entryId, senseId, lcmExampleSentence);
        return Task.FromResult<ExampleSentence?>(FromLexExampleSentence(senseId, lcmExampleSentence));
    }

    private Task<ExampleSentence?> GetExampleSentence(Guid id) => Task.FromResult(
        ExampleSentenceRepository.TryGetObject(id, out var example) && example.Owner is ILexSense sense ? FromLexExampleSentence(sense.Guid, example) : null);

    private void ValidateOwnership(Guid entryId, Guid senseId, ILexExampleSentence exampleSentence)
    {
        if (exampleSentence.Owner is not ILexSense sense || sense.Guid != senseId)
            throw ParentMismatchException.ForType<ExampleSentence>(exampleSentence.Guid, senseId, exampleSentence.Owner.Guid);
        ValidateOwnership(entryId, sense);
    }

    internal void CreateExampleSentence(ILexSense lexSense, ExampleSentence exampleSentence, BetweenPosition? between = null)
    {
        if (exampleSentence.Id == default) exampleSentence.Id = Guid.NewGuid();
        var lexExampleSentence = LexExampleSentenceFactory.Create(exampleSentence.Id);
        InsertExampleSentence(lexSense, lexExampleSentence, between);
        UpdateLcmMultiString(lexExampleSentence.Example, exampleSentence.Sentence);
        WriteCustomFieldTexts(lexExampleSentence, CustomFieldValues.All(exampleSentence.CustomFields));
        foreach (var translation in exampleSentence.Translations)
        {
            CreateExampleSentenceTranslation(lexExampleSentence, translation);
        }
        lexExampleSentence.Reference = exampleSentence.Reference is null
            ? null
            : RichTextMapping.ToTsString(exampleSentence.Reference, id => GetWritingSystemHandle(id));
    }

    internal ICmTranslation CreateExampleSentenceTranslation(ILexExampleSentence parent, Translation translation)
    {
        if (translation.Id == default) translation.Id = Guid.NewGuid();
        // It was moved here. It stays the same object, because it can have a type that isn't in MiniLcm
        if (Cache.ServiceLocator.ObjectRepository.TryGetObject(translation.Id, out var existing) && existing is ICmTranslation moved)
        {
            parent.TranslationsOC.Add(moved);
            foreach (var ws in moved.Translation.AvailableWritingSystemIds) moved.Translation.set_String(ws, (ITsString?)null);
            UpdateLcmMultiString(moved.Translation, translation.Text);
            return moved;
        }
        var freeTranslationType = CmPossibilityRepository.GetObject(CmPossibilityTags.kguidTranFreeTranslation);
        var cmTranslation = CmTranslationFactory.Create(parent, freeTranslationType, translation.Id);
        UpdateLcmMultiString(cmTranslation.Translation, translation.Text);
        return cmTranslation;
    }

    public Task<ExampleSentence> CreateExampleSentence(Guid entryId, Guid senseId, ExampleSentence exampleSentence, BetweenPosition? between = null)
    {
        if (exampleSentence.Id == default) exampleSentence.Id = Guid.NewGuid();
        if (!SenseRepository.TryGetObject(senseId, out var lexSense))
            throw new InvalidOperationException("Sense not found");
        Cache.DoUsingNewOrCurrentUOW("Create Example Sentence",
            "Remove example sentence",
            () =>
            {
                ThrowIfInUse([exampleSentence.Id]);
                CreateExampleSentence(lexSense, exampleSentence, between);
            });
        return Task.FromResult(
            FromLexExampleSentence(senseId, ExampleSentenceRepository.GetObject(exampleSentence.Id)));
    }

    public Task<ExampleSentence> UpdateExampleSentence(Guid entryId,
        Guid senseId,
        Guid exampleSentenceId,
        UpdateObjectInput<ExampleSentence> update)
    {
        var lexExampleSentence = ExampleSentenceRepository.GetObject(exampleSentenceId);
        ValidateOwnership(lexExampleSentence, entryId, senseId);
        Cache.DoUsingNewOrCurrentUOW("Update Example Sentence",
            "Revert example sentence",
            () =>
            {
                var updateProxy = new UpdateExampleSentenceProxy(lexExampleSentence, this);
                update.Apply(updateProxy);
            });
        return Task.FromResult(FromLexExampleSentence(senseId, lexExampleSentence));
    }

    public async Task<ExampleSentence> UpdateExampleSentence(Guid entryId,
        Guid senseId,
        ExampleSentence before,
        ExampleSentence after,
        IMiniLcmApi? api = null)
    {
        await Cache.DoUsingNewOrCurrentUOW("Update Example Sentence",
            "Revert Example Sentence",
            async () =>
            {
                await ExampleSentenceSync.Sync(entryId, senseId, before, after, api ?? this);
            });
        return await GetExampleSentence(entryId, senseId, after.Id) ?? throw new NullReferenceException("unable to find example sentence with id " + after.Id);
    }

    // see MoveSense: the insert re-parents
    public Task MoveExampleSentence(Guid entryId, Guid senseId, Guid exampleSentenceId, BetweenPosition between, MoveKind kind = MoveKind.Reorder)
    {
        if (!SenseRepository.TryGetObject(senseId, out var lexSense))
            throw new InvalidOperationException("Sense not found");
        if (!ExampleSentenceRepository.TryGetObject(exampleSentenceId, out var lexExample))
            throw new InvalidOperationException("Example sentence not found");
        ValidateOwnership(entryId, lexSense);
        if (kind == MoveKind.Reorder) ValidateOwnership(entryId, senseId, lexExample);

        Cache.DoUsingNewOrCurrentUOW("Move Example sentence",
            "Move Example sentence back",
            () =>
            {
                InsertExampleSentence(lexSense, lexExample, between);
            });
        return Task.CompletedTask;
    }

    public Task DeleteExampleSentence(Guid entryId, Guid senseId, Guid exampleSentenceId)
    {
        if (!ExampleSentenceRepository.TryGetObject(exampleSentenceId, out var lexExampleSentence)) return Task.CompletedTask;
        ValidateOwnership(lexExampleSentence, entryId, senseId);
        Cache.DoUsingNewOrCurrentUOW("Delete Example Sentence",
            "Revert delete",
            () => lexExampleSentence.Delete());
        return Task.CompletedTask;
    }

    public Task AddTranslation(Guid entryId, Guid senseId, Guid exampleSentenceId, Translation translation)
    {
        var lexExampleSentence = ExampleSentenceRepository.GetObject(exampleSentenceId);
        ValidateOwnership(lexExampleSentence, entryId, senseId);
        Cache.DoUsingNewOrCurrentUOW("Add Translation",
            "Revert add",
            () => CreateExampleSentenceTranslation(lexExampleSentence, translation));
        return Task.CompletedTask;
    }

    public Task RemoveTranslation(Guid entryId, Guid senseId, Guid exampleSentenceId, Guid translationId)
    {
        if (!ExampleSentenceRepository.TryGetObject(exampleSentenceId, out var lexExampleSentence)) return Task.CompletedTask;
        ValidateOwnership(lexExampleSentence, entryId, senseId);
        var translation = lexExampleSentence.TranslationsOC.FirstOrDefault(t => t.Guid == translationId);
        if (translation is null) return Task.CompletedTask;
        Cache.DoUsingNewOrCurrentUOW("Remove Translation",
            "Revert remove",
            () =>
            {
                translation.Delete();
            });
        return Task.CompletedTask;
    }

    public Task UpdateTranslation(Guid entryId,
        Guid senseId,
        Guid exampleSentenceId,
        Guid translationId,
        UpdateObjectInput<Translation> update)
    {
        var lexExampleSentence = ExampleSentenceRepository.GetObject(exampleSentenceId);
        ValidateOwnership(lexExampleSentence, entryId, senseId);
        Cache.DoUsingNewOrCurrentUOW("Update Translation",
            "Revert update",
            () =>
            {
                var translation = lexExampleSentence.TranslationsOC.First(t => t.Guid == translationId);
                var translationProxy = new UpdateTranslationProxy(translation, this);
                update.Apply(translationProxy);
            });
        return Task.CompletedTask;
    }

    private static void ValidateOwnership(ILexExampleSentence lexExampleSentence, Guid entryId, Guid senseId)
    {
        //todo the owner many not be a sense, but could be something owned by the sense.
        if (lexExampleSentence.Owner is ILexSense sense)
        {
            if (sense.Guid != senseId) throw ParentMismatchException.ForType<ExampleSentence>(lexExampleSentence.Guid, senseId, sense.Guid);
            if (sense.Entry.Guid != entryId) throw ParentMismatchException.ForType<Sense>(sense.Guid, entryId, sense.Entry.Guid);
        }
        else
        {
            throw new InvalidOperationException("Example sentence does not belong to sense, it belongs to a " +
                                                lexExampleSentence.Owner.ClassName);
        }
    }

    private static void ValidateOwnership(ICmPicture lcmPicture, Guid entryId, Guid senseId)
    {
        if (lcmPicture.Owner is ILexSense sense)
        {
            if (sense.Guid != senseId) throw ParentMismatchException.ForType<Picture>(lcmPicture.Guid, senseId, sense.Guid);
            if (sense.Entry.Guid != entryId) throw ParentMismatchException.ForType<Sense>(sense.Guid, entryId, sense.Entry.Guid);
        }
        else
        {
            throw new InvalidOperationException("Picture does not belong to sense, it belongs to a " +
                                                lcmPicture.Owner.ClassName);
        }
    }

    internal void InsertPicture(ILexSense lexSense, ICmPicture lcmPicture, BetweenPosition? between = null)
    {
        var previousPictureId = between?.Previous;
        var nextPictureId = between?.Next;

        var previousPicture = previousPictureId.HasValue ? lexSense.PicturesOS.FirstOrDefault(s => s.Guid == previousPictureId) : null;
        if (previousPicture is not null)
        {
            var insertI = lexSense.PicturesOS.IndexOf(previousPicture) + 1;
            // ILcmOwningSequence treats an insert as a move if the item is already in it
            lexSense.PicturesOS.Insert(insertI, lcmPicture);
            return;
        }

        var nextPicture = nextPictureId.HasValue ? lexSense.PicturesOS.FirstOrDefault(s => s.Guid == nextPictureId) : null;
        if (nextPicture is not null)
        {
            var insertI = lexSense.PicturesOS.IndexOf(nextPicture);
            // ILcmOwningSequence treats an insert as a move if the item is already in it
            lexSense.PicturesOS.Insert(insertI, lcmPicture);
            return;
        }

        AddOrMoveToEnd(lexSense.PicturesOS, lcmPicture);
    }

    public Task<Picture?> GetPicture(Guid entryId, Guid senseId, Guid id)
    {
        PictureRepository.TryGetObject(id, out var lcmPicture);
        if (lcmPicture is not null) ValidateOwnership(lcmPicture, entryId, senseId);
        return Task.FromResult(lcmPicture is null ? null : FromLcmPicture(senseId, lcmPicture));
    }

    public bool IsPictureWithoutFile(Guid id) =>
        PictureRepository.TryGetObject(id, out var lcmPicture) && lcmPicture.PictureFileRA is null;

    internal void CreatePicture(ILexSense lexSense, Picture picture, BetweenPosition? between = null)
    {
        if (picture.Id == default) picture.Id = Guid.NewGuid();
        var lcmPicture = LcmPictureFactory.Create(picture.Id);
        UpdateLcmMultiString(lcmPicture.Caption, picture.Caption);
        SetLcmPictureFile(lcmPicture, picture.MediaUri);
        InsertPicture(lexSense, lcmPicture, between);
    }

    internal void SetLcmPictureFile(ICmPicture lcmPicture, MediaUri mediaUri)
    {
        if (mediaUri == MediaUri.NotFound || mediaUri == MediaUriFromLcmPicture(lcmPicture)) return;
        var fullPath = MediaPath(mediaUri);
        if (fullPath is null) return;
        if (LinkedFilesFolder != Cache.LangProject.LinkedFilesRootDir)
        {
            SetPictureFileInOurFolder(lcmPicture, Path.GetRelativePath(LinkedFilesFolder, fullPath).Normalize(NormalizationForm.FormD));
            return;
        }
        // Pictures of the same file share a CmFile, and UpdatePicture would change its path for all of them
        if (lcmPicture.PictureFileRA?.ReferringObjects.Count > 1)
        {
            // Not by clearing PictureFileRA first: liblcm then can't undo or roll back a new CmFile
            var folder = DomainObjectServices.FindOrCreateFolder(Cache, LangProjectTags.kflidPictures, CmFolderTags.LocalPictures);
            lcmPicture.PictureFileRA = DomainObjectServices.FindOrCreateFile(folder, fullPath);
            return;
        }
        // Passing 0 as writing system to UpdatePicture means "don't update caption, only file"
        lcmPicture.UpdatePicture(fullPath, null, CmFolderTags.LocalPictures, 0);
    }

    /// <summary>
    /// liblcm's UpdatePicture, but for a file that isn't in the folder that the user chose. There it would store the full path, not find
    /// the object of a file that has one already, and on Linux fail if the user's folder is on another drive than C:.
    /// </summary>
    private void SetPictureFileInOurFolder(ICmPicture lcmPicture, string relativePath)
    {
        var folder = DomainObjectServices.FindOrCreateFolder(Cache, LangProjectTags.kflidPictures, CmFolderTags.LocalPictures);
        var file = Cache.LangProject.PicturesOC.SelectMany(f => f.FilesOC).FirstOrDefault(f => f.InternalPath == relativePath);
        if (file is null)
        {
            file = Cache.ServiceLocator.GetInstance<ICmFileFactory>().Create();
            folder.FilesOC.Add(file);
            // InternalPath's own setter is what fails
            file.GetType().GetProperty("InternalPath_Generated", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(file, relativePath);
        }
        lcmPicture.PictureFileRA = file;
    }

    public Task<Picture> CreatePicture(Guid entryId, Guid senseId, Picture picture, BetweenPosition? between = null)
    {
        if (picture.Id == default) picture.Id = Guid.NewGuid();
        if (!SenseRepository.TryGetObject(senseId, out var lexSense))
            throw new InvalidOperationException("Sense not found");
        ValidateOwnership(entryId, lexSense);
        Cache.DoUsingNewOrCurrentUOW("Create picture",
            "Remove picture",
            () => CreatePicture(lexSense, picture, between));
        return Task.FromResult(
            FromLcmPicture(senseId, PictureRepository.GetObject(picture.Id)));
    }

    public Task<Picture> UpdatePicture(Guid entryId,
        Guid senseId,
        Guid pictureId,
        UpdateObjectInput<Picture> update)
    {
        var lcmPicture = PictureRepository.GetObject(pictureId);
        ValidateOwnership(lcmPicture, entryId, senseId);
        Cache.DoUsingNewOrCurrentUOW("Update picture",
            "Revert picture",
            () =>
            {
                var updateProxy = new UpdatePictureProxy(lcmPicture, this);
                update.Apply(updateProxy);
            });
        return Task.FromResult(FromLcmPicture(senseId, lcmPicture));
    }

    public async Task<Picture> UpdatePicture(Guid entryId,
        Guid senseId,
        Picture before,
        Picture after,
        IMiniLcmApi? api = null)
    {
        await Cache.DoUsingNewOrCurrentUOW("Update picture",
            "Revert picture",
            async () =>
            {
                await PictureSync.Sync(entryId, senseId, before, after, api ?? this);
            });
        return await GetPicture(entryId, senseId, after.Id) ?? throw new NullReferenceException("unable to find picture with id " + after.Id);
    }

    // see MoveSense: the insert re-parents
    public Task MovePicture(Guid entryId, Guid senseId, Guid pictureId, BetweenPosition between, MoveKind kind = MoveKind.Reorder)
    {
        if (!EntriesRepository.TryGetObject(entryId, out var lexEntry))
            throw new InvalidOperationException("Entry not found");
        if (!SenseRepository.TryGetObject(senseId, out var lexSense))
            throw new InvalidOperationException("Sense not found");
        if (!PictureRepository.TryGetObject(pictureId, out var lcmPicture))
            throw new InvalidOperationException("Picture not found");

        ValidateOwnership(entryId, lexSense);
        if (kind == MoveKind.Reorder) ValidateOwnership(lcmPicture, entryId, senseId);

        Cache.DoUsingNewOrCurrentUOW("Move picture",
            "Move picture back",
            () =>
            {
                InsertPicture(lexSense, lcmPicture, between);
            });
        return Task.CompletedTask;
    }

    public Task DeletePicture(Guid entryId, Guid senseId, Guid pictureId)
    {
        if (!PictureRepository.TryGetObject(pictureId, out var lcmPicture)) return Task.CompletedTask;
        ValidateOwnership(lcmPicture, entryId, senseId);
        Cache.DoUsingNewOrCurrentUOW("Delete picture",
            "Revert delete",
            () => lcmPicture.Delete());
        return Task.CompletedTask;
    }

    public Task<ReadFileResponse> GetFileStream(MediaUri mediaUri, bool downloadIfMissing = true)
    {
        if (mediaUri == MediaUri.NotFound) return Task.FromResult(new ReadFileResponse(ReadFileResult.NotFound));
        var pathFromMediaUri = mediaAdapter.PathFromMediaUri(mediaUri, Cache);
        if (pathFromMediaUri is not {Length: > 0}) return Task.FromResult(new ReadFileResponse(ReadFileResult.NotFound));
        var fullPath = Path.Combine(LinkedFilesFolder, pathFromMediaUri);
        if (!File.Exists(fullPath)) return Task.FromResult(new ReadFileResponse(ReadFileResult.NotFound));
        return Task.FromResult(new ReadFileResponse(File.OpenRead(fullPath), Path.GetFileName(fullPath)));
    }

    public async Task<UploadFileResponse> SaveFile(Stream stream, LcmFileMetadata metadata)
    {
        if (stream.SafeLength() > MediaFile.MaxFileSize) return new UploadFileResponse(UploadFileResult.TooBig);
        // NFC like FLEx names recordings; LCM still stores the reference as NFD, which LocalMediaAdapter resolves like FLEx.
        // https://github.com/sillsdev/FieldWorks/blob/aa84a72144ba/Src/Common/Controls/Widgets/LabeledMultiStringView.cs#L431-L432
        var fileName = Path.GetFileName(metadata.Filename).Normalize(NormalizationForm.FormC);
        var fullPath = Path.Combine(LinkedFilesFolder, TypeToLinkedFolder(metadata.MimeType), fileName);
        var directory = Path.GetDirectoryName(fullPath);
        if (directory is not null)
        {
            try
            {
                Directory.CreateDirectory(directory);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to create directory {Directory} for file {Filename}", directory, metadata.Filename);
                return new UploadFileResponse($"Failed to create directory: {ex.Message}");
            }
        }

        string? tempPath = null;
        try
        {
            // A file with the same name is only the same file if the bytes match; otherwise (two phones'
            // IMG_0001.jpg) save this one under a free name.
            tempPath = await LocalMediaFiles.CopyToTempFile(stream);
            var ownedPaths = LocalMediaFiles.PathSet(Cache.ReferencedMediaPaths(LinkedFilesFolder));
            var copy = LocalMediaFiles.ExistingCopies(tempPath, fullPath, ownedPaths).FirstOrDefault();
            if (copy is not null)
                return new UploadFileResponse(mediaAdapter.MediaUriFromPath(copy, Cache), savedToLexbox: false, newResource: false);
            var savedPath = LocalMediaFiles.MoveToFreePath(tempPath, fullPath, ownedPaths);
            return new UploadFileResponse(mediaAdapter.MediaUriFromPath(savedPath, Cache), savedToLexbox: false, newResource: true);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to save file {Filename} to {Path}", metadata.Filename, fullPath);
            return new UploadFileResponse($"Failed to save file: {ex.Message}");
        }
        finally
        {
            if (tempPath is not null) LocalMediaFiles.DeleteIfExists(tempPath);
        }
    }

    #region Submit (result-less write variants)
    // Only links FieldWorks refuses are skipped: liblcm holds the object already, and a genuinely missing one should still throw.
    public async Task SubmitUpdateEntry(Guid id, UpdateObjectInput<Entry> update) => await UpdateEntry(id, update);
    public async Task SubmitCreateComplexFormComponent(ComplexFormComponent complexFormComponent, BetweenPosition<ComplexFormComponent>? position = null)
    {
        if (SkipRefusedLink(complexFormComponent)) return;
        await CreateComplexFormComponent(complexFormComponent, position);
    }
    public async Task SubmitMoveComplexFormComponent(ComplexFormComponent complexFormComponent, BetweenPosition<ComplexFormComponent> between)
    {
        if (SkipRefusedLink(complexFormComponent)) return;
        await MoveComplexFormComponent(complexFormComponent, between);
    }
    public async Task SubmitCreateVariant(Variant variant)
    {
        // Another side may have deleted an end
        if (!TryFindVariantEnds(variant, out var variantEntry, out var target)) return;
        // It may exist without being read, in a loop of entries
        if (VariantRefFor(variantEntry, target) is not null || SkipRefusedLink(variantEntry, target)) return;
        await CreateVariant(variant);
    }
    public Task SubmitUpdateVariant(Variant variant, UpdateObjectInput<Variant> update)
    {
        EditVariantRef("Update Variant", variant, entryRef => update.Apply(new UpdateVariantProxy(entryRef, this)));
        return Task.CompletedTask;
    }
    public async Task SubmitUpdateVariantType(Guid id, UpdateObjectInput<VariantType> update) => await UpdateVariantType(id, update);
    public async Task SubmitCreateSense(Guid entryId, Sense sense, BetweenPosition? position = null) => await CreateSense(entryId, sense, position);
    public async Task SubmitMoveSense(Guid entryId, Guid senseId, BetweenPosition position, MoveKind kind = MoveKind.Reorder) => await MoveSense(entryId, senseId, position, kind);
    public async Task SubmitUpdateSense(Guid entryId, Guid senseId, UpdateObjectInput<Sense> update) => await UpdateSense(entryId, senseId, update);
    public async Task SubmitCreateExampleSentence(Guid entryId, Guid senseId, ExampleSentence exampleSentence, BetweenPosition? position = null) => await CreateExampleSentence(entryId, senseId, exampleSentence, position);
    public async Task SubmitMoveExampleSentence(Guid entryId, Guid senseId, Guid exampleSentenceId, BetweenPosition position, MoveKind kind = MoveKind.Reorder) => await MoveExampleSentence(entryId, senseId, exampleSentenceId, position, kind);
    public async Task SubmitUpdateExampleSentence(Guid entryId, Guid senseId, Guid exampleSentenceId, UpdateObjectInput<ExampleSentence> update) => await UpdateExampleSentence(entryId, senseId, exampleSentenceId, update);
    public async Task SubmitUpdatePartOfSpeech(Guid id, UpdateObjectInput<PartOfSpeech> update) => await UpdatePartOfSpeech(id, update);
    public async Task SubmitUpdatePicture(Guid entryId, Guid senseId, Guid pictureId, UpdateObjectInput<Picture> update) => await UpdatePicture(entryId, senseId, pictureId, update);
    public async Task SubmitCreatePicture(Guid entryId, Guid senseId, Picture picture, BetweenPosition? position = null) => await CreatePicture(entryId, senseId, picture, position);
    public async Task SubmitMovePicture(Guid entryId, Guid senseId, Guid pictureId, BetweenPosition position, MoveKind kind = MoveKind.Reorder) => await MovePicture(entryId, senseId, pictureId, position, kind);
    public async Task SubmitUpdatePublication(Guid id, UpdateObjectInput<Publication> update) => await UpdatePublication(id, update);
    public async Task SubmitUpdateSemanticDomain(Guid id, UpdateObjectInput<SemanticDomain> update) => await UpdateSemanticDomain(id, update);
    public async Task SubmitUpdateComplexFormType(Guid id, UpdateObjectInput<ComplexFormType> update) => await UpdateComplexFormType(id, update);
    #endregion

    private string TypeToLinkedFolder(string mimeType)
    {
        return mimeType switch
        {
            { } s when s.StartsWith("audio/") => AudioVisualFolder,
            { } s when s.StartsWith("video/") => AudioVisualFolder,
            { } s when s.StartsWith("image/") => PicturesFolder,
            _ => "Others"
        };
    }
}
