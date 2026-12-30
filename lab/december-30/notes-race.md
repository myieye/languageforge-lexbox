# race notes
- wt /home/user/wt/race on claude/concurrent-fwdata-loads (#164). #314 lacks #164; claude/everything has it.
- "en already exists" = already fixed by #164's Set. "key 'fr' not present" = ANOTHER PROCESS (test assemblies in parallel) saves a ws between our add and save: UpdateDefinitions finds no _lastFileStats; every later call throws, for ever.
- also unlocked: AllWritingSystems is live, CanSet, Replace gap, shared mutable definitions.
- choice: own store (lock per call + copies + recovery), no process lock around load/save.
- 65512df49 pushed. stress (uncommitted ZzStress.cs, 2 processes x 3 projects x 25 rounds, SLDR offline): new store 0 of 300 failed
- old store, 2 processes: 60 of 150 failed in one process, dead from round 15. libpalaso's own store, 1 process: 1 of 150.
- #164 at 65512df49: fork-fwlite 52637097222, fork-api 52639983809. Trial merge claude/lab-ws-race-on-everything 9c51b943b (no conflicts): fwlite 52639989594, api 52639986598.
- not done: no second reader, not on Windows, no real FieldWorks beside FW Lite.
