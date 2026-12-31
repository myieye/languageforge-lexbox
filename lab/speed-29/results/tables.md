## read

| | rel, ms | rel, processor ms | mid, ms | mid, processor ms | new, ms | new, processor ms | batch 29 : develop | processor |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| open: the first in the process | 3924 (3878–4297) | 2810 | 4139 (3392–5638) | 2793 | 3597 (3556–4969) | 2566 | 0.92 | 0.91 |
| open: again | 3.0 (2.4–8.9) | 2.7 | 5.9 (1.8–6.0) | 2.6 | 2.9 (1.5–4.6) | 1.9 | 0.97 | 0.72 |
| phase:open | 4054 (3954–4370) | peak 255 MB, file 333 MB | 4243 (3464–5786) | peak 274 MB, file 357 MB | 3647 (3611–5061) | peak 244 MB, file 357 MB | 0.90 |  |
| list: first 50 words | 89 (63–105) | 61 | 103 (35–202) | 66 | 62 (51–78) | 45 | 0.70 | 0.74 |
| list: first 50 words, default filter of Lite | 100 (67–100) | 82 | 94 (41–106) | 62 | 86 (57–93) | 63 | 0.86 | 0.77 |
| list: count, default filter of Lite | 11.0 (6.5–12.2) | 6.7 | 9.0 (5.8–12.8) | 5.6 | 6.4 (4.5–6.7) | 5.0 | 0.58 | 0.75 |
| list: count | 1.1 (0.9–1.5) | 1.1 | 0.7 (0.5–1.1) | 0.7 | 0.7 (0.5–0.9) | 0.6 | 0.64 | 0.58 |
| scroll: 50 words in the middle | 241 (155–242) | 176 | 192 (76–226) | 143 | 143 (87–256) | 131 | 0.59 | 0.74 |
| scroll: the last 50 words | 390 (234–424) | 268 | 302 (108–337) | 187 | 260 (141–276) | 230 | 0.67 | 0.86 |
| list: place of a word | 276 (124–352) | 186 | 190 (102–238) | 134 | 145 (92–238) | 120 | 0.52 | 0.65 |
| search: one letter, best match | 499 (265–605) | 356 | 546 (256–578) | 394 | 610 (449–839) | 457 | 1.22 | 1.29 |
| search: one letter, count | 308 (146–341) | 246 | 333 (147–573) | 321 | 426 (257–477) | 317 | 1.39 | 1.29 |
| search: two letters, best match | 474 (189–555) | 404 | 567 (215–721) | 429 | 485 (297–522) | 387 | 1.02 | 0.96 |
| search: two letters, count | 452 (298–595) | 365 | 448 (100–550) | 375 | 443 (172–521) | 365 | 0.98 | 1.00 |
| search: three letters, best match | 319 (152–516) | 281 | 276 (102–277) | 169 | 220 (99–466) | 153 | 0.69 | 0.55 |
| search: three letters, count | 217 (104–378) | 152 | 117 (42–143) | 89 | 109 (61–130) | 76 | 0.50 | 0.50 |
| search: part of a word, best match | 20 (8.9–27) | 17.9 | 23 (11.1–35) | 21 | 35 (19.3–41) | 21 | 1.73 | 1.15 |
| search: part of a word, count | 8.2 (3.3–13.9) | 8.1 | 10.2 (3.8–19.6) | 8.4 | 15.9 (3.3–24) | 7.8 | 1.94 | 0.96 |
| search: nothing found, best match | 8.2 (4.2–15.9) | 8.0 | 12.3 (3.8–14.1) | 8.5 | 16.6 (3.7–19.9) | 8.6 | 2.03 | 1.08 |
| search: nothing found, count | 7.4 (2.7–9.0) | 7.2 | 3.0 (2.2–7.6) | 2.5 | 3.0 (2.3–13.9) | 3.0 | 0.41 | 0.42 |
| search: three letters, by headword | 245 (117–274) | 181 | 130 (73–158) | 105 | 144 (70–193) | 116 | 0.59 | 0.64 |
| search: three letters, accents matter | 272 (111–320) | 209 | 190 (97–236) | 170 | 169 (94–228) | 130 | 0.62 | 0.62 |
| word: open | 6.6 (1.8–11.2) | 3.6 | 6.5 (3.3–7.2) | 3.6 | 7.8 (3.2–15.5) | 4.0 | 1.18 | 1.11 |
| word: open one with links | 2.0 (1.7–3.1) | 2.0 | 7.0 (3.4–7.7) | 3.6 | 6.8 (3.1–11.3) | 3.5 | 3.46 | 1.76 |
| history: of one word | 287 (180–287) | 212 | 347 (248–347) | 258 | 435 (320–435) | 324 | 1.52 | 1.53 |
| phase:read | 28348 (26960–31316) | peak 447 MB, file 333 MB | 27069 (21068–30683) | peak 449 MB, file 357 MB | 27894 (23132–30870) | peak 449 MB, file 357 MB | 0.98 |  |

## word

| | rel, ms | rel, processor ms | mid, ms | mid, processor ms | new, ms | new, processor ms | batch 29 : develop | processor |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| word: open | 7.0 (3.9–17.1) | 7.0 | 16.9 (7.0–36) | 12.6 | 23 (6.6–42) | 17.0 | 3.21 | 2.45 |
| word: save a gloss | 47 (23–82) | 34 | 116 (40–124) | 66 | 78 (37–191) | 63 | 1.66 | 1.84 |
| word: save a gloss, may be refused | 68 (26–90) | 51 | 108 (33–121) | 68 | 104 (42–167) | 79 | 1.52 | 1.55 |
| word with 5 meanings: save a gloss | 54 (29–110) | 47 | 76 (26–128) | 59 | 75 (28–146) | 59 | 1.39 | 1.24 |
| word with 5 meanings: save a gloss, may be refused | 72 (25–93) | 51 | 83 (25–98) | 56 | 88 (29–126) | 69 | 1.22 | 1.34 |
| word: add a meaning and an example | 63 (19.4–88) | 43 | 76 (25–102) | 53 | 74 (25–109) | 52 | 1.18 | 1.21 |
| word: put a new meaning between two | 41 (13.4–69) | 32 | 52 (17.0–66) | 36 | 49 (15.3–78) | 34 | 1.21 | 1.08 |
| word list: 100 words | 12491 (8163–13956) | 8468 | 9094 (5607–11906) | 7434 | 9269 (4885–14068) | 7797 | 0.74 | 0.92 |
| phase:word | 32176 (31413–50268) | peak 496 MB, file 333 MB | 49704 (37908–55687) | peak 526 MB, file 361 MB | 42090 (36952–62183) | peak 526 MB, file 360 MB | 1.31 |  |

## edit

| | rel, ms | rel, processor ms | mid, ms | mid, processor ms | new, ms | new, processor ms | batch 29 : develop | processor |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| edit: a gloss | 64 (52–64) | 32 | 85 (38–85) | 35 | 36 (22–36) | 27 | 0.57 | 0.84 |
| edit: a note of the word | 66 (55–66) | 35 | 83 (60–83) | 33 | 35 (26–35) | 18.2 | 0.53 | 0.52 |
| edit: rename a word | 63 (48–63) | 32 | 63 (56–63) | 62 | 97 (76–97) | 57 | 1.54 | 1.75 |
| edit: rename a word with links | 100 (56–100) | 49 | 152 (50–152) | 94 | 99 (64–99) | 61 | 0.99 | 1.24 |
| edit: new word | 242 (159–242) | 107 | 118 (53–118) | 69 | 120 (45–120) | 71 | 0.50 | 0.66 |
| edit: new word with a homograph | 215 (160–215) | 110 | 83 (50–83) | 52 | 106 (52–106) | 64 | 0.49 | 0.58 |
| edit: new meaning | 43 (28–43) | 33 | 52 (31–52) | 39 | 63 (37–63) | 43 | 1.47 | 1.30 |
| edit: new example | 57 (40–57) | 23 | 140 (38–140) | 56 | 67 (30–67) | 34 | 1.18 | 1.48 |
| edit: a domain | 33 (24–33) | 31 | 14.4 (12.3–14.4) | 12.5 | 8.5 (8.0–8.5) | 8.0 | 0.26 | 0.25 |
| edit: a component link | 177 (81–177) | 106 | 25 (20–25) | 18.1 | 16.6 (11.6–16.6) | 11.7 | 0.09 | 0.11 |
| edit: delete a meaning | 361 (110–361) | 166 | 285 (126–285) | 122 | 155 (65–155) | 108 | 0.43 | 0.65 |
| edit: delete a word | 288 (144–288) | 282 | 526 (166–526) | 283 | 245 (126–245) | 197 | 0.85 | 0.70 |
| edit: a comment | 8.6 (4.2–8.6) | 4.1 | 12.8 (10.7–12.8) | 10.6 | 10.0 (7.3–10.0) | 7.0 | 1.17 | 1.71 |
| edit: rename a part of speech | 20 (20–20) | 15.5 | 5536 (5536–5536) | 3445 | 2733 (2733–2733) | 2358 | 135.45 | 152.23 |
| edit: delete a part of speech | 38691 (38691–38691) | 20009 | 3806 (3806–3806) | 2180 | 861 (861–861) | 894 | 0.02 | 0.04 |
| phase:edit | 71328 (71328–71328) | peak 500 MB, file 335 MB | 41603 (41603–41603) | peak 524 MB, file 361 MB | 24628 (24628–24628) | peak 498 MB, file 361 MB | 0.35 |  |
| ours: a variant link |  |  | 16.3 (13.0–16.3) | 10.8 | 18.1 (11.1–18.1) | 10.5 |  |  |
| ours: an edit, then the list of what needs review |  |  | 42 (38–42) | 44 | 36 (22–36) | 28 |  |  |
| ours: mark reviewed |  |  | 39 (29–39) | 35 | 49 (26–49) | 28 |  |  |

## sync-new

| | rel, ms | rel, processor ms | mid, ms | mid, processor ms | new, ms | new, processor ms | batch 29 : develop | processor |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| sync: 1,000 changes, remote-new.json | 13013 (10140–15277) | 9459 | 3412 (3210–6124) | 2858 | 4297 (3565–5564) | 2989 | 0.33 | 0.32 |
| phase:sync-new | 15733 (13401–18494) | peak 383 MB, file 334 MB | 7559 (5760–11931) | peak 408 MB, file 363 MB | 7056 (6322–10064) | peak 382 MB, file 363 MB | 0.45 |  |

## sync-late

| | rel, ms | rel, processor ms | mid, ms | mid, processor ms | new, ms | new, processor ms | batch 29 : develop | processor |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| sync: 1,000 changes, remote-late.json | 15771 (14084–18223) | 11371 | 4362 (3786–5429) | 3509 | 4902 (3730–5122) | 3565 | 0.31 | 0.31 |
| phase:sync-late | 19548 (17630–22097) | peak 372 MB, file 334 MB | 7647 (6493–8431) | peak 438 MB, file 363 MB | 7843 (6281–8329) | peak 423 MB, file 363 MB | 0.40 |  |

