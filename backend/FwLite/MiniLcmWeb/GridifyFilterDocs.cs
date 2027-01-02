using System.Linq.Expressions;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.OpenApi;
using MiniLcm.Filtering;
using MiniLcm.Models;

namespace MiniLcmWeb;

/// <summary>
/// Describes the <c>gridifyFilter</c> query parameter in the OpenAPI document: syntax, and the filterable fields
/// read from <see cref="EntryFilter.NewMapper{T}"/> so the list can't drift from what the server accepts.
/// </summary>
public static class GridifyFilterDocs
{
    /// <summary>
    /// Field names as they are written in a filter, with <c>[ws]</c> on fields that need a writing system
    /// and <c>[field id]</c> on custom fields.
    /// </summary>
    public static IReadOnlyList<string> Fields { get; } = EntryFilter.NewMapper(new FieldListProvider())
        .GetCurrentMaps()
        .Select(map => map.To.Parameters.Count > 1 ? $"{map.From}[{(CustomFieldFilter.IsPath(map.From) ? "field id" : "ws")}]" : map.From)
        .ToArray();

    // after Fields: static initializers run in order, and this one reads Fields
    public static string Description { get; } = BuildDescription();

    public const string SearchDescription =
        "Text to look for in headwords, lexeme forms, citation forms and glosses.";

    /// <summary>
    /// Describes any <c>search</c> and <c>gridifyFilter</c> parameter of the builder's operations.
    /// </summary>
    public static TBuilder WithQueryParameterDocs<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder
    {
        return builder.AddOpenApiOperationTransformer((operation, _, _) =>
        {
            foreach (var parameter in operation.Parameters ?? [])
            {
                if (parameter is not Microsoft.OpenApi.OpenApiParameter openApiParameter) continue;
                if (string.Equals(parameter.Name, "gridifyFilter", StringComparison.OrdinalIgnoreCase))
                    openApiParameter.Description = Description;
                else if (string.Equals(parameter.Name, "search", StringComparison.OrdinalIgnoreCase))
                    openApiParameter.Description = SearchDescription;
            }
            return Task.CompletedTask;
        });
    }

    private static string BuildDescription()
    {
        var description = new StringBuilder("""
            Filters entries with a [Gridify](https://alirezanet.github.io/Gridify/guide/filtering) expression, e.g. `Senses.SemanticDomains.Code^5.2` or `LexemeForm[en]#di*ban,MorphType=Root`.

            - Fields marked `[ws]` hold text and take a writing system id, e.g. `LexemeForm[en]` or `Senses.Gloss[fr]`.
            - `CustomFields` hold text in any writing system and take the id of the custom field, e.g. `Senses.CustomFields[<id>]#di*coast`. `=` finds those without text. A field whose texts aren't known, such as a date or a deleted one, matches nothing.
            - Text operators: `#*` contains, `#^` starts with, `#$` ends with, `#=` equals. They match case and diacritics. Put `i` after the `#` to ignore case, `d` to ignore diacritics (accents, tone marks), or `di` for both, e.g. `#i^` or `#di=`. In a URL, write `#` as `%23`.
            - A text field with no value: `LexemeForm[en]=`. With a value: `LexemeForm[en]!=`.
            - Several writing systems at once, with spaces between: `Senses.Definition[en fr]=` finds entries with a sense whose definition has no text in either, `Senses.Definition[en fr]!=` those with one that has some. Text operators look at each text. Other comparisons take one writing system.
            - Other fields: `=` equals, `!=` not equals, `^` starts with, `!^` does not start with, `<` `>` `<=` `>=`.
            - Combine with `,` (and) and `|` (or), group with `( )`.
            - Escape `( ) , | \` in values with a backslash, `/i` at the end of a value as `\/i`, and `#` in a value as `\#`. A value that starts with `=`, `!`, `^`, `$`, `<`, `>` or `*` needs that character escaped too.
            - Gridify's `=*`, `^`, `$`, their negations `!*`, `!^`, `!$`, and `/i` are not reliable on text: depending on the project type they ignore the case of ASCII letters only.
            - A text operator never matches a field with no value, and can't be used on a field that isn't text.
            - Collection fields (`Senses`, `Senses.SemanticDomains`, `Senses.ExampleSentences`, `PublishIn`, …) match empty with `=null` or `=[]`, and non-empty with `!=null`.
            - Only examples with a sentence (or a recording) count: `Senses.ExampleSentences=null` finds senses without one, and `Senses.ExampleSentences.Translations=null` finds sentences without the text of a translation.
            - `Senses.ExampleSentences.ExistingSentence[ws]` is `Senses.ExampleSentences.Sentence[ws]` for only the examples that have a sentence in some writing system, so `=` finds those that lack this one.
            - `Senses.ExampleSentences.SentenceTranslation[ws]` is `Senses.ExampleSentences.Translations.Text[ws]` for only the examples that have a sentence, so `=` finds sentences without a translation.
            - Ids are GUIDs, e.g. `Senses.PartOfSpeechId=<id>` (`Senses.PartOfSpeechId=` for senses with none) or `PublishIn.Id=<id>`. `MorphType` takes a morph type name, e.g. `MorphType=Root|MorphType=Stem`.

            Fields:
            """);
        description.AppendLine();
        foreach (var field in Fields) description.AppendLine($"- `{field}`");
        // the same text on every OS, or the committed OpenAPI schema drifts between machines
        return description.ToString().ReplaceLineEndings("\n");
    }

    /// <summary>
    /// Only to read field names from the mapper: no filter is ever compiled with these expressions.
    /// </summary>
    private sealed class FieldListProvider : EntryFilterMapProvider<Entry>
    {
        private static readonly Expression<Func<Entry, object?>> Field = e => null;
        private static readonly Expression<Func<Entry, string, object>> WsField = (e, ws) => "";

        public override Expression<Func<Entry, object?>> EntrySensesSemanticDomains => Field;
        public override Expression<Func<Entry, object?>> EntrySensesSemanticDomainsCode => Field;
        public override Expression<Func<Entry, object?>> EntrySensesSemanticDomainsId => Field;
        public override Expression<Func<Entry, object?>> EntrySensesExampleSentences => Field;
        public override Expression<Func<Entry, string, object>> EntrySensesExampleSentencesSentence => WsField;
        public override Expression<Func<Entry, object?>> EntrySensesExampleSentencesTranslations => Field;
        public override Expression<Func<Entry, string, object>> EntrySensesExampleSentencesExistingSentence => WsField;
        public override Expression<Func<Entry, string, object>> EntrySensesExampleSentencesSentenceTranslation => WsField;
        public override Expression<Func<Entry, string, object>> EntrySensesExampleSentencesTranslationsText => WsField;
        public override Expression<Func<Entry, string, object>> EntryCustomFields => WsField;
        public override Expression<Func<Entry, string, object>> EntrySensesCustomFields => WsField;
        public override Expression<Func<Entry, string, object>> EntrySensesExampleSentencesCustomFields => WsField;
        public override Expression<Func<Entry, object?>> EntrySensesPictures => Field;
        public override Expression<Func<Entry, object?>> EntrySensesPartOfSpeechId => Field;
        public override Expression<Func<Entry, object?>> EntrySenses => Field;
        public override Expression<Func<Entry, string, object>> EntrySensesGloss => WsField;
        public override Expression<Func<Entry, string, object>> EntrySensesDefinition => WsField;
        public override Expression<Func<Entry, string, object>> EntryNote => WsField;
        public override Expression<Func<Entry, string, object>> EntryLexemeForm => WsField;
        public override Expression<Func<Entry, string, object>> EntryCitationForm => WsField;
        public override Expression<Func<Entry, string, object>> EntryLiteralMeaning => WsField;
        public override Expression<Func<Entry, object?>> EntryMorphType => Field;
        public override Expression<Func<Entry, object?>> EntryComplexFormTypes => Field;
        public override Expression<Func<Entry, object?>> EntryPublishIn => Field;
        public override Expression<Func<Entry, object?>> EntryPublishInId => Field;
        public override Expression<Func<Entry, object?>> EntryCommentThreads => Field;
        public override Expression<Func<Entry, object?>> EntryOpenCommentThreads => Field;
        public override Expression<Func<Entry, object?>> EntryUnreadComments => Field;
    }
}
