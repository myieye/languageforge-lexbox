**Added in the forty-sixth batch** (two known limits that were worse than they looked). **No migration, no model version, no change type.** The next batch still takes model version 11.

- **Cured, in releases 1 and 2 too:** a FieldWorks file can list a meaning twice. Who deleted such a meaning in FW Lite, or the word that it had been moved out of, mostly got a FieldWorks file that no later sync could read, or lost that meaning from its real word. Merging such words had the same fault. Now the extra listings go first. Other files aren't touched.
- **Cured:** a half-typed change of a comment no longer replaces a newer text from the author's other device without a word. A note shows the other text to copy.

**Known limits:** the cure calls a method of LibLCM that isn't public, because there is no other way; the tests notice if it goes. A meaning that only another word lists can't be deleted by itself in FW Lite: the sync stops before it saves anything. Two devices that both save a comment offline end with the later text, without a message.
