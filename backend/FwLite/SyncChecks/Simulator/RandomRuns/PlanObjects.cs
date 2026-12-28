using MiniLcm.Models;

namespace SyncChecks.Simulator.RandomRuns;

/// <summary>
/// The objects of a plan. Their names are short, and an id follows from its name, so that a plan does the same every time:
/// e1 is an entry, s1 a sense, x1 an example sentence, p1 a part of speech and d1 a semantic domain.
/// </summary>
public static class PlanObjects
{
    public const string EntryClass = "LexEntry";
    public const string SenseClass = "LexSense";
    public const string ExampleClass = "LexExampleSentence";
    public const string PartOfSpeechClass = "PartOfSpeech";
    /// <summary>The link that makes one entry a component of another</summary>
    public const string ComponentClass = "LexEntryRef";

    private static readonly (char Letter, string Class, string IdStart)[] Kinds =
    [
        ('e', EntryClass, "e0000000"), ('s', SenseClass, "5e000000"), ('x', ExampleClass, "ec000000"), ('p', PartOfSpeechClass, "b0000000"), ('d', "CmSemanticDomain", "d0000000"),
    ];

    public static Guid Id(string name) => new($"{KindOf(name).IdStart}-0000-4000-8000-{int.Parse(name[1..]):D12}");

    /// <summary>What the log calls an object. The class comes first, because findings only mention that.</summary>
    public static string LogName(string name) => $"{KindOf(name).Class} {name}";

    public static string LogName(string className, Guid id)
    {
        var text = id.ToString();
        return Kinds.FirstOrDefault(kind => kind.Class == className && text.StartsWith(kind.IdStart)) is { IdStart: not null } known
            ? $"{className} {known.Letter}{int.Parse(text[^12..])}"
            : $"{className} {id}";
    }

    /// <summary>The name in a plan</summary>
    public static string PlanName(string logName) => logName.Split(' ')[1];

    private static (char Letter, string Class, string IdStart) KindOf(string name) => Kinds.Single(kind => kind.Letter == name[0]);

    /// <summary>Two parts of speech, two semantic domains, and three small entries, so that people get in each other's way.</summary>
    public static async Task CreateStart(MiniLcm.IMiniLcmApi api)
    {
        await api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = "seh", Name = "Sena", Abbreviation = "seh", Font = "Charis", Type = WritingSystemType.Vernacular });
        foreach (var analysis in new[] { "en", "pt" })
            await api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = analysis, Name = analysis, Abbreviation = analysis, Font = "Charis", Type = WritingSystemType.Analysis });
        foreach (var name in new[] { "p1", "p2" }) await api.CreatePartOfSpeech(new PartOfSpeech { Id = Id(name), Name = { ["en"] = name } });
        foreach (var name in new[] { "d1", "d2" }) await api.CreateSemanticDomain(new SemanticDomain { Id = Id(name), Name = { ["en"] = name }, Code = name });
        for (var entry = 1; entry <= 3; entry++)
        {
            await api.CreateEntry(NewEntry($"e{entry}", $"start {entry}") with
            {
                Senses =
                [
                    NewSense($"s{2 * entry - 1}", "start", NewExample($"x{2 * entry - 1}", "start"), NewExample($"x{2 * entry}", "start")),
                    NewSense($"s{2 * entry}", "start"),
                ],
            });
        }
    }

    public static Entry NewEntry(string name, string lexemeForm) => new() { Id = Id(name), LexemeForm = { ["seh"] = lexemeForm } };

    public static Sense NewSense(string name, string gloss, params ExampleSentence[] examples) => new() { Id = Id(name), Gloss = { ["en"] = gloss }, ExampleSentences = [.. examples] };

    public static ExampleSentence NewExample(string name, string sentence) => new() { Id = Id(name), Sentence = { ["seh"] = new RichString(sentence, "seh") } };
}
