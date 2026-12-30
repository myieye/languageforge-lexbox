# Review of fork PR 331 (start without FieldWorks), from a2a5cdd20
## Own risk list (before PR text and author's notes)
R1 unlisted code from a name collides with special private-use words (audio, etic, emic, ipa...) or registered codes -> liblcm refuses/renames
R2 language list code that WritingSystemId accepts but liblcm rejects or changes (all ~8000)
R3 code (file name) invalid on server / too long / reserved on Windows
R4 names in any script, case/accents only: overwrite or paired with a wrong FieldWorks project in the list
R5 two starts at once: the loser's cleanup deletes the winner's file
R6 kill halfway: half a template stays in the list as a normal dictionary
R7 failure halfway: file/folder left, dialog state, error visible
R8 offline; accounts still loading or failing -> no author stored
R9 template data/ids != blank FieldWorks project; analysis order changed -> later merge
R10 dev upload, example project, dev route, import
R11 keyboard/screen reader/phone/RTL
R12 Storybook error filter
## Findings so far
- Language list: 7889 codes all accepted by liblcm's SIL.WritingSystems unchanged. Only zh differs from FW's own lookup (zh-CN).
- F1 unlisted name "Audio","Etic","Emic" -> qaa-x-audio etc: WritingSystemDefinition throws; "X" -> qaa-x-x: invalid, creation fails.
- F2 search: "mandarin","cmn","中文" find nothing (zh entry taken from zh-AU); "kiche","sgaw","sena malawi" find nothing (apostrophes, commas).
- F3 kill halfway leaves partial dictionary in the list. F5 two starts at once.
## Result (branch at 1a402a11c)
- All F1-F5 fixed. F6 author name wasn't asked if the Lexbox account can't be read (fixed, NOT tested). Devin on ba3f7ed8b: 4 findings, 3 fixed; code clash with a Lexbox project left (rare, also the old limitation "already downloaded").
- Planted 7: missed = swh listed twice, names dropped in CombinedProjectsService.CreateProject (now tested by StartDictionaryTests), stopPropagation in the picker (no visible effect).
- Newcomer sentences: "temporary code ... can't be changed" (fixed), "ask them which code they use" (nowhere to type it; fixed), Lexbox unexplained (fixed), FieldWorks Classic unexplained (left; moved after the backup warning), field labels "Qaa"/"Zho"/"Eng" and the second English field (left).
- ResizeObserver filter: exact notice text only, same as global-errors.ts; the app's real errors still fail. Fine as is.
- Story NothingFilledIn was flaky before my changes too (dialog fading in); fixed, 5/5 green.
- Upload code not changed by the PR; not run against a server. Template ids: CreateFromTemplateMatchesTemplateFile green.
- Lab: claude/lab-start-without-fieldworks 0922e581f, 3 cases + template test green.
- CI was queued when I left; earlier runs were cancelled by later pushes, so NO green full run yet.
