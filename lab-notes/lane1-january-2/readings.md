# Independent readings, January 2

Two agents read commits that only their authors had read, at 64d1ff642.

**Cured:** #427 brought back the older of two texts for the same thing, and deleted the later one, if its window kept something else afterwards (a52cdec7a, also on #427).

**Known limits, not cured:**

- **Search (eac94216b):** a word with invisible characters around it keeps its old text in the search index of existing projects until it is edited or the index is built again. A suffix `ingo` with U+200B isn't found with `-ing`, but with `-i` and `ing`. Emptying the index in the next migration would cure it.
- **Moving a meaning to another word** clears the default affix of a stem name that names its grammatical info, in the FieldWorks file. It was so before batch forty-three. LibLCM and FieldWorks' own move do the same, so it isn't ours to change.
- **Letter filter:** if a citation form holds only invisible characters, FieldWorks projects don't fall back to the lexeme form, CRDT projects do.
- **Comment edits:** cured in batch forty-six: a note shows the newer text, and saving looks once more first. Left: two devices that both save offline end with the later edit, without a message, and half-typed text from before this version gets no note.
- **Log (#428, from reading):** ASP.NET still logs request addresses, which can hold a search term after a reload of the reversal view. Names of media files are logged when saving one fails.

**Tests that miss planted bugs:** the old trim in the index text, grammatical info that other grammatical info uses, and for #432 that a field being typed in stays in sight above a message.

**Found right:** 5a41c7cfc in six more scenarios, sorting and ranking against FieldWorks projects, counting of LibLCM's users of grammatical info.
