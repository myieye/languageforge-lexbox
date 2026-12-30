# Did the combined app get slower on a large project?

December 30, 2026. Develop at a4187395b against claude/lab-batch24-final at ed81b7891.

## Short answer

**No, not as a whole.** Lists, searches, filters, scrolling, opening a word and the sync with FieldWorks take about as long as on develop. Receiving 1,000 changes takes less than half the time, and deleting a part of speech a second instead of 20. Two things did get noticeably slow, and both have a fix in a draft:

| | develop | combined | with the fix | |
| --- | --- | --- | --- | --- |
| Rename a word | 29 ms | 183 ms | 59 ms | #362, on #298 (with Harmony pull request 21) |
| Add a variant or component | 92 ms (component) | 118 and 102 ms | 9 and 18 ms | the same |
| "# to review" after each edit, with all words marked | | 2.2 s | 85 ms | #363, on #304 |

Processor time, medians. On a phone expect several times as much. Neither fix needs a migration.

**The 23 ms for adding a link** are one search through all snapshots for what refers to the word. That is older than our work. A component needs about two such searches, a variant three.

## How it was measured

- **The project is made up:** 21,887 words, 33,025 meanings, 37,960 examples, 1,792 domains, 2,445 component links, 3,541 comment threads, and a history of 41,314 commits with 162,983 changes. Made with develop: first in FieldWorks, then imported, then 40,000 commits by eight people, then synced. The other build got a copy that went through its upgrade.
- **A second copy** also has 1,000 variants, 15,000 reversal entries, two custom fields and 3,000 review marks, and a third has all words marked.
- **Order:** develop, combined, develop, combined, on fresh copies, 3 rounds of 5 repeats each (`N=5`), Release builds.
- **The machine was shared,** with a load between 5 and 30 on 4 cores. The combined build always came second in a pair, and at a high load its seconds were worse without more work being done. So trust the processor time. Example: the first opening took 3.0 s and 5.3 s under load, but 3.0 s and 3.3 s when measured again at a load of 5.

## Results

- **Database:** 333 MB becomes 357 MB with the upgrade, mostly the index for lookups. The extra contents bring it to 435 MB.
- **The upgrade itself** takes 76 to 84 s, once per project. It is meant to happen.
- **Memory:** the same within 6% for reading, editing and receiving changes (about 310 to 450 MB), and 1.5 to 1.7 GB for the sync with FieldWorks in both. FwLiteWeb with the extra contents took about 430 instead of 380 MB.
- **Renaming a part of speech** takes 2 s instead of 20 ms, because every word that has it follows now. That is wanted and rare.
- **A new example** takes 20 instead of 6 ms, because examples can be searched now. Nobody will notice.
- **The filter by part of speech takes 35 to 45 s on develop** and 60 ms in the combined app. It only happens in a project without SQLite's statistics, such as one that was imported and never downloaded; with them develop needs about 60 ms too.
- **SQLite's statistics** change nothing important in the combined app (one round with `ANALYZE`).

### Sync

| | develop | combined |
| --- | --- | --- |
| 1,000 received changes, newer than everything here | 14.1 s (14.0–14.9), 10.3 s processor | 5.7 s (3.7–5.9), 4.1 s processor |
| 1,000 received changes that go before the last 200 here | 10.4 s (9.3–14.4), 11.5 s processor | 4.7 s (4.5–7.7), 4.5 s processor |
| FieldWorks sync without changes, 3 rounds | 34.6 s (31.1–37.2) | 33.2 s (32.8–34.4) |
| FieldWorks sync with 50 changes on each side | 27.8 s (27.3–32.9) | 27.1 s (26.9–27.6) |

Applying only: nothing was sent over a network. The FieldWorks sync without changes includes starting .NET and reading the file.

### On the screen

FwLiteWeb in Chromium, 4 rounds, the page not slowed down. The combined app has the extra contents. "Edit" and "rename" end when the save is sent, not when it is stored.

| | develop, ms | combined, ms | .NET processor ms | calls |
| --- | --- | --- | --- | --- |
| open, first in the process | 5182 (4513–5479) | 5776 (5719–5827) | 4215 / 5435 | 22 / 35 |
| open again | 478 (372–567) | 512 (406–605) | 1050 / 1250 | 22 / 36 |
| scroll a page | 116 (90–143) | 98 (83–123) | 0 / 0 | 0 / 0 |
| scroll to the middle | 956 (917–1203) | 1030 (962–1131) | 1625 / 1500 | 2 / 4 |
| open a word | 454 (400–527) | 680 (476–928) | 1145 / 1235 | 10 / 12 |
| edit a gloss | 147 (128–195) | 191 (182–209) | 1140 / 995 | 5 / 8 |
| rename the word | 142 (125–172) | 204 (193–263) | 715 / 1135 | 7 / 14 |
| search mbo | 356 (345–394) | 391 (323–521) | 1125 / 1295 | 3 / 10 |

Opening a word fetches all domains in both; claude/open-faster and its neighbours have changed that since this batch.

## Left as it is

- **Deleting a word or meaning** still searches all snapshots, and so does the second half of a rename (the search table has no index by word). The same or faster than on develop.
- **A new or deleted meaning, a move or a link** still makes "# to review" read everything once, 2 s with all words marked. If that is felt, more kinds of change could be added to `EditsOfOneWord`, each with the question of whether it can move something between words. Custom field texts would be the next one; that change type isn't in #304.

## Not measured

Phones, Windows and Mac, a real server, a first download, an import, and deletes in a project where everything is linked. With the two fixes, the sync with FieldWorks was run once: the same number of changes as without them, 1,588 after the upgrade and then 50 and 50.

## Do it again

The program is `backend/FwLite/SpeedLab`; copy it into any other checkout to compare that. `SPEED_PARENT` needs a `lock.sh` (it runs its arguments) and the folder `speed` with these scripts; `build.sh` has the two checkouts.

1. `build.sh`, then `run.sh dev <folder> make import history fwsync remote counts vacuum` makes the project (about 15 minutes), and `run.sh ours <copy> upgrade vacuum` upgrades a copy.
2. `abab.sh 3 a open read edit`, then `table.py a`. Other phases: `sync-new`, `sync-late`, `extra`, `reviewall`; `fieldworks.sh` has the sync with FieldWorks.
3. `SQL=1 ONLY="rename a word" run.sh ours <folder> edit > trace.txt` prints every statement with SQLite's own time, and `tsum.py trace.txt` sums them up.
4. `screen.mjs` needs FwLiteWeb published to `app-dev` and `app-ours`, and a project in `data-dev` and `data-ours`.

## All numbers

"Processor" is the median for one call, all threads together. In brackets: the fastest single call and the slowest median of a run.

| | dev, ms | dev, processor ms | combined, ms | combined, processor ms | ratio | ratio processor |
| --- | --- | --- | --- | --- | --- | --- |
| open: the first in the process | 3013 (2889–3596) | 2844 | 5317 (4565–6300) | 3091 | 1.76 | 1.09 |
| open: again | 2.6 (2.0–2.7) | 2.5 | 6.7 (2.6–14.6) | 3.8 | 2.61 | 1.53 |
| phase:open | 3066 (2946–3656) | peak 257 MB, file 333 MB | 5678 (4657–6476) | peak 247 MB, file 357 MB | 1.85 |  |
| list: first 50 words | 77 (33–95) | 52 | 97 (60–126) | 56 | 1.25 | 1.07 |
| list: first 50 words, default filter of Lite | 53 (40–93) | 61 | 80 (51–102) | 58 | 1.51 | 0.95 |
| list: count, default filter of Lite | 6.6 (5.2–13.2) | 6.2 | 9.9 (5.2–13.8) | 6.8 | 1.52 | 1.08 |
| list: count | 1.0 (0.8–1.4) | 1.0 | 1.1 (0.7–1.3) | 1.1 | 1.07 | 1.07 |
| scroll: 50 words in the middle | 109 (88–162) | 108 | 165 (118–206) | 120 | 1.52 | 1.12 |
| scroll: the last 50 words | 154 (116–155) | 182 | 359 (181–359) | 223 | 2.32 | 1.23 |
| list: place of a word | 127 (88–144) | 135 | 288 (112–351) | 211 | 2.27 | 1.57 |
| search: one letter, best match | 292 (231–502) | 384 | 602 (346–676) | 464 | 2.06 | 1.21 |
| search: one letter, count | 211 (144–317) | 242 | 331 (175–342) | 223 | 1.57 | 0.92 |
| search: two letters, best match | 244 (201–334) | 275 | 482 (316–488) | 395 | 1.97 | 1.44 |
| search: two letters, count | 479 (182–568) | 360 | 469 (332–575) | 374 | 0.98 | 1.04 |
| search: three letters, best match | 335 (264–552) | 387 | 232 (129–296) | 187 | 0.69 | 0.48 |
| search: three letters, count | 271 (197–365) | 288 | 181 (90–190) | 123 | 0.67 | 0.43 |
| search: part of a word, best match | 20 (15.2–28) | 21 | 30 (16.7–34) | 21 | 1.45 | 0.99 |
| search: part of a word, count | 9.8 (4.5–32) | 8.6 | 16.3 (3.3–21) | 10.0 | 1.66 | 1.16 |
| search: nothing found, best match | 12.2 (8.5–15.4) | 9.3 | 12.3 (4.1–14.3) | 7.1 | 1.01 | 0.77 |
| search: nothing found, count | 10.6 (4.1–13.0) | 7.4 | 5.6 (2.6–9.3) | 5.3 | 0.53 | 0.71 |
| search: three letters, by headword | 278 (125–299) | 227 | 172 (126–182) | 117 | 0.62 | 0.52 |
| search: three letters, accents matter | 279 (146–283) | 210 | 245 (176–257) | 169 | 0.88 | 0.80 |
| filter: no domain, 50 words | 127 (80–186) | 125 | 232 (95–246) | 166 | 1.82 | 1.34 |
| filter: no domain, count | 96 (46–112) | 81 | 94 (42–125) | 69 | 0.99 | 0.86 |
| filter: no part of speech, 50 words | 134 (63–139) | 126 | 104 (58–112) | 86 | 0.78 | 0.69 |
| filter: no part of speech, count | 65 (40–125) | 84 | 93 (48–128) | 79 | 1.42 | 0.94 |
| filter: no publication, 50 words | 17.5 (14.2–23) | 13.5 | 24 (16.9–30) | 20 | 1.38 | 1.51 |
| filter: no publication, count | 9.0 (4.1–13.5) | 5.0 | 9.1 (4.4–15.7) | 7.7 | 1.01 | 1.52 |
| filter: no meaning, 50 words | 28 (23–39) | 25 | 30 (25–76) | 28 | 1.08 | 1.09 |
| filter: no meaning, count | 12.5 (9.2–21) | 13.5 | 12.5 (9.9–27) | 13.7 | 1.00 | 1.01 |
| filter: no example, 50 words | 238 (123–402) | 210 | 214 (154–286) | 191 | 0.90 | 0.91 |
| filter: no example, count | 161 (70–174) | 80 | 128 (78–166) | 133 | 0.80 | 1.66 |
| filter: no picture, 50 words |  |  | 162 (138–287) | 126 |  |  |
| filter: no picture, count |  |  | 47 (34–58) | 33 |  |  |
| filter: no translation, 50 words | 218 (151–264) | 181 | 214 (164–224) | 168 | 0.98 | 0.93 |
| filter: no translation, count | 159 (97–182) | 110 | 133 (110–152) | 114 | 0.84 | 1.04 |
| filter: domain, 50 words | 179 (105–246) | 132 | 158 (97–177) | 110 | 0.89 | 0.84 |
| filter: domain, count | 123 (112–207) | 113 | 139 (96–156) | 100 | 1.13 | 0.89 |
| filter: domain and below, 50 words | 157 (138–231) | 140 | 158 (97–207) | 113 | 1.01 | 0.81 |
| filter: domain and below, count | 136 (93–138) | 110 | 132 (78–147) | 96 | 0.97 | 0.88 |
| filter: part of speech, 50 words | 42781 (35253–48124) | 35385 | 71 (62–82) | 63 | 0.00 | 0.00 |
| filter: part of speech, count | 49610 (38660–49857) | 34798 | 45 (35–49) | 33 | 0.00 | 0.00 |
| filter: publication, 50 words | 73 (44–110) | 50 | 66 (51–69) | 55 | 0.90 | 1.09 |
| filter: publication, count | 25 (13.5–30) | 16.0 | 22 (16.6–26) | 17.2 | 0.87 | 1.08 |
| filter: comments, 50 words | 38 (19.7–38) | 21 | 49 (24–68) | 29 | 1.28 | 1.40 |
| filter: comments, count | 5.6 (4.3–15.9) | 5.1 | 11.9 (5.6–14.5) | 9.1 | 2.13 | 1.79 |
| filter: unread comments, 50 words | 20 (15.1–23) | 17.3 | 17.4 (15.9–30) | 17.3 | 0.85 | 1.00 |
| filter: unread comments, count | 26 (7.8–29) | 18.1 | 10.3 (9.9–10.9) | 10.3 | 0.40 | 0.57 |
| filter: open comments, 50 words | 54 (16.2–71) | 37 | 54 (22–55) | 40 | 1.00 | 1.10 |
| filter: open comments, count | 8.3 (5.1–9.5) | 6.7 | 10.6 (6.7–16.2) | 6.9 | 1.27 | 1.03 |
| filter: lexeme form contains, 50 words | 55 (32–59) | 43 | 61 (32–94) | 38 | 1.10 | 0.89 |
| filter: lexeme form contains, count | 32 (19.5–36) | 20 | 31 (24–33) | 19.8 | 0.98 | 0.98 |
| filter: gloss contains, 50 words | 116 (88–121) | 88 | 108 (85–130) | 83 | 0.93 | 0.94 |
| filter: gloss contains, count | 77 (69–104) | 71 | 66 (61–104) | 62 | 0.86 | 0.87 |
| filter: gloss equals, 50 words | 87 (59–112) | 62 | 82 (52–84) | 62 | 0.94 | 1.00 |
| filter: gloss equals, count | 90 (53–103) | 54 | 80 (43–87) | 56 | 0.89 | 1.03 |
| filter: lexeme form starts with, 50 words | 36 (28–43) | 28 | 38 (28–44) | 30 | 1.06 | 1.06 |
| filter: lexeme form starts with, count | 32 (24–34) | 21 | 23 (18.4–33) | 18.7 | 0.72 | 0.87 |
| filter: task: no gloss, 50 words | 106 (67–146) | 73 | 99 (74–115) | 71 | 0.93 | 0.98 |
| filter: task: no gloss, count | 84 (57–101) | 60 | 107 (65–111) | 65 | 1.27 | 1.09 |
| filter: task: no example sentence, 50 words | 233 (215–351) | 199 | 281 (225–354) | 233 | 1.21 | 1.17 |
| filter: task: no example sentence, count | 295 (198–303) | 206 | 252 (222–330) | 226 | 0.85 | 1.09 |
| word: open | 4.2 (2.4–13.5) | 3.2 | 5.3 (3.8–7.6) | 4.5 | 1.26 | 1.40 |
| word: open one with links | 4.1 (2.5–9.3) | 3.0 | 6.8 (3.6–8.1) | 4.2 | 1.66 | 1.40 |
| word: its comments | 0.5 (0.2–0.9) | 0.4 | 0.3 (0.2–0.3) | 0.3 | 0.65 | 0.72 |
| lists: all domains | 24 (14.7–32) | 16.1 | 19.4 (16.4–43) | 18.4 | 0.81 | 1.14 |
| comments: count of unread | 0.4 (0.1–0.6) | 0.3 | 0.3 (0.1–0.3) | 0.3 | 0.63 | 0.84 |
| history: of one word | 480 (217–533) | 334 | 172 (132–418) | 199 | 0.36 | 0.60 |
| export: all words | 3365 (2332–4027) | 2401 | 3307 (2660–4881) | 3023 | 0.98 | 1.26 |
| phase:read | 235076 (215928–263585) | peak 402 MB, file 333 MB | 70809 (57977–72798) | peak 411 MB, file 357 MB | 0.30 |  |
| edit: a gloss | 30 (18.4–34) | 14.6 | 29 (16.1–31) | 16.8 | 0.96 | 1.15 |
| edit: a note of the word | 33 (17.8–35) | 19.6 | 15.8 (8.9–16.7) | 9.8 | 0.48 | 0.50 |
| edit: rename a word | 30 (23–40) | 19.6 | 180 (114–297) | 144 | 5.99 | 7.35 |
| edit: rename a word with links | 29 (22–30) | 16.9 | 230 (157–331) | 215 | 7.95 | 12.70 |
| edit: new word | 90 (43–93) | 48 | 94 (59–121) | 63 | 1.05 | 1.31 |
| edit: new word with a homograph | 61 (45–90) | 36 | 68 (54–86) | 61 | 1.12 | 1.69 |
| edit: new meaning | 25 (18.5–31) | 14.3 | 37 (18.9–56) | 22 | 1.50 | 1.53 |
| edit: new example | 9.6 (6.2–14.0) | 5.7 | 24 (19.8–40) | 20 | 2.54 | 3.54 |
| edit: a domain | 17.2 (14.0–27) | 14.4 | 7.6 (6.0–12.5) | 5.9 | 0.44 | 0.41 |
| edit: a component link | 121 (57–136) | 110 | 85 (54–128) | 67 | 0.70 | 0.61 |
| edit: delete a meaning | 161 (71–182) | 120 | 58 (47–100) | 46 | 0.36 | 0.39 |
| edit: delete a word | 605 (298–679) | 491 | 398 (219–551) | 365 | 0.66 | 0.74 |
| edit: a comment | 11.1 (6.4–13.5) | 5.0 | 8.6 (5.1–11.8) | 5.3 | 0.78 | 1.04 |
| edit: rename a part of speech | 34 (33–41) | 18.8 | 2369 (1872–2799) | 1999 | 69.16 | 106.20 |
| edit: delete a part of speech | 22114 (21352–24050) | 14228 | 1338 (1120–1504) | 1099 | 0.06 | 0.08 |
| phase:edit | 33112 (29142–34260) | peak 426 MB, file 335 MB | 14830 (11277–17793) | peak 450 MB, file 361 MB | 0.45 |  |
| ours: letters |  |  | 67 (53–104) | 55 |  |  |
| ours: letters, default filter of Lite |  |  | 91 (59–124) | 74 |  |  |
| ours: by gloss, first 50 |  |  | 199 (119–260) | 153 |  |  |
| ours: by gloss, middle 50 |  |  | 240 (200–411) | 206 |  |  |
| ours: by gloss, count |  |  | 72 (48–104) | 55 |  |  |
| ours: by gloss, letters |  |  | 298 (171–325) | 214 |  |  |
| ours: morph type counts |  |  | 10.9 (5.1–12.3) | 6.9 |  |  |
| ours: search All, 50 words |  |  | 604 (411–609) | 425 |  |  |
| ours: search All, count |  |  | 18.7 (14.6–21) | 15.0 |  |  |
| ours: search AllOnly, 50 words |  |  | 189 (124–278) | 157 |  |  |
| ours: search AllOnly, count |  |  | 16.2 (11.8–18.4) | 14.2 |  |  |
| ours: word with its review |  |  | 8.7 (6.4–10.7) | 8.4 |  |  |
| ours: reviews of 50 words |  |  | 6.8 (5.2–12.3) | 6.8 |  |  |
| ours: any review marks |  |  | 0.1 (0.1–0.2) | 0.1 |  |  |
| ours: needs review, 50 words |  |  | 36 (31–39) | 35 |  |  |
| ours: reversal entries of a sense |  |  | 1.3 (0.8–1.6) | 0.9 |  |  |
| ours: reversal indexes |  |  | 0.5 (0.2–0.6) | 0.4 |  |  |
| ours: reversal index, ids |  |  | 0.7 (0.6–0.9) | 0.7 |  |  |
| ours: reversal index, search |  |  | 0.7 (0.6–0.9) | 0.7 |  |  |
| ours: a variant link |  |  | 112 (66–168) | 102 |  |  |
| ours: mark reviewed |  |  | 28 (15.7–34) | 18.4 |  |  |

### Edits, with the first fix

3 more rounds at a higher load. The ratio compares the last build with the first.

| | dev, ms | dev, processor ms | combined, ms | combined, processor ms | fix, ms | fix, processor ms | ratio | ratio processor |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| edit: a gloss | 36 (16.1–43) | 23 | 40 (28–52) | 30 | 40 (22–46) | 29 | 1.11 | 1.23 |
| edit: a note of the word | 32 (25–39) | 29 | 31 (25–39) | 23 | 42 (29–43) | 25 | 1.29 | 0.85 |
| edit: rename a word | 30 (24–36) | 28 | 204 (120–375) | 143 | 92 (52–96) | 61 | 3.06 | 2.15 |
| edit: rename a word with links | 41 (28–54) | 34 | 217 (132–260) | 196 | 108 (50–131) | 72 | 2.63 | 2.15 |
| edit: new word | 66 (46–71) | 53 | 103 (71–149) | 125 | 66 (48–100) | 67 | 0.99 | 1.27 |
| edit: new word with a homograph | 73 (48–81) | 52 | 92 (75–153) | 93 | 62 (43–84) | 99 | 0.85 | 1.88 |
| edit: new meaning | 35 (21–79) | 30 | 48 (35–75) | 47 | 60 (29–75) | 46 | 1.72 | 1.53 |
| edit: new example | 17.4 (9.6–37) | 13.3 | 53 (37–70) | 46 | 53 (25–56) | 43 | 3.08 | 3.23 |
| edit: a domain | 26 (19.2–38) | 21 | 23 (10.9–25) | 15.1 | 27 (15.8–30) | 20 | 1.07 | 0.98 |
| edit: a component link | 81 (54–218) | 84 | 111 (61–178) | 95 | 21 (15.6–31) | 17.2 | 0.25 | 0.20 |
| edit: delete a meaning | 76 (61–188) | 135 | 161 (50–203) | 125 | 103 (54–120) | 97 | 1.34 | 0.72 |
| edit: delete a word | 309 (130–368) | 357 | 333 (129–387) | 318 | 297 (144–397) | 253 | 0.96 | 0.71 |
| edit: a comment | 12.8 (5.9–13.3) | 8.3 | 11.4 (5.8–15.7) | 9.4 | 17.2 (8.2–23) | 9.9 | 1.35 | 1.19 |
| edit: rename a part of speech | 31 (17.7–33) | 24 | 2586 (1877–5250) | 2747 | 3826 (1906–5706) | 3251 | 125.08 | 135.14 |
| edit: delete a part of speech | 18288 (15192–22633) | 17661 | 1885 (1715–2418) | 1741 | 2326 (1512–2521) | 2009 | 0.13 | 0.11 |
| phase:edit | 32944 (32775–43338) | peak 373 MB, file 335 MB | 30431 (26088–39375) | peak 409 MB, file 361 MB | 28562 (18600–30501) | peak 404 MB, file 361 MB | 0.87 |  |
| ours: a variant link |  |  | 137 (62–229) | 123 | 14.1 (8.3–24) | 8.8 |  |  |
| ours: an edit, then the list of what needs review |  |  | 46 (22–95) | 29 | 45 (25–63) | 31 |  |  |
