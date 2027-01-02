**Added in the forty-fifth batch** (two independent readings of batches forty-two and forty-three). **No migration, no model version, no change type.** The next batch still takes model version 11.

- **Cured, #427:** of two half-typed texts for the same thing, the older one was brought back and the later one deleted, if its window kept something else afterwards.
- **Test:** `drafts-killed` no longer looks for copies that are left while an open window still writes. It failed about half the time on a busy machine.

**Known limits** that the readers found, more in `lab-notes/lane1-january-2/readings.md`: a word with invisible characters around it keeps its old text in the search index of existing projects until it is edited. Moving a meaning to another word clears the default affix of a stem name that names its grammatical info, as before. A half-typed edit of a comment that is brought back hides a newer edit of it from the same author's other device.
