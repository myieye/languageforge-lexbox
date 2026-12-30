# viewbuild notes (start 00:41)
wt /home/user/wt/viewbuild (claude/default-view)
00:55 branch 1 at 3002cf400 pushed; LcmCrdt 88 tests green (viewbuild-t1.log). wt viewbuild2 = claude/default-view-screens (service, dialog, picker written). t2: server + sync test + FwLiteWeb build in viewbuild.
Kept spec "Not set (FieldWorks Lite)" although ux-expert would show Lite as chosen.
Real backend (01:00-01:35): A manager/B editor/B observer over folder sync ok; own choice kept; way back ok; old build a4187395b kept 3 unread changes, passed them on to a fresh device, shows default after its update. Scripts viewbuild-r*.cjs. servers: viewbuild-web.pids, vite pids viewbuild-vite{1,2}.pid. Next: FW project by hand, branch 3 merge (31 conflicts), PRs.
PRs: #333, #334, stack 335 (257,267,333,334). Everything (025d501a7) has versions up to 6 only, reviewed mark (7) isn't in yet -> default view is 7 on the lab branch, 8 after batch 23.
02:00 done. Heads: default-view a0ea289bf, screens 068c33d02, lab-everything 99c789ee4. CI: 52654749826/52654749792 (screens), 52652865816+52652871485 (storage FwLite/API), 52654773273 (everything). Worktrees removed, servers stopped. Scripts for the real-backend run: viewbuild-lib.cjs, viewbuild-r*.cjs, viewbuild-web.sh.
