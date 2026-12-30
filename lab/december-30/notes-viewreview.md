# viewreview notes (start 01:33)
## My risk list, before reading the code
1. Migration on a released database: table created, kill during it (transaction?), model snapshot has no pending changes, second start clean; model version recorded.
2. Older app's unread change becomes applied after update; same as RegenerateSnapshots.
3. JSON: $type, ViewId always written incl. null, EntityId; guid case/format; ViewId typed as upper-case id -> not found.
4. Fan-out: history/preview, activity filter, object-type lists, IObjectWithId polymorphism, RemoveReference/GetReferences, Copy(), project copy/download/template (template must not carry a default), FwHeadless snapshot + ProjectSnapshot, sync import (project import from FW sets nothing), API wrappers (normalisation, validation, notify), JS types, demo API, plugin API, MiniLcm routes.
5. Permission: SetDefaultView checked in every wrapper; download role unknown/offline; UI hidden.
6. Two managers offline; view deleted/restored/unknown.
7. Rule: own choice vs default; Lite stored long ago; project switch without reload; two windows (one stores choice, the other stale); picking with newest default; failed load; shared key FW/CRDT project.
8. Slow/failed load: editor held back for ever? retry? A hang in GetDefaultView blocks the whole project.
9. Older backend / newer viewer (MAUI same build, FwLiteWeb same) - missing function.
10. New entry dialog fields differ from view; required field missing (headword) -> can't create.
11. Change arriving while open: dialog's select updates, screen doesn't move; view edited while open.
12. Manager UI: failure to save shows old value; double save; custom view name long on a phone; select not-chosen state.
13. Lab branch: version numbers contiguous, migration order, custom fields jump.
Kill harness (viewreview-kill.py, released v2.sql + 2 unread default-view changes, real FwLiteWeb, SIGKILL): 24 rounds 0 bad (12 between migrations and rebuild, 8 between migrations, 4 after).
Mutants: 18 frontend (3 survived: editor/list not held back, delete warning for all -> tests added), 11 backend.
add-words failure: .NET build in the same worktree (viewbuild-t7 01:22:03) writes generated TS -> vite full page reload. Reproduced. Not ours.
Fixed on screens: wording, stale "changed" text after delete, parallel loading, test race.
Next: vr3 lab: merge, custom fields wait in ready; everything check; PR bodies; Devin; CI.
02:14 Devin (4fa9702ad): 2 real: tasks link redirected while view loads; tap on checked view did nothing. Both fixed 30ef36a75 (tests first).
Lab: 6 catalogue tests were red (EntryOwnership threw -> activity details crashed for the change). Fixed 2d78ced13. #333: coverage test red -> reason added.
Running: viewreview-full.sh (vr1 whole LcmCrdt+MiniLcm), viewreview-full3.sh (vr3 same + EveryWrite + build web). Then push 333,334,lab, CI, Devin once more on 334, bodies.
Coordinator's question (7 tasks.test.ts failing on 068c33d02): ours, #334. ShadcnProjectView /tasks route: permissions known before the view -> else-branch redirect to /browse. 7/7 fail at 068c33d02, 7/7 pass there with only that file from 30ef36a75; #135 6/7 with one 30 s timeout on a cold dev server.
Devin on 30ef36a75: only the two old findings (head_sha 4fa9702ad), nothing new.
done 02:52
