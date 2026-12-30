# viewfields (C43 design + prototype), started ~01:27
wt /home/user/wt/viewfields, branch claude/lab-view-fields cut from claude/default-view-screens (#267+#135+default view)
- R69 wanted by team (1985 comments: fields are objects so readonly can be added; in view config rather than permissions). R73: issue body says "Custom views will not support per field writing system visibility ... fits better with tasks" = decided against. R75: only one voice, 2024.
- Dec 1 release = Harmony rc.498 = harmony commit 199b4e1 (#178, extension data on Change<T>) -> keeps unknown TOP-LEVEL members of a change, but drops members nested in ViewField FOR GOOD on that device. So: top-level members on Create/EditCustomViewChange, absent = unchanged; no new type, no server-first, 1 model version.
- one place: Editor.Field.Root context; leaf editors ask it
02:00 pushed 40817c6f5 (storage) + e747990d4 (screens). LcmCrdt 56 tests + 11 own green, mutations fail. tests/ui/view-read-only-fields 5 green. tests/ui/tasks.test.ts 7 red with AND without my source.
Needs #267's Harmony: PropertyNameCaseInsensitive, else a member kept by an old app in camelCase isn't read after its update.
Next: lab-notes/view-fields.md, merge-tree vs everything, hand back.
done, handed back
02:2x final f4171f561, CI 52661144340, handed back
