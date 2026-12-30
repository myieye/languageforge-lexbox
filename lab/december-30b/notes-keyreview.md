# keyreview notes (review of #351, #352)
Start 08:21 UTC. Worktrees /home/user/wt/{kr351,kr352,krlab}
## Risks written before reading diff/tests
A. New word dialog (#351)
 1 save fails after dialog emptied -> word lost  2 slow save: closing/typing next word meanwhile, then failure or late reset wipes 2nd word
 3 double Enter / Ctrl+Enter twice -> two entries  4 Enter during IME composition (isComposing/229) submits half word
 5 field text only commits on blur/debounce: Ctrl+Enter saves without last letters  6 Esc/close during save; promise of requestEntry resolves wrong (undefined/first entry)
 7 "add another" from callers that want ONE entry back (component picker) -> earlier entries dropped  8 project switch in between -> second word in wrong project
 9 morph type/part of speech carried over silently or template (sense given by caller) lost; ids reused (same entry id/sense id -> failure/overwrite)
 10 validation errors sticking; button vs Enter; read-only role
B. Pickers: 11 Space swallowed or typed / selects item 12 vernacular letters, dead keys, AltGr (ctrl+alt) ignored 13 first typed char lost or doubled 14 IME start 15 Ctrl+C on closed picker opens it 16 typed text remains after close 17 multi-select Backspace/Delete changes value; typing on closed picker silently changes value 18 readonly picker opens
C. Focus after delete: 19 focus goes to a next item so repeated Delete/Enter deletes more 20 cancel of confirm 21 steals focus on phone (keyboard pops) 22 deletion of last sense
D. Shortcuts list: 23 '?' typed in a text field opens it; false claims; Mac labels
E. #352: 24 roving tabindex row virtualised away -> list not reachable by Tab 25 arrows at ends/ loads 26 list changes by sync/filter/sort: focus lost/jump 27 arrow down in search while suggestions/IME open 28 next word keeps field: blur must commit old field to OLD entry, not write into new one; field missing in next word (no sense) 29 rapid arrow -> writes to wrong entry 30 selection vs focus differ; Enter opens 31 phone: focus calls open keyboard 32 deleted entry under focus 33 loading skeleton rows 34 late scroll events (WebKit) drop focus
## WebKit letter finder (08:50)
Trace of failing run (artifact 18222203074): Enter at 5.44 s, rows of the letter on screen between 6.94 and 7.97 s, focus on body to the end. focusWhenLoaded gives up 2 s after grid closes. Reproduced in Chromium: scroll event delayed 2500 ms -> row visible at 2558, focus stays on body (kr-probe.test.ts). 400/1200 ms fine also with cpu x6. NOT caused by #352.
Fixed on claude/letter-bar 04629cfff (unit test 4 of 6 fail without). 
## #351 faults found by reading
F1 Ctrl+Enter then Esc/Close, save fails -> word gone (restored into closed dialog). F2 second Ctrl+Enter/Enter while first is saving is silently ignored -> next word typed onto it ("zztwozzthree"). F3 Enter with a failed word above closes and drops it. F4 close during Enter-save then reopen: `requester` of the new session resolved+closed (also on develop).
Planted 351: caught 4 of 7 (failed word, caller gets nothing, AltGr, focus after example); missed: IME Ctrl+Enter, Space on picker, template keeps old word.
#351 fixed F1-F4 + keyCode 229 (5 tests seen failing first), pushed. Added tests for the 3 missed plants.
Planted 352: caught 3 of 6; missed: typing on does not cancel Down (harmless? race), Down does not wait for results, Down during IME.
DONE 09:05. #351 dfe631baa, 0756965ae; #352 32f64d403, e96eb35d8; #191 04629cfff; lab: claude/lab-keyboard-fixes ba260c346 (cut from lab-batch25 e03912c92). Devin clean on 351, 352 heads. CI 52716373412+52716373400 (351), 52716622107 (352), 52715314596 (191), 52716625331 (lab).
