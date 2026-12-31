using System.Linq.Expressions;
using MiniLcm.Models;

namespace MiniLcm.Filtering;

public abstract class EntryFilterMapProvider<T>
{
    public abstract Expression<Func<T, object?>> EntrySensesSemanticDomains { get; }
    public abstract Expression<Func<T, object?>> EntrySensesSemanticDomainsCode { get; }
    public virtual Func<string, object>? EntrySensesSemanticDomainsConverter { get; } = null;
    //Only examples with a sentence count: FieldWorks makes empty ones easily, and people don't see them as examples.
    //A sentence is any text that isn't blank, in any writing system, so a recording is one too.
    public abstract Expression<Func<T, object?>> EntrySensesExampleSentences { get; }
    public abstract Expression<Func<T, string, object>> EntrySensesExampleSentencesSentence { get; }
    //EntrySensesExampleSentencesSentence, but only for examples that have a sentence in some writing system,
    //so "=" means that it lacks this one
    public abstract Expression<Func<T, string, object>> EntrySensesExampleSentencesExistingSentence { get; }
    //only for examples that have a sentence. Translations without text don't count
    public abstract Expression<Func<T, object?>> EntrySensesExampleSentencesTranslations { get; }
    public virtual Func<string, object>? EntrySensesExampleSentencesTranslationsConverter { get; } = null;
    //EntrySensesExampleSentencesTranslationsText, but only for examples that have a sentence in some writing system,
    //so "=" means there is a sentence left to translate
    public abstract Expression<Func<T, string, object>> EntrySensesExampleSentencesSentenceTranslation { get; }
    //one value per example sentence: its non-empty translations in the writing system, joined with TranslationSeparator,
    //so "=" means none has text and "contains" can't match across two translations
    public const string TranslationSeparator = "";
    public abstract Expression<Func<T, string, object>> EntrySensesExampleSentencesTranslationsText { get; }
    public abstract Expression<Func<T, object?>> EntrySensesPartOfSpeechId { get; }
    public abstract Expression<Func<T, object?>> EntrySenses { get; }
    public abstract Expression<Func<T, string, object>> EntrySensesGloss { get; }
    public abstract Expression<Func<T, string, object>> EntrySensesDefinition { get; }

    //we're forcing the return type to be non null, otherwise there will be errors in Gridify if we return null.
    public abstract Expression<Func<T, string, object>> EntryNote { get; }
    public abstract Expression<Func<T, string, object>> EntryLexemeForm { get; }
    public abstract Expression<Func<T, string, object>> EntryCitationForm { get; }
    public abstract Expression<Func<T, string, object>> EntryLiteralMeaning { get; }
    public abstract Expression<Func<T, object?>> EntryMorphType { get; }
    public abstract Expression<Func<T, object?>> EntryComplexFormTypes { get; }
    public virtual Func<string, object>? EntryComplexFormTypesConverter { get; } = null;
    public abstract Expression<Func<T, object?>> EntryPublishIn { get; }
    public abstract Expression<Func<T, object?>> EntryPublishInId { get; }
    public virtual Func<string, object>? EntryPublishInConverter { get; } = null;
    public abstract Expression<Func<T, object?>> EntryCommentThreads { get; }
    public abstract Expression<Func<T, object?>> EntryOpenCommentThreads { get; }
    public abstract Expression<Func<T, object?>> EntryUnreadComments { get; }

}
