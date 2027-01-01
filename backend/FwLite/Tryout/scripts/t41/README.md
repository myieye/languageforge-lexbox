# Try-out 41: an hour of two people with 30,000 words

Lab only. Release builds, a desktop window (A) and a phone-size one (B), `Tryout.dll serve` in place of Lexbox, FieldWorks synced on the server's own copy every five minutes.

- `seed.sh`, `up.sh`: the made-up project (`HourLab.cs`) and two devices that download it. Paths and ports are in `env.sh`, `app.sh` and `lib.mjs`.
- `hour.mjs <seed> <minutes> <minutes between checks>`: the work, seeded, with a list of every text that was typed. `check.sh` compares both devices, the server's copy and FieldWorks line by line, `explain.py` says from the commits why a text is gone.
- `one.mjs D|E|F <seed> <minutes>`: one person alone, in the .fwdata itself (D) or on one of two devices that are joined over Wi-Fi (E, F; `wifi-on-linux.patch`, `app3.sh`).
- `plugins.mjs`: every example plugin once. `gap.mjs`: how late a closing page can still store something.

Traps: uploads and the FieldWorks sync both write `files-table.json`, so an upload during a sync gets lost (a fault of the stand-in). `context.close()` is a crash, not a closed window.
