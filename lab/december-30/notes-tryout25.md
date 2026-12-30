# tryout25 notes (start 05:03). Workdir /tmp/claude-0/-home-user/91f8fe9b-3cb6-5bca-a69a-5615918290ae/scratchpad/t25; app A 5901 (manager, sena-3), B 5902 (phone), O 5903 (develop a4187395b); vite 5911/5912; pids /tmp/claude-0/-home-user/91f8fe9b-3cb6-5bca-a69a-5615918290ae/scratchpad/t25/pids
## Observations
- [annoying] view with Word but without "Display as": heading says ambuka, field says ambuk; someone will "correct" the word. No hint in the view editor.
- [annoying] two vernacular systems both shown as "Sen"/"Sena (Sen)" (sena-3): can't tell apart in view editor either
- FAULT A [annoying/blocked-ish] phone, New Word: the letter row is cut off at the bottom (ŋ looks like n), 390x800
- FAULT A fixed in lab working tree (NewEntryDialog: row under the scroller; the inner scroller came from dc839a34a, 'sticky -bottom-6' assumed the dialog scrolls) + test in special-letters.test.ts (phone)
- Persona 1 OK: make/lock/default/change/delete, folder sync, reopen; activity ok. Persona 2: drafts, frozen backend, killed backend, switching while typing, undo across words: no loss.
- Persona 3 (FW direct): allomorph add/duplicate, circumfix, component to subsense, variant: .fwdata has only what was changed. Component on a root turns it into stem (liblcm does that).
- [annoying, lane 2] move menu of sense 1 offers "1.1" (own subsense): no-op in FW; in CRDT it moves, next FW sync reverts it
- [annoying, circumfix] correcting a circumfix's lexeme form leaves the two parts as they were (as FLEx); in a CRDT project nobody sees them, parser keeps the typo
- [lane 1] merge writes an empty Singular (<Run ws=pt/>) into the target; after undoing a synced merge: target keeps the other's environment, source has lost its allomorph 'figu'
- Persona 5: 4 rounds on sena-3, only wanted changes, second sync 0/0
- Persona 4: develop build -> new on same data: 0->10 rebuild once (25 s, debug, loaded machine, only "Opening project..."), What's new 11, old colleague keeps read-only lists and passes them on, renames the view without losing marks; after its own update all tables equal. Old app's Activity page crashes when an author has commits from before giving a name (each_key_duplicate): develop only, fixed in lab.
- [annoying] phone: open the menu while a notification shows -> it jumps from the bottom to over the first menu items (sidebar sheet counts as dialog)
- FAULT B [blocked/annoying, every phone word edit, also on develop] with the phone keyboard open (Android resizes: 390x460) the "+ Meaning" button lies over the right part of the field one types in
- [annoying] phone: Back in the custom view form throws the unsaved form away without asking
- [annoying] view with only "Display as": new words get no lexeme form (allowed by the form)
## Fixed
- A: claude/lab-batch25-lane3 a97970689 (clash special letters x add-words' New Word dialog; not on claude/special-letters alone)
- B: PR 350 claude/typed-field-above-button f86168303 (from develop), merged into the lab as 1ad2cceff
## More, from later
- [annoying] opening and closing the menu while the window is narrow stores SidebarOpen=false: the side menu is then closed on the wide window/tablet too (seen with one backend used at both widths; cause not traced)
- Circumfix from Lite: double space, two writing systems, one part missing in one of them (refused with a clear message): right in .fwdata
- Two windows on one definition with undo: nothing lost. Saved change can't be undone with Ctrl+Z after leaving the word (history has it)
- Dashboard says "Entries/senses" where Lite says words/meanings elsewhere (looked at only in lab)
## Not tried: real phone/WebKit, real Lexbox server and Send/Receive, FieldWorks itself, device language again, kula project against FieldWorks, projects > 1500 words
Scripts: /tmp/run/tryout25-scripts (lib.mjs, one per persona, round.sh, cmp.py), /tmp/run/tryout25-pw.sh
- worktree /home/user/wt/tryout25 was removed and rebuilt at 1ad2cceff at 06:15, because the 'keyboard' helper runs its server (port 5935) from its build. Remove it when that helper is done.
