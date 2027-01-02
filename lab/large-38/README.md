# Six speed fixes with 40,000 words, January 1 (lab, never merge)

Before: b6ecc7fd7. After: cddf0b04d. Release builds, made-up data: 42,000 words, 64,000 meanings, 43,000 commits, 319,000 changes, 725 MB. Each run on a fresh copy, before and after in turns. Other work ran on the same machine, so only differences above about 15% mean something.

- `gen.sh` makes the project, `ab.sh` runs the phases, `table.py` prints `results.txt`: the lowest and the middle time in ms, `mb` for the log.
- `Program.patch` adds to `lab/speed-34/Program.cs.txt`: `six`, `saves`, `syncentries` (times), `rebuild` (the log after an upgrade), `dump` and `histories` (the results as hashes).
- **Same results:** the hashes of `dump` are the same before and after, also once 1,000 changes have arrived: pages joined, by headword and best match, A to Z and Z to A, six searches, letters, and the history of 300 words.

| | Before | After |
| --- | --- | --- |
| Log left after an upgrade's rebuild | 512 MB | 0 |
| History of a word | 298 ms | 14 |
| Save a gloss | 39 ms | 18 |
| New word | 60 ms | 48 |
| Page in the middle, at the end, in the middle from Z to A | 115, 157, 183 ms | 96, 116, 117 |
| First two pages | 72 ms | 77, not a real difference |
| Letters | 122 ms after every edit | 102 ms, only when the list moves or they are opened |
| Compare all words in a FieldWorks sync, twice in each sync | 7.4 s | 0.9 |
