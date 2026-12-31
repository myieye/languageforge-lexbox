# Speed of batch 29 with 21,900 words, beside develop and batch 27 (lab, never merge)

December 31, 2026. Develop a4187395b, batch 27 0937bfb64, batch 29 cf71a9d75. Release builds, a made-up project (21,887 words, 33,025 meanings, 41,314 commits), a fresh copy for each run, the builds take turns.

**Result: no slowdown that is clearly larger than the noise between batch 27 and 29, so nothing was changed.** But the noise was large, so a slowdown below about a third would not have been seen in most rows.

**The machine was busy,** with a load of 11 to 37 on 4 cores. Seconds of the same build differ by up to 3 times, processor time by up to about a third. That is what the table shows: medians of processor time, in brackets the seconds or milliseconds on the clock (fastest single call to slowest median). All rows are in `results/tables.md`.

| | rounds | develop | batch 27 | batch 29 |
| --- | --- | --- | --- | --- |
| Open the project, first in the process | 3 | 2.8 s (3.9–4.3) | 2.8 s (3.4–5.6) | 2.6 s (3.6–5.0) |
| First 50 words | 3 | 61 ms (63–105) | 66 (35–202) | 45 (51–78) |
| 50 words in the middle | 3 | 176 ms (155–242) | 143 (76–226) | 131 (87–256) |
| Search, one letter | 3 | 356 ms (265–605) | 394 (256–578) | 457 (449–839) |
| Search, three letters | 3 | 281 ms (152–516) | 169 (102–277) | 153 (99–466) |
| Open a word, as the editor does | 5 | 7 ms (4–17) | 13 (7–36) | 17 (7–42) |
| Save a gloss | 5 | 34 ms (23–82) | 66 (40–124) | 63 (37–191) |
| Save a gloss that may be refused (#399) | 5 | 51 ms (26–90) | 68 (33–121) | 79 (42–167) |
| The same in a word with 5 meanings | 5 | 51 ms (25–93) | 56 (25–98) | 69 (29–126) |
| 100 words of a list: look up, then add | 5 | 8.5 s (8.2–14.0) | 7.4 (5.6–11.9) | 7.8 (4.9–14.1) |
| Receive 1,000 newer changes | 5 | 9.5 s (10–15) | 2.9 (3.2–6.1) | 3.0 (3.6–5.6) |
| Receive 1,000 older changes | 4 | 11.4 s (14–18) | 3.5 (3.8–5.4) | 3.6 (3.7–5.1) |
| FieldWorks sync, no changes | 2 | 37 and 42 s | 48 and 51 | 42 and 52 |
| FieldWorks sync, 50 edits on each side | 2 | 33 and 35 s | 30 and 37 | 36 and 37 |
| FieldWorks sync, about 2,000 edits in FieldWorks and 1,000 in FW Lite, with 100 merges and 500 meanings put first | 1, 2, 2 | 89 s | 86 and 92 | 107 and 91 |

Between batch 27 and 29 the code for lists, search, opening a word and receiving changes is the same. So the rows for those show how much is noise: up to about a third.

- **#399:** the row "may be refused" only uses the check in batch 29; develop and 27 make an ordinary save there. It costs one more read of the word and a comparison, about 10 ms or less here. Within the noise.
- **#391 and #370:** the large sync has 100 merged words that were edited in FW Lite too. Batch 29 writes 34 more changes to FieldWorks there, the texts that were lost before. #391 reads all words of FW Lite once more, but only when something was merged in FieldWorks.
- **Opening and saving a word is slower than on develop,** by about 6 to 10 ms and 30 ms. Batch 27 had that too. Opening asks two more questions of the database, for the links to variants (`SQL=1`); a save opens the word again.
- **On the screen** (FwLiteWeb in Chromium, develop and 27 three times, 29 twice) all steps overlap: open the project 4.0–5.7, 3.8–7.9 and 4.7–5.0 s, open a word 257–475, 372–772 and 393–763 ms, search 304–330, 246–346 and 298–328 ms.
- **Renaming a part of speech** took 2.7 and 5.5 s instead of 20 ms, as every word that has it follows. Known and wanted.
- **Memory** at its peak is about the same: 370 to 530 MB for reading, editing and receiving changes, 1.5 to 1.9 GB for a sync with FieldWorks.
- **Other edits** (rename, new word, links, deletes) had only one round, see the tables.

Not measured: phones, a real server, a first download, Mercurial.

`word` and `fwlarge` are new in the program. The other scripts are those of claude/lab-speed-december-30, for three builds.
