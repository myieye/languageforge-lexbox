namespace MiniLcm.Models;

/// <summary>The letters that the words of a project use in one writing system.</summary>
/// <param name="WordCount">How many words have a form in this writing system.</param>
/// <param name="Letters">The most used first.</param>
public record WordLetters(WritingSystemId WsId, int WordCount, LetterUse[] Letters);

/// <param name="Letter">In lower case and decomposed, with or without marks. "ấ" counts for a, â and ấ.</param>
/// <param name="WordCount">How many words it occurs in.</param>
public record LetterUse(string Letter, int WordCount);
