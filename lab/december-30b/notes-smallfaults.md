# smallfaults notes (start 08:27)
Worktrees: /home/user/wt/sf (develop), sflab (lab-smallfaults-on-batch25), sfside (notification). Playwright: /tmp/run/sf-pw, ports 5941-5943
1. Back in view form: claude/view-form-keeps-changes (from develop), test custom-view-unsaved, fails without (2 of 3)
2. SidebarOpen=false: narrow window never stores it (tested 390/800/1000/1023: open, Esc, outside, Ctrl+B, resize). Cause: tryout script z1 pressed Ctrl+B (bold) in a rich-text field on a WIDE window against the phone's backend. Fix claude/bold-keeps-sidebar (from develop)
3. claude/notification-beside-menu (from claude/allomorphs-add, PR 329, where the notification position came in)
4. claude/word-shown-as 8c629b229, PR 361. 5. view editor in PR 358 (acc9a5066); entry fields not worth it (as FieldWorks; code on hover; label column 70px)
PRs 358 359 360 361. Lab check 705d85bca. Devin: 2 small finds, both fixed, no second review. Worktrees removed.
