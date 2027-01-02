using System.Globalization;
using System.Reflection;
using MiniLcm.Culture;
using MiniLcm.Exceptions;
using MiniLcm.Models;
using SIL.Extensions;
using SIL.LCModel;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Core.WritingSystems;
using SIL.LCModel.DomainServices;
using StringExtensions = MiniLcm.Culture.StringExtensions;

namespace FwDataMiniLcmBridge.Api;

internal static class LcmHelpers
{
    internal static string? LexEntryHeadword(this ILexEntry entry, int ws, bool applyMorphTokens = true)
    {
        var citationForm = entry.CitationForm.get_String(ws)?.Text?.Trim(WhitespaceChars);

        if (!string.IsNullOrEmpty(citationForm)) return citationForm;

        var lexemeForm = entry.LexemeFormOA?.Form.get_String(ws)?.Text?.Trim(WhitespaceChars);

        if (string.IsNullOrEmpty(lexemeForm) || !applyMorphTokens) return lexemeForm;

        var morphType = entry.LexemeFormOA?.MorphTypeRA;
        var leading = morphType?.Prefix ?? "";
        var trailing = morphType?.Postfix ?? "";
        return (leading + lexemeForm + trailing).Trim(WhitespaceChars);
    }

    /// <summary>
    /// The senses and subsenses, each once and only in its own entry. A FLEx file can list one twice, also in an entry that it was moved out of.
    /// Liblcm keeps that, until FLEx Bridge splits the file for the next Send/Receive. One that its own entry doesn't list is read where it is listed.
    /// </summary>
    internal static IEnumerable<ILexSense> SensesOnce(this ILexEntry entry) =>
        entry.AllSenses.Where(sense => sense.Entry == entry || sense.Entry?.AllSenses.Contains(sense) != true).Distinct();

    internal static IEnumerable<(ICmObject Owner, int Flid, ILcmOwningSequence<ILexSense> Senses)> SenseLists(LcmCache cache) =>
    [
        .. cache.ServiceLocator.GetInstance<ILexEntryRepository>().AllInstances().Select(e => ((ICmObject)e, LexEntryTags.kflidSenses, e.SensesOS)),
        .. cache.ServiceLocator.GetInstance<ILexSenseRepository>().AllInstances().Select(s => ((ICmObject)s, LexSenseTags.kflidSenses, s.SensesOS)),
    ];

    /// <summary>Leaves only the first listing in the sense's owner. Does nothing if the owner doesn't list it.</summary>
    internal static void ListOnce(this ILexSense sense)
    {
        var lists = SenseLists(sense.Cache).Where(list => list.Senses.Contains(sense)).ToArray();
        var own = lists.SingleOrDefault(list => list.Owner == sense.Owner).Senses;
        if (own is null) return;
        var index = own.IndexOf(sense);
        foreach (var (owner, flid, senses) in lists)
        {
            // Liblcm's public ways to take a sense out of a list delete it, or list it somewhere else
            var unlist = owner.GetType().GetMethod("RemoveOwnee", BindingFlags.Instance | BindingFlags.NonPublic)!;
            for (var extra = senses.Count(s => s == sense) - (senses == own ? 1 : 0); extra > 0; extra--)
                unlist.Invoke(owner, [flid, sense]);
        }
        own.Insert(index, sense);
    }

    /// <summary>What a link calls an entry: its headword in the first vernacular writing system that has one, like QueryLinkName does for CRDT projects</summary>
    internal static string LexEntryHeadwordOrUnknown(this ILexEntry entry)
    {
        var writingSystems = entry.Cache.ServiceLocator.WritingSystems;
        return writingSystems.CurrentVernacularWritingSystems.Concat(writingSystems.VernacularWritingSystems)
            .Where(ws => !entry.Cache.GetWritingSystemId(ws.Handle).IsAudio)
            .Select(ws => entry.LexEntryHeadword(ws.Handle))
            .FirstOrDefault(headword => !string.IsNullOrEmpty(headword)) ?? Entry.UnknownHeadword;
    }

    internal static bool SearchHeadWord(this ILexEntry entry, string value, bool matchDiacritics)
    {
        foreach (var ws in entry.Cache.ServiceLocator.WritingSystems.VernacularWritingSystems)
        {
            //audio writing systems hold a media-file reference, not searchable text
            if (entry.Cache.GetWritingSystemId(ws.Handle).IsAudio) continue;
            var headword = entry.HeadWordForWs(ws.Handle);
            if (headword is null) continue;
            var text = headword.Text;
            if (string.IsNullOrEmpty(text)) continue;
            if (text.ContainsDiacriticMatch(value, matchDiacritics)) return true;
        }
        return false;
    }

    /// <summary>With the marker of their type, because the list of allomorphs shows "im-", not "im".</summary>
    internal static bool SearchAllomorphs(this ILexEntry entry, string value, bool matchDiacritics)
    {
        return entry.AlternateFormsOS.Any(form => form.Form.SearchValue(entry.Cache, value, matchDiacritics, form.MorphTypeRA));
    }

    internal static bool SearchValue(this ITsMultiString multiString, LcmCache cache, string value, bool matchDiacritics, IMoMorphType? morphType = null)
    {
        for (var i = 0; i < multiString.StringCount; i++)
        {
            var tsString = multiString.GetStringFromIndex(i, out var ws);
            if (cache.GetWritingSystemId(ws).IsAudio) continue;
            if (string.IsNullOrEmpty(tsString.Text)) continue;
            var text = morphType is null ? tsString.Text : morphType.Prefix + tsString.Text + morphType.Postfix;
            if (text.ContainsDiacriticMatch(value, matchDiacritics))
            {
                return true;
            }
        }
        return false;
    }

    /// <inheritdoc cref="StringExtensions.GlossMatchRank"/>
    internal static int? GlossMatchRank(this ITsMultiString gloss, LcmCache cache, string query, bool matchDiacritics)
    {
        int? best = null;
        for (var i = 0; i < gloss.StringCount; i++)
        {
            var text = gloss.GetStringFromIndex(i, out var ws).Text;
            if (string.IsNullOrEmpty(text) || cache.GetWritingSystemId(ws).IsAudio) continue;
            if (StringExtensions.GlossMatchRank(text, query, matchDiacritics) is { } rank && !(rank >= best)) best = rank;
        }
        return best;
    }

    internal static readonly char[] WhitespaceChars =
    [
        '\u0009', // Tab
        '\u000A', // Line Feed
        '\u000D', // Carriage Return
        '\u0020', // Space
        '\u00A0', // Non-breaking Space
        '\u2002', // En Space
        '\u2003', // Em Space
        '\u2004', // Three-Per-Em Space
        '\u2005', // Four-Per-Em Space
        '\u2006', // Six-Per-Em Space
        '\u2007', // Figure Space
        '\u2008', // Punctuation Space
        '\u2009', // Thin Space
        '\u200A', // Hair Space
        '\u200B', // Zero Width Space
        '\u200C', // Zero Width Non-Joiner
        '\u200D', // Zero Width Joiner
        '\u200E', // Left-to-Right Mark
        '\u200F',  // Right-to-Left Mark
        '\u2028', // Line Separator
        '\u2029', // Paragraph Separator
        '\u202F', // Narrow No-Break Space
        '\u205F', // Medium Mathematical Space
        '\u3000',  // Ideographic Space
        '\uFEFF', // Zero Width No-Break Space / BOM
    ];

    internal static readonly char[] WhitespaceAndFormattingChars =
    [
        .. WhitespaceChars,
        '\u0640', // Arabic Tatweel
    ];

    internal static MorphTypeKind FromLcmMorphType(IMoMorphType? morphType)
    {
        var lcmMorphTypeId = morphType?.Id.Guid;

        return lcmMorphTypeId switch
        {
            null => MorphTypeKind.Unknown,
            // Can't switch on Guids since they're not compile-type constants, but thankfully pattern matching works
            Guid g when g == MoMorphTypeTags.kguidMorphBoundRoot => MorphTypeKind.BoundRoot,
            Guid g when g == MoMorphTypeTags.kguidMorphBoundStem => MorphTypeKind.BoundStem,
            Guid g when g == MoMorphTypeTags.kguidMorphCircumfix => MorphTypeKind.Circumfix,
            Guid g when g == MoMorphTypeTags.kguidMorphClitic => MorphTypeKind.Clitic,
            Guid g when g == MoMorphTypeTags.kguidMorphEnclitic => MorphTypeKind.Enclitic,
            Guid g when g == MoMorphTypeTags.kguidMorphInfix => MorphTypeKind.Infix,
            Guid g when g == MoMorphTypeTags.kguidMorphParticle => MorphTypeKind.Particle,
            Guid g when g == MoMorphTypeTags.kguidMorphPrefix => MorphTypeKind.Prefix,
            Guid g when g == MoMorphTypeTags.kguidMorphProclitic => MorphTypeKind.Proclitic,
            Guid g when g == MoMorphTypeTags.kguidMorphRoot => MorphTypeKind.Root,
            Guid g when g == MoMorphTypeTags.kguidMorphSimulfix => MorphTypeKind.Simulfix,
            Guid g when g == MoMorphTypeTags.kguidMorphStem => MorphTypeKind.Stem,
            Guid g when g == MoMorphTypeTags.kguidMorphSuffix => MorphTypeKind.Suffix,
            Guid g when g == MoMorphTypeTags.kguidMorphSuprafix => MorphTypeKind.Suprafix,
            Guid g when g == MoMorphTypeTags.kguidMorphInfixingInterfix => MorphTypeKind.InfixingInterfix,
            Guid g when g == MoMorphTypeTags.kguidMorphPrefixingInterfix => MorphTypeKind.PrefixingInterfix,
            Guid g when g == MoMorphTypeTags.kguidMorphSuffixingInterfix => MorphTypeKind.SuffixingInterfix,
            Guid g when g == MoMorphTypeTags.kguidMorphPhrase => MorphTypeKind.Phrase,
            Guid g when g == MoMorphTypeTags.kguidMorphDiscontiguousPhrase => MorphTypeKind.DiscontiguousPhrase,
            // Non-canonical Guids should not be guessed, but be mapped to Unknown
            _ => MorphTypeKind.Unknown,
        };
    }

    internal static Guid? ToLcmMorphTypeId(MorphTypeKind morphType)
    {
        return morphType switch
        {
            MorphTypeKind.BoundRoot => MoMorphTypeTags.kguidMorphBoundRoot,
            MorphTypeKind.BoundStem => MoMorphTypeTags.kguidMorphBoundStem,
            MorphTypeKind.Circumfix => MoMorphTypeTags.kguidMorphCircumfix,
            MorphTypeKind.Clitic => MoMorphTypeTags.kguidMorphClitic,
            MorphTypeKind.Enclitic => MoMorphTypeTags.kguidMorphEnclitic,
            MorphTypeKind.Infix => MoMorphTypeTags.kguidMorphInfix,
            MorphTypeKind.Particle => MoMorphTypeTags.kguidMorphParticle,
            MorphTypeKind.Prefix => MoMorphTypeTags.kguidMorphPrefix,
            MorphTypeKind.Proclitic => MoMorphTypeTags.kguidMorphProclitic,
            MorphTypeKind.Root => MoMorphTypeTags.kguidMorphRoot,
            MorphTypeKind.Simulfix => MoMorphTypeTags.kguidMorphSimulfix,
            MorphTypeKind.Stem => MoMorphTypeTags.kguidMorphStem,
            MorphTypeKind.Suffix => MoMorphTypeTags.kguidMorphSuffix,
            MorphTypeKind.Suprafix => MoMorphTypeTags.kguidMorphSuprafix,
            MorphTypeKind.InfixingInterfix => MoMorphTypeTags.kguidMorphInfixingInterfix,
            MorphTypeKind.PrefixingInterfix => MoMorphTypeTags.kguidMorphPrefixingInterfix,
            MorphTypeKind.SuffixingInterfix => MoMorphTypeTags.kguidMorphSuffixingInterfix,
            MorphTypeKind.Phrase => MoMorphTypeTags.kguidMorphPhrase,
            MorphTypeKind.DiscontiguousPhrase => MoMorphTypeTags.kguidMorphDiscontiguousPhrase,
            MorphTypeKind.Unknown => null,
            _ => null,
        };
    }

    internal static void ContributeExemplars(ITsMultiString multiString, IReadOnlyDictionary<int, HashSet<char>> wsExemplars)
    {
        for (var i = 0; i < multiString.StringCount; i++)
        {
            var tsString = multiString.GetStringFromIndex(i, out var ws);
            if (string.IsNullOrEmpty(tsString.Text)) continue;
            var value = tsString.Text.AsSpan().Trim(WhitespaceAndFormattingChars);
            if (!value.IsEmpty && wsExemplars.TryGetValue(ws, out var exemplars))
            {
                //some cases the first character is not a prefix.
                if (CultureInfo.InvariantCulture.CompareInfo.IsPrefix(value, value[0..1], CompareOptions.IgnoreCase))
                    exemplars.Add(char.ToUpperInvariant(value[0]));
            }
        }
    }

    internal static WritingSystemId GetWritingSystemId(this LcmCache cache, int ws)
    {
        return cache.ServiceLocator.WritingSystemManager.Get(ws).Id;
    }

    internal static CoreWritingSystemDefinition? TryGetCoreWritingSystem(this LcmCache cache, WritingSystemId wsId, WritingSystemType type)
    {
        var wsContainer = cache.ServiceLocator.WritingSystems;
        var writingSystemsOfType = type switch
        {
            WritingSystemType.Analysis => wsContainer.AnalysisWritingSystems,
            WritingSystemType.Vernacular => wsContainer.VernacularWritingSystems,
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
        };
        if (wsId == default) return writingSystemsOfType.FirstOrDefault();
        return writingSystemsOfType.FirstOrDefault(ws => ws.Id == wsId);
    }

    internal static CoreWritingSystemDefinition GetCoreWritingSystem(this LcmCache cache, WritingSystemId wsId, WritingSystemType? type = null)
    {
        if (type is not null)
        {
            return TryGetCoreWritingSystem(cache, wsId, type.Value)
                ?? throw NotFoundException.ForWs(wsId, type.Value);
        }

        if (wsId == default)
        {
            throw new ArgumentException("Cannot look up default writing system ID when type is not specified", nameof(wsId));
        }

        if (!cache.ServiceLocator.WritingSystemManager.TryGet(wsId.Code, out var lcmWs))
        {
            throw NotFoundException.ForWs(wsId);
        }

        return lcmWs ?? throw NotFoundException.ForWs(wsId);
    }

    internal static int GetWritingSystemHandle(this LcmCache cache, WritingSystemId wsId, WritingSystemType? type = null)
    {
        var ws = GetCoreWritingSystem(cache, wsId, type);
        return ws.Handle;
    }

    internal static string PickText(this ICmObject obj, ITsMultiString multiString, string ws)
    {
        var wsHandle = obj.Cache.GetWritingSystemHandle(ws);
        return multiString.get_String(wsHandle)?.Text ?? string.Empty;
    }

    /// <summary>Has text in any writing system.</summary>
    internal static bool HasText(ITsMultiString multiString)
    {
        return Enumerable.Range(0, multiString.StringCount)
            .Any(i => !string.IsNullOrWhiteSpace(multiString.GetStringFromIndex(i, out _)?.Text));
    }

    internal static IMoForm CreateLexemeForm(this LcmCache cache, MorphTypeKind morphType)
    {
        return
            morphType.IsAffix()
            ? cache.ServiceLocator.GetInstance<IMoAffixAllomorphFactory>().Create()
            : cache.ServiceLocator.GetInstance<IMoStemAllomorphFactory>().Create();
    }

    internal static ILexEntry CreateEntry(this LcmCache cache, Guid id, MorphTypeKind morphType)
    {
        var lexEntry = cache.ServiceLocator.GetInstance<ILexEntryFactory>().Create(id,
            cache.ServiceLocator.GetInstance<ILangProjectRepository>().Singleton.LexDbOA);
        var form = SetLexemeForm(lexEntry, morphType, cache);
        if (morphType is MorphTypeKind.Infix or MorphTypeKind.InfixingInterfix) AddDefaultPosition((IMoAffixAllomorph)form, cache);
        return lexEntry;
    }

    /// <summary>The same as liblcm's HandleInfix, which can't be called from outside. FLEx's parser skips an infix without a position.</summary>
    private static void AddDefaultPosition(IMoAffixAllomorph infix, LcmCache cache)
    {
        const string afterFirstConsonant = "/#[C]_";
        var environments = cache.LangProject.PhonologicalDataOA.EnvironmentsOS;
        var environment = environments.FirstOrDefault(e =>
            e.StringRepresentation?.Text is { } text && string.Concat(text.Where(c => !char.IsWhiteSpace(c))) == afterFirstConsonant);
        if (environment is null)
        {
            environment = cache.ServiceLocator.GetInstance<IPhEnvironmentFactory>().Create();
            environments.Add(environment);
            environment.StringRepresentation = TsStringUtils.MakeString(afterFirstConsonant, cache.DefaultVernWs);
            environment.Name.set_String(cache.DefaultAnalWs, "After stem-initial consonant");
            environment.Description.set_String(cache.DefaultAnalWs, "Default infix position environment");
        }
        infix.PositionRS.Add(environment);
    }

    /// <summary>
    /// The same as liblcm's CreateCircumfix, which needs a sense and replaces the lexeme form. FLEx's parser reads only the two parts.
    /// A text without two parts, which FLEx refuses, gives none.
    /// </summary>
    internal static void AddCircumfixParts(ILexEntry circumfix, LcmCache cache)
    {
        circumfix.LexemeFormOA.IsAbstract = true;
        IMoForm? leftForm = null, rightForm = null;
        foreach (var ws in cache.ServiceLocator.WritingSystems.CurrentVernacularWritingSystems)
        {
            // a recording holds the name of its file, which has a period too
            if (cache.GetWritingSystemId(ws.Handle).IsAudio) continue;
            var text = circumfix.LexemeFormOA.Form.get_String(ws.Handle).Text?.Trim();
            if (string.IsNullOrEmpty(text) || !StringServices.GetCircumfixLeftAndRightParts(cache,
                    TsStringUtils.MakeString(text, ws.Handle), out var left, out var right)) continue;
            leftForm ??= AddCircumfixPart(circumfix, left, MoMorphTypeTags.kguidMorphPrefix, cache);
            rightForm ??= AddCircumfixPart(circumfix, right, MoMorphTypeTags.kguidMorphSuffix, cache);
            leftForm.Form.set_String(ws.Handle, MorphServices.EnsureNoMarkers(left, cache));
            rightForm.Form.set_String(ws.Handle, MorphServices.EnsureNoMarkers(right, cache));
        }
    }

    private static IMoForm AddCircumfixPart(ILexEntry circumfix, string text, Guid defaultType, LcmCache cache)
    {
        var part = cache.ServiceLocator.GetInstance<IMoAffixAllomorphFactory>().Create();
        circumfix.AlternateFormsOS.Add(part);
        var type = MorphServices.FindMorphType(cache, ref text, out _);
        var isInfix = type.Guid == MoMorphTypeTags.kguidMorphInfix;
        part.MorphTypeRA = isInfix ? type : cache.ServiceLocator.GetInstance<IMoMorphTypeRepository>().GetObject(defaultType);
        if (isInfix) AddDefaultPosition(part, cache);
        return part;
    }

    internal static IMoForm SetLexemeForm(ILexEntry lexEntry, MorphTypeKind morphType, LcmCache cache)
    {
        lexEntry.LexemeFormOA = cache.CreateLexemeForm(morphType);
        //must be done after the IMoForm is set on the LexemeForm property
        // Unknown stays without a morph type, like an entry that FLEx's Collect Words creates from a meaning alone
        if (ToLcmMorphTypeId(morphType) is { } lcmMorphType)
            lexEntry.LexemeFormOA.MorphTypeRA = cache.ServiceLocator.GetInstance<IMoMorphTypeRepository>().GetObject(lcmMorphType);
        return lexEntry.LexemeFormOA;
    }

    internal static string GetSemanticDomainCode(ICmSemanticDomain semanticDomain)
    {
        var abbr = semanticDomain.Abbreviation;
        // UiString can be null even though there is an abbreviation available
        var code = abbr.UiString ?? abbr.BestVernacularAnalysisAlternative.Text;
        // LCM uses "***" as the missing-string marker when Abbreviation is empty
        return code is null or "***" ? string.Empty : code;
    }

    internal static void SetString(this ITsMultiString multiString, FwDataMiniLcmApi api, WritingSystemId ws, string value)
    {
        var writingSystemHandle = api.GetWritingSystemHandle(ws);
        if (!ws.IsAudio)
        {
            multiString.set_String(writingSystemHandle, TsStringUtils.MakeString(value, writingSystemHandle));
        }
        else
        {
            // An empty value is a clear, not a media reference (a clear can arrive as an empty string,
            // not only as a remove) — clear the field rather than trying to resolve it as a MediaUri.
            if (string.IsNullOrEmpty(value))
            {
                multiString.set_String(writingSystemHandle, null);
                return;
            }
            // An unresolvable audio reference resolves to null — skip the field rather than crash
            // commonly happens when a media file has not yet been uploaded.
            var mediaPath = api.FromMediaUri(value);
            if (mediaPath is null) return;
            var tsString = TsStringUtils.MakeString(mediaPath, writingSystemHandle);
            multiString.set_String(writingSystemHandle, tsString);
        }
    }
    internal static void SetString(this ITsMultiString multiString, FwDataMiniLcmApi api, WritingSystemId ws, RichString value)
    {
        var writingSystemHandle = api.GetWritingSystemHandle(ws);
        if (!ws.IsAudio)
        {
            multiString.set_String(writingSystemHandle,
                RichTextMapping.ToTsString(value, id => api.GetWritingSystemHandle(id)));
        }
        else
        {
            // An empty value is a clear, not a media reference — clear the field (see the string overload).
            if (value.IsEmpty || string.IsNullOrEmpty(value.GetPlainText()))
            {
                multiString.set_String(writingSystemHandle, null);
                return;
            }
            // An unresolvable audio reference resolves to null — skip the field rather than crash
            // commonly happens when a media file has not yet been uploaded.
            var mediaPath = api.FromMediaUri(value.GetPlainText());
            if (mediaPath is null) return;
            var tsString = TsStringUtils.MakeString(mediaPath, writingSystemHandle);
            multiString.set_String(writingSystemHandle, tsString);
        }
    }

    //mostly a copy of method in SIL.FieldWorks.FwCoreDlgs.FwWritingSystemSetupModel
    internal static void AddOrMoveInList(
        ICollection<CoreWritingSystemDefinition> allWritingSystems,
        int desiredIndex,
        CoreWritingSystemDefinition workingWs
    )
    {
        if (desiredIndex < 0) throw new ArgumentOutOfRangeException(nameof(desiredIndex), desiredIndex, "desiredIndex must be >= 0");

        // copy original contents into a list
        var updatedList = new List<CoreWritingSystemDefinition>(allWritingSystems);
        var ws = updatedList.Find(listItem =>
        {
            if (ReferenceEquals(listItem, workingWs)) return true;
            var workingTag = string.IsNullOrEmpty(workingWs.Id) ? workingWs.LanguageTag : workingWs.Id;
            var listItemTag = string.IsNullOrEmpty(listItem.Id) ? listItem.LanguageTag : listItem.Id;
            return string.Equals(listItemTag, workingTag);
        });

        if (ws != null)
        {
            updatedList.Remove(ws);
        }

        if (desiredIndex > updatedList.Count)
        {
            updatedList.Add(workingWs);
        }
        else
        {
            updatedList.Insert(desiredIndex, workingWs);
        }

        allWritingSystems.Clear();
        allWritingSystems.AddRange(updatedList);
    }
}
