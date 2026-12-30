using System.Globalization;
using System.Text;
using MiniLcm.Models;

namespace MiniLcm.Culture;

/// <summary>Counts in how many words of each writing system a letter occurs, anywhere in the word.</summary>
public class LetterCounter
{
    // More than any alphabet or syllabary needs. Chinese writing has thousands.
    internal const int MaxLetters = 500;

    private class Counts
    {
        public int Words;
        public readonly Dictionary<string, int> Letters = [];
    }

    private readonly Dictionary<WritingSystemId, Counts> _writingSystems = [];
    private readonly HashSet<string> _inWord = [];

    public void AddWord(MultiString lexemeForm, MultiString citationForm)
    {
        foreach (var ws in lexemeForm.Values.Keys.Union(citationForm.Values.Keys))
        {
            if (!ws.IsAudio) AddWord(ws, $"{lexemeForm[ws]} {citationForm[ws]}");
        }
    }

    private void AddWord(WritingSystemId writingSystem, string forms)
    {
        if (string.IsNullOrWhiteSpace(forms)) return;
        _inWord.Clear();
        AddLetters(forms);

        if (!_writingSystems.TryGetValue(writingSystem, out var counts))
            _writingSystems[writingSystem] = counts = new Counts();
        counts.Words++;
        foreach (var letter in _inWord)
            counts.Letters[letter] = counts.Letters.GetValueOrDefault(letter) + 1;
    }

    private void AddLetters(string forms)
    {
        string? letter = null;
        foreach (var rune in forms.ToLowerInvariant().Normalize(NormalizationForm.FormD).EnumerateRunes())
        {
            if (IsMark(rune))
            {
                if (letter is null) continue;
                letter += rune;
                _inWord.Add(letter);
                continue;
            }
            letter = IsLetter(rune) ? rune.ToString() : null;
            if (letter is not null) _inWord.Add(letter);
        }
    }

    private static bool IsMark(Rune rune) => Rune.GetUnicodeCategory(rune)
        is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;

    /// <summary>Many orthographies write a consonant with a curly quote.</summary>
    private static bool IsLetter(Rune rune) => Rune.IsLetter(rune) || rune.Value is '\u2018' or '\u2019';

    public WordLetters[] GetResult() =>
    [
        .._writingSystems.Select(ws => new WordLetters(ws.Key,
            ws.Value.Words,
            [
                ..ws.Value.Letters
                    .OrderByDescending(l => l.Value)
                    .ThenBy(l => l.Key, StringComparer.Ordinal)
                    .Take(MaxLetters)
                    .Select(l => new LetterUse(l.Key, l.Value))
            ]))
    ];
}
