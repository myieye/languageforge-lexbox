namespace MiniLcm.Models;

/// <summary>The letters that the words of a project use in one writing system.</summary>
/// <param name="WordCount">How many words have a form in this writing system.</param>
/// <param name="Letters">The most used first.</param>
public record WordLetters(WritingSystemId WsId, int WordCount, LetterUse[] Letters);

/// <param name="Letter">In lower case and decomposed: a letter alone, or with one of its marks. "ɔ̃́" counts for ɔ, ɔ̃ and ɔ́.</param>
/// <param name="WordCount">How many words it occurs in.</param>
public record LetterUse(string Letter, int WordCount);
