using System.Text.Encodings.Web;
using System.Text.Json;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.KernelInterfaces;
using SyncChecks.Checks;
using static SyncChecks.Twins.TwinObjects;

namespace SyncChecks.Twins;

/// <summary>
/// What a project holds, as one line for each object and property: <c>s4 gloss en</c> is <c>ab</c>. Without what is worked out from the rest,
/// such as headwords, homograph numbers and links seen from the other end. So it can be told in advance what a step has to make of it.
/// </summary>
public static class TwinFacts
{
    private static readonly JsonSerializerOptions PlainJson = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <param name="plain">Texts without their formatting, and without what <see cref="Read"/> can't tell</param>
    public static Dictionary<string, string> Of(IEnumerable<Entry> entries, bool plain = false)
    {
        var facts = new Dictionary<string, string>();
        foreach (var entry in entries)
        {
            var e = Name(entry.Id) ?? $"{entry.Id}";
            facts[$"{e} morph"] = $"{entry.MorphType}".ToLowerInvariant();
            Plain(e, "lexeme", entry.LexemeForm);
            Plain(e, "citation", entry.CitationForm);
            Rich(e, "literal", entry.LiteralMeaning);
            Rich(e, "note", entry.Note);
            facts[$"{e} publications"] = Set(entry.PublishIn.Select(p => p.Id));
            facts[$"{e} types"] = Set(entry.ComplexFormTypes.Select(t => t.Id));
            facts[$"{e} components"] = List(entry.Components.Select(c => c.ComponentSenseId ?? c.ComponentEntryId));
            facts[$"{e} variantof"] = Set(entry.VariantOf.Select(v => v.MainSenseId ?? v.MainEntryId));
            foreach (var link in entry.VariantOf)
            {
                var main = Name(link.Ends().TargetId);
                facts[$"{e} varianttypes {main}"] = Set(link.Types.Select(t => t.Id));
                facts[$"{e} varianthidden {main}"] = $"{link.HideMinorEntry}";
                Rich(e, $"variantcomment {main}", link.Comment);
            }
            if (!plain) Custom(e, entry);
            facts[$"{e} senses"] = List(entry.Senses.Select(s => s.Id));
            foreach (var sense in entry.Senses)
            {
                var s = Name(sense.Id) ?? $"{sense.Id}";
                Plain(s, "gloss", sense.Gloss);
                Rich(s, "definition", sense.Definition);
                facts[$"{s} pos"] = sense.PartOfSpeechId is { } pos ? Name(pos) ?? $"{pos}" : "";
                facts[$"{s} domains"] = Set(sense.SemanticDomains.Select(d => d.Id));
                facts[$"{s} examples"] = List(sense.ExampleSentences.Select(x => x.Id));
                facts[$"{s} pictures"] = List(sense.Pictures.Select(c => c.Id));
                foreach (var picture in sense.Pictures) Rich(Name(picture.Id)!, "caption", picture.Caption);
                if (!plain) Custom(s, sense);
                foreach (var example in sense.ExampleSentences)
                {
                    var x = Name(example.Id) ?? $"{example.Id}";
                    Rich(x, "sentence", example.Sentence);
                    Text(x, "reference", example.Reference);
                    facts[$"{x} translations"] = Set(example.Translations.Select(t => t.Id));
                    foreach (var translation in example.Translations) Rich(Name(translation.Id) ?? $"{translation.Id}", "text", translation.Text);
                    if (!plain) Custom(x, example);
                }
            }
        }
        return facts;

        void Plain(string owner, string field, MultiString texts)
        {
            foreach (var (ws, text) in texts.Values) Add($"{owner} {field} {ws}", text);
        }
        void Rich(string owner, string field, RichMultiString texts)
        {
            foreach (var (ws, text) in texts) Text(owner, $"{field} {ws}", text);
        }
        void Text(string owner, string field, RichString? text)
        {
            if (!string.IsNullOrEmpty(text?.GetPlainText())) Add($"{owner} {field}", plain ? text.GetPlainText() : JsonSerializer.Serialize(text, PlainJson));
        }
        void Custom(string owner, IHasCustomFields item)
        {
            foreach (var (field, texts) in item.CustomFields?.Texts ?? []) Rich(owner, $"custom {field}", texts);
        }
        void Add(string key, string text)
        {
            if (text.Length > 0) facts[key] = text.Normalize();
        }
    }

    /// <summary>
    /// The same from the objects of liblcm, without the FwData bridge. Both sides are read through MiniLcm, and what the bridge writes in the wrong place it could read there too.
    /// </summary>
    public static Dictionary<string, string> Read(LcmCache cache)
    {
        var facts = new Dictionary<string, string>();
        var manager = cache.ServiceLocator.WritingSystemManager;
        var publications = cache.LangProject.LexDbOA.PublicationTypesOA.PossibilitiesOS;
        foreach (var entry in cache.ServiceLocator.GetInstance<ILexEntryRepository>().AllInstances())
        {
            var e = Name(entry.Guid) ?? $"{entry.Guid}";
            facts[$"{e} morph"] = entry.LexemeFormOA?.MorphTypeRA?.Name.get_String(manager.Get("en").Handle).Text.Replace(" ", "") ?? "unknown";
            if (entry.LexemeFormOA is { } lexeme) Texts(e, "lexeme", lexeme.Form);
            Texts(e, "citation", entry.CitationForm);
            Texts(e, "literal", entry.LiteralMeaning);
            Texts(e, "note", entry.Comment);
            facts[$"{e} publications"] = Set(publications.Except(entry.DoNotPublishInRC).Select(p => p.Guid));
            var complexForms = entry.EntryRefsOS.Where(r => r.RefType == LexEntryRefTags.krtComplexForm).ToArray();
            // FLEx can have several refs with the same type, and a merge keeps those of both words. Not one ref with a type twice
            var types = complexForms.SelectMany(r => r.ComplexEntryTypesRS).Select(t => t.Guid);
            facts[$"{e} types"] = Set(complexForms.Any(r => r.ComplexEntryTypesRS.Distinct().Count() < r.ComplexEntryTypesRS.Count) ? types : types.Distinct());
            // Proposed: a word keeps the link to a sense that was moved into it, and the bridge doesn't show it as long as the sense is there, like FwLite
            facts[$"{e} components"] = List(complexForms.SelectMany(r => r.ComponentLexemesRS).Where(c => c is not ILexSense own || own.Entry != entry).Select(c => c.Guid));
            facts[$"{e} variantof"] = Set(entry.EntryRefsOS.Where(r => r.RefType == LexEntryRefTags.krtVariant).SelectMany(r => r.ComponentLexemesRS).Where(c => c is not ILexSense own || own.Entry != entry).Select(c => c.Guid));
            // FieldWorks can have several refs to one word, and the bridge reads the first
            foreach (var link in entry.EntryRefsOS.Where(r => r.RefType == LexEntryRefTags.krtVariant).Reverse())
            {
                foreach (var component in link.ComponentLexemesRS.Where(c => c is not ILexSense own || own.Entry != entry))
                {
                    var main = Name(component.Guid);
                    facts[$"{e} varianttypes {main}"] = Set(link.VariantEntryTypesRS.Select(t => t.Guid));
                    facts[$"{e} varianthidden {main}"] = $"{link.HideMinorEntry != 0}";
                    Texts(e, $"variantcomment {main}", link.Summary);
                }
            }
            facts[$"{e} senses"] = List(entry.SensesOS.Select(s => s.Guid));
            foreach (var sense in entry.SensesOS)
            {
                var s = Name(sense.Guid) ?? $"{sense.Guid}";
                Texts(s, "gloss", sense.Gloss);
                Texts(s, "definition", sense.Definition);
                var pos = sense.MorphoSyntaxAnalysisRA switch
                {
                    IMoStemMsa stem => stem.PartOfSpeechRA,
                    IMoInflAffMsa inflection => inflection.PartOfSpeechRA,
                    IMoDerivAffMsa derivation => derivation.ToPartOfSpeechRA,
                    IMoUnclassifiedAffixMsa affix => affix.PartOfSpeechRA,
                    _ => null,
                };
                facts[$"{s} pos"] = pos is null ? "" : Name(pos.Guid) ?? $"{pos.Guid}";
                facts[$"{s} domains"] = Set(sense.SemanticDomainsRC.Select(d => d.Guid));
                facts[$"{s} pictures"] = List(sense.PicturesOS.Select(c => c.Guid));
                foreach (var picture in sense.PicturesOS) Texts(Name(picture.Guid) ?? $"{picture.Guid}", "caption", picture.Caption);
                facts[$"{s} examples"] = List(sense.ExamplesOS.Select(x => x.Guid));
                foreach (var example in sense.ExamplesOS)
                {
                    var x = Name(example.Guid) ?? $"{example.Guid}";
                    Texts(x, "sentence", example.Example);
                    Add($"{x} reference", example.Reference);
                    facts[$"{x} translations"] = Set(example.TranslationsOC.Select(t => t.Guid));
                    foreach (var translation in example.TranslationsOC) Texts(Name(translation.Guid) ?? $"{translation.Guid}", "text", translation.Translation);
                }
            }
        }
        return facts;

        void Texts(string owner, string field, ITsMultiString texts)
        {
            for (var i = 0; i < texts.StringCount; i++) Add($"{owner} {field} {manager.Get(Ws(texts, i, out var text)).Id}", text);
        }
        static int Ws(ITsMultiString texts, int at, out ITsString text)
        {
            text = texts.GetStringFromIndex(at, out var ws);
            return ws;
        }
        void Add(string key, ITsString? text)
        {
            if (!string.IsNullOrEmpty(text?.Text)) facts[key] = text.Text.Normalize();
        }
    }

    public static IReadOnlyList<Finding> Compare(FindingKind kind, string when, Dictionary<string, string> expected, Dictionary<string, string> actual, out string details)
    {
        string[] wrong = [.. expected.Keys.Union(actual.Keys).Where(key => expected.GetValueOrDefault(key) != actual.GetValueOrDefault(key)).Order(StringComparer.Ordinal)];
        details = string.Join('\n', wrong.Select(key => $"{key}: expected '{expected.GetValueOrDefault(key)}', found '{actual.GetValueOrDefault(key)}'"));
        return [.. wrong.Select(What).CountBy(w => w).Select(w => new Finding(kind, $"{when}: {w.Key}", w.Value))];

        string What(string key)
        {
            var words = key.Split(' ');
            return $"{words[0][0]} {words[1]} ({(!expected.ContainsKey(key) ? "extra" : !actual.ContainsKey(key) ? "missing" : "changed")})";
        }
    }

    private static string List(IEnumerable<Guid> ids) => string.Join(' ', ids.Select(id => Name(id) ?? $"{id}"));
    private static string Set(IEnumerable<Guid> ids) => string.Join(' ', ids.Select(id => Name(id) ?? $"{id}").Order(StringComparer.Ordinal));
}
