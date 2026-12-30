# notes-batch26 (start 14:33), worktree /home/user/wt/b26, branch claude/lab-batch26

- Tag b26-before-losttext: everything but claude/lab-lost-text (pushed). Local head has it too; pushed once its notes say it is final.
- Merged in order: lab-ci25, lab-restore-late, lab-tryout-25, lab-old-rewrites, own heads, lab-lost-people 4fa5bd68d, lab-lost-text.
- Replays list: ci25's (lane 3's d730f351d is in it, f72d946e4's block for 46de7b5cf060 is cured by #308 ba600305d).
- #344's lock test, #264's test and #320: the combined versions, checked that nothing of the branch is missing.
- #350 with #382: scroll room taken out, test stays.
- FOUND: #366 and #377 both set dir; #377's won inside the rich text editor, so an English definition that starts with an Arabic word went rtl. Fixed; #377's test uses fields without known direction.
- Lost lines: /tmp/run/b26/lost2.py -> lost2.txt, nothing lost.
- #288 gets d13828dd6 + 28b036a8c, merged up to #293 #298 #319 #342 #357 #362: refs/b26up/* in the main repo, worktree b26up, tests in /tmp/run/b26/up.txt, then push.
- Scripts: /tmp/run/b26/{bld,tests,up,pw2}.sh
- 15:16 lost-people, lost-text (2247bc97b), old-rewrites (58d406f79) all final and in; pushed. #288 merged up into #293 #298 #319 #342 #357 #362, pushed (177 sync tests green on #362's old head + merge; the last re-merge onto newer heads only compiled by CI).
- OPEN, not from this batch: focus-after-delete.test.ts:61 (#347) fails 5 of 8 on 5f0d5495a and 2 of 5 here on the loaded machine: after deleting the last example the focus is lost now and then.
- add-words-windows.test.ts:38 needs over 30 s on this machine (5 page loads), passes 2 of 2 with more time; one failure was a page reload because a .NET build rewrote the generated types.
- Don't build .NET that refers to FwLiteShared while Playwright runs against vite in the same worktree: it rewrites generated-types and vite reloads every page.
- END. Final 0f5bfe3a7, pushed. Everything final merged incl. lab-reader-three 460080e22.
