# prs36 (started 04:51 UTC, January 1)
Worktrees: prs36 (.NET), prs36b (drafts), prs36c (merges). Local names tmp-p36-*.
- New: #425 folder-download-faster, #426 same-order-everywhere (develop), #427 drafts-survive-kill (on #167). Parts of 2824f0e26: custom fields on #202 (364e279da), variant types on #284 (75349187b), each with a test that failed first.
- #427: drafts-killed.test.ts has other words and labels than on #149 (no affix filter in the helper, other text of the comments). Keep the one of #149. home-fakes.ts is an exact copy of the home screen's.
- #426 has its own small test (ViewAndPluginOrderTests); SameOrderOnEveryDeviceTests stays on #149, as parts of speech aren't sorted on develop.
- #399 had six commits that #167 and #365 lacked. Merged into both and everything above. One conflict: in-memory-demo-api.ts on #354, both lines kept, as on #149.
- #132: tried 3e671efad. Conflicts in 6 of 10 files. The new rules ask for what develop doesn't do yet (#200 sorting rules, #420 font, #125/#293 homograph numbers), so the list of known failures has to be counted again with replays, and its test data comes from another host. Not done.
- b36-*.md written, desc.py runs without "missing". b36-ci.md has RESULT where the results go.
- Left for later: branches above #288 and #298 (all merge without conflicts today). #316, #332, #349, #355 stand on an old claude/everything with an old #167 and #399.
- All merges pushed 05:35 UTC, records updated, worktrees removed. Fork everything 53090776377 on 125981686 was green at 05:33.
