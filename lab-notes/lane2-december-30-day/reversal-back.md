# Reversal list, "Back returns to the same search and place" in WebKit (December 30)

Result: the test measured too early; the app is right. Fixed in the test on #310's branch, 1a146cf96. 5 px kept.

Trace (retry 1, combined batch 24), scrollTop of the list in the DOM snapshots:
- 5160 when `before` was read. The link of word 00055 was half hidden above the top edge; toBeInViewport accepts a sliver.
- 5186 at click()'s first attempt. Rows above had just been measured, and click() scrolls to a partly hidden link.
  Which of the two gave how many pixels was not separated.
- click() then retried four times, because virtua sets pointer-events: none on its rows while scrolling; it scrolled to 4610,
  4898 and 5186 on the way. The click landed at 5186.
- After Back: 5186 in every snapshot. So the app restored the place of the click exactly.

Chromium: ResizeObserver callbacks delayed by 100 ms on #310 alone gave the same start (5160, link at y=90 with the list's top
at 112) and a failure. So it doesn't need the combined app: only timing differs. ReversalList and ReversalItem are identical in both.

Fix: in the loop that scrolls, `before` counts only if the list has not moved for 500 ms, no placeholder rows are left and the
link is wholly visible; otherwise it scrolls again.
Checked in Chromium: delay 100 and 300 ms (3 times each per way) and no delay on #310; delay 100 and none merged into
ed81b7891 (not pushed). Two failures were connection refused while my dev server restarted. With the restored place wrong
by 26 px on purpose, both tests fail. eslint and svelte-check clean. Not run: WebKit, the full `task verify`.

Seen once, not fixed: with the delay and the old test, the click was at 4898 but the app returned to 4610. Probable reason, not
proven: Playwright scrolled and clicked before the scroll event, and ReversalList saves its place only in onscroll. A person can
hardly click that fast. Reading the list's real scrollTop in select() would probably close it.
