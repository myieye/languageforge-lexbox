# Try-out 41: an hour of two people with 30,000 words

Lab only. Release builds, a desktop window (A) and a phone-size one (B), `Tryout.dll serve` in place of Lexbox, FieldWorks synced on the server's own copy every five minutes.

- `seed.sh`, `up.sh`: the made-up project (`HourLab.cs`) and two devices that download it. Paths and ports are in `env.sh`, `app.sh` and `lib.mjs`.
- `hour.mjs <seed> <minutes> <minutes between checks>`: the work, seeded, with a list of every text that was typed. `check.sh` compares both devices, the server's copy and FieldWorks line by line, `explain.py` says from the commits why a text is gone.
- `one.mjs D|E|F <seed> <minutes>`: one person alone, in the .fwdata itself (D) or on one of two devices that are joined over Wi-Fi (E, F; `wifi-on-linux.patch`, `app3.sh`).
- `plugins.mjs`: every example plugin once. `gap.mjs`: how late a closing page can still store something.

Traps: uploads and the FieldWorks sync both write `files-table.json`, so an upload during a sync gets lost (a fault of the stand-in). `context.close()` is a crash, not a closed window.

## Results, January 1

Seeds 41 (10 minutes) and 42 (50 minutes), 1,493 texts, 13 FieldWorks syncs of 70 to 165 s. After every ten minutes both devices and the server were the same, and FieldWorks too, except for the files that the stand-in had lost. `explain.py` finds a reason for each text that is gone: its word or meaning was deleted or merged, somebody typed in the same field at the same time, or the app was killed while typing. Nothing twice.

Desktop / phone, ms and MB. One or more other helpers and, from minute 10 on, the apps of `one.mjs` ran beside it.

| Minute | Load | First letter | Whole word | Open | Save | Backend | Page | Database | Log | Seen by the other |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 0 | 4.3 | 964 / 967 | 261 / 279 | 236 / 272 | 147 / 161 | 672 / 802 | 30 / 30 | 330.8 / 331.4 | 11.7 / 0.2 | 334 |
| 10 | 20.5 | 1128 / 945 | 280 / 238 | 213 / 244 | 119 / 130 | 728 / 781 | 38 / 39 | 330.8 / 331.4 | 11.7 / 5.4 | 2188 |
| 20 | 8.3 | 1013 / 995 | 317 / 265 | 221 / 204 | 107 / 74 | 734 / 606 | 40 / 37 | 333.3 / 332.7 | 11.7 / 6.9 | 861 |
| 30 | 16.6 | 950 / 992 | 294 / 236 | 137 / 177 | 130 / 169 | 588 / 583 | 40 / 35 | 334.9 / 334.5 | 6.7 / 6.9 | 523 |
| 40 | 16.2 | 1572 / 1228 | 312 / 275 | 245 / 273 | 173 / 152 | 464 / 627 | 38 / 35 | 335.8 / 335.9 | 6.7 / 5.0 | 3104 |
| 50 | 29.8 | 2166 / 1313 | 549 / 295 | 305 / 254 | 885 / 108 | 480 / 636 | 38 / 34 | 336.7 / 337.1 | 6.7 / 7.7 | 3629 |

First download: 72 to 79 s until the words are stored (load 5 to 13). Wi-Fi: 190 texts in 8 minutes, both sides the same. The .fwdata itself: 164 texts in 15 minutes, 6 gone with a kill, no dangling object; first words after a kill 26 s (load 22).

A draft that WebKit had to write while its window closed: 3 of 4 gone before the copy in the local storage, 0 of 5 after. The page lives about 35 ms longer than `beforeunload`.
