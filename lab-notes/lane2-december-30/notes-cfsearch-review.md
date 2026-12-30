# Review of PR 321, custom field search (independent reviewer). Started 23:14 UTC
## Risk list, written before reading tests / PR text / author notes
1. Upgrade: a new column makes the FTS table be rebuilt; must happen exactly once, be atomic if killed, not run in FwHeadless-hostile way
2. Older app opening an upgraded project: its INSERT/trigger/EF mapping names old columns; must not fail or corrupt; then newer app must notice stale rows
3. Skipped versions: project without table / with first-version table
4. Upkeep: word/meaning/example custom text edit, by sync, import(bulk), delete+restore, field deleted, field remade same name, meaning moved to another word
5. Quotes, %, _, *, ", \ , ; in searches and filter strings (Gridify escaping)
6. Injection via field name/id in json path or filter
7. Several WS; rich text multiple spans (word split across spans); accents/case/NFD vs NFC
8. Unsynced fields (FwData-only fields, not text types)
9. FwData vs Crdt equal answers; null/empty/missing semantic
10. API/plugin users: unknown field id → clear error, not a 500/everything
11. 20k words: time to fill, search and filter time; UI during open
12. Short queries (<3 chars, trigram fallback) use same fields
## Plants (script /tmp/run/cfsr-plant.py, env PLANT)
A JSON filter reads first span only: MISSED. B EF save path leaves custom texts stale: MISSED. C incomplete check ignores new column: caught.
D FwData search skips subsenses: MISSED. E FwData reads one writing system: caught. F index takes first span only: MISSED.
B turned out equivalent (EF hands back the tracked entry). H (viewer: list doesn't wait for the fields after reload): MISSED, left, visible flash only.
A, D, F now caught by new tests. Upkeep: CustomFieldIndexUpkeepTests (two devices, random).
## Fixes
0dc9dde86 space before id; 018771323 API docs test (was red on CI); b80aba44b tests; 557a8a8c0 OR with unknown field (Devin); 746e5c375 chip brings text back (Devin).
## Upgrade, real app, 20k words from 3ca045289: first open 15 s, fill about 10 s, once; reopen 5 s, 0 fills; kill halfway -> 1 fill; old app edits -> 1 fill, found.
Probe results: cfsr-probe-*.txt. DB: cfsr-base20k.sqlite (216 MB, made-up data). PR text: cfsr-pr.md
## Open
CI at 746e5c375: Fork FwLite 52643196291, API 52643199330, UI 52643202623 (not awaited). Devin saw b80aba44b, not the last two commits.
/devin.json and /pw.out are stray files of mine; removal was refused by a safety check.
