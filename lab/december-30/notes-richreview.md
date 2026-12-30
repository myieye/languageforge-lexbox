richreview: start 04:45. worktrees /home/user/wt/richreview (tmp branch richreview-tmp), richreview-lab; ports 5991/5992; script /tmp/run/richreview-pw.sh
#345: 12 random attack runs + 6 cases green on branch, 7 planted bugs all caught (2 only by new test 72c2dca42, not pushed yet).
Triple click: on develop normal triple click WORKS. Fails when gap between clicks >500ms (PM hardcoded) though browser counts 3, and on a 4th click (PM wraps to single). Two-span field: only the clicked span. Fix planned: mousedown detail>=3 -> selectAll.
05:45: 0f07bd003 pushed on claude/undo-in-rich-text (triple click + tests). Merged locally into richreview-lab, NOT yet pushed. #148 fixes "phone: select all, then IME types" (develop: "nenew"). Lab: style survives when an IME deletes a whole word, then plain typing (also possible on #345).
Readonly triple click: develop selects one span ("old "), with my change "" -> to fix.
05:56 pushed to claude/undo-in-rich-text: composition/undo fix + readonly triple click. Next: lab merge test+push, PR body, cleanup.
06:55 done: PR 345 b4b37ccbd, lab 65d8ff9f1, worktrees removed
