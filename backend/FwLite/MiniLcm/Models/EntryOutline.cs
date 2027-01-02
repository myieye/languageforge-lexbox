namespace MiniLcm.Models;

/// <summary>
/// The part of an entry that can make it look like another one. Small enough to read a whole project at once.
/// </summary>
public record EntryOutline(Guid Id, MultiString LexemeForm, MultiString CitationForm, MorphTypeKind MorphType, SenseOutline[] Senses);

public record SenseOutline(MultiString Gloss, Guid? PartOfSpeechId);
