# finds27
- Bin: removal stored on the device (StoredWord.removed), done at the next start; #316,#355,#349,#373,#374,#375. A word typed again during its removal was lost: fixed.
- Lane 3's "what others added stays" (was only on #373 and lab-tryout-27b) is cherry-picked to #316.
- Photo without a meaning: download/share from the message, #167, #185.
- Dashboard labels "for every meaning" (#384); examples counted words without senses.
- Long press in Chromium emulation: no contextmenu event at all, bits-ui's own 700 ms timer opens the menu and the release is a tap. Same code on develop.
- Lab: claude/lab-finds27.
- Lab head: dcad6dd8f. When #167 meets the combined branch: the button is 'Download picture' and the tests say 'Save'.
