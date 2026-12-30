# racereview: #164 (own risk list, written before reading notes-race.md) — Dec 29
Sources read: libpalaso v18.0.0 (b4f7a6da), liblcm da7140f0.
R1 `_addedWritingSystems` (private) still holds an id after ReadAgainFromDisk: later changes by FieldWorks are then not read (only stats updated) and our Save writes the older version over the newer file.
R2 ReadAgainFromDisk drops ALL unchanged objects with a file, also a pending Replace (IsChanged=false, file = old) that isn't saved yet -> shared store keeps old version.
R3 Set swallows "already exists" even if ours is newer, or a rename to an existing tag.
R4 Register() creates store (and folder "3") earlier than liblcm would -> DataMigration7000071/global migration skipped? constructor failure = permanent?
R5 copies lose IsChanged, MarkedForDeletion, Template, Handle: who reads them? Set(copy of Get) now silently ignored (ref equality).
R6 ids whose case differs from the file name (Linux) -> retry can't help, throws forever.
R7 KeyNotFound from somewhere else (LDML writer) retried after a partial Save.
R8 unreadable/half-written/read-only file or folder; sharing violations on Windows; bad-file rename happens more often when rereading.
R9 kill during save; temp leftovers. R10 deadlock/lock order/events. R11 speed with 50 ws. R12 FwHeadless local-only mutex. R13 dates truncated to seconds after reread -> extra Replace.
23:58+ R1, R2, R6 CONFIRMED by failing tests on 65512df49. R4 confirmed by reading: folder "3" made before migration (NeedsMigration = folder missing); Sldr.Initialize throws on 2nd Init so a failed Register = no load until restart.
R5: no reader in liblcm/our code uses the flag or live objects of the shared store (only DateModified/copies).
Fix plan: track ids added while no file was there; drop only those; case-insensitive; Save right after rereading (clears libpalaso's private _addedWritingSystems); don't leave a new empty folder; Register before Sldr.Initialize.
00:25 fix 9a9badcd1 (local). Compare develop vs new: 127 files (shared + project LDML/settings) identical apart from dates; load 50+ ws ~same time. Kill test: 10 SIGKILL, survivor 6403 saves 0 failed, 40 shared files + 2425 project files parse, 1 leftover .tmp (ignored by libpalaso). 21 mutants: 20 caught; Register-before-Sldr not testable. 
Probe: libpalaso itself (develop too): half-written NEW shared file => deletes qaa.ldml & recreates without settings; a locked file is renamed .bad. Not ours, not fixed.
00:36 pushed 0f3212a60 (#164), lab a8a7f8ee5. Tests now use their own folder (before: 8 of 8 failed when LcmStaticCachesTests ran beside them; after 0 of 6). CI: 164 fwlite 52647006750; lab fwlite 52647358434, api 52647361342. Devin job started on 0f3212a60.
Stress 2 processes x 3 projects x 25 rounds on 9a9badcd1: 0 of 300.
SyncChecks' WorkspaceProjectLoader swaps in libpalaso's plain store: those checks don't cover ours.
00:47 Devin on 0f3212a60: 1 severe, REAL, in my own fix: another app saving between base.Set and the File.Exists check -> id not tracked -> dead until restart. Fixing: always track in Set, untrack in Replace by state BEFORE; safety net from 2nd attempt on (drop every unchanged one with a file); the save after rereading must not retry itself (recursion).
develop for comparison: 30 of 144 failed, one process dead from round 7; ours 0 of 300.
01:12 pushed d06e04080 (#164). ZzRace old 10/800 bad, new 0/800. files same as develop again. second Devin started (first one found a severe fault in my fix).
01:3x final: #164 149e53139, lab 168a9da2f; Devin clean at d06e04080; kill test on final code 0 failed of 6261 saves. worktrees removed. CI: 164 fwlite 52652828627 api 52652846453; lab fwlite 52652840743 api 52652843842
