# readsteps: independent review of #393 #394 #395 #396 — own risk list, written before reading the diffs
Hold: click swallowed when menu closed by other means; nested triggers (row in list with menu inside menu); keyboard Enter while open; second tap needed after Escape; right click + ctrl-click on Mac; dropdown inside trigger; a click on a child portal bubbling (menu item click bubbles through component tree? DOM only).
Guide: wrong page for route; base path/trailing slash; anchor target in WebView2/Android new tab; page slug renamed later; unpublished page = 404 until the docs deploy; offline; label not translated; sidebar closes on phone.
Docs: labels vs Lite/Classic, renamed labels, combined branch filters.
Domains: view hides field; null/empty domains; missing names; RTL word punctuation order; order; long list of 8; other uses of DictionaryEntry; merge preview; sense with only a domain; numbering.
Text: rem in headers of fixed height; px heights with text; menus/dialogs wider than screen; buttons off screen; line-clamp; nowrap; Windows zoom halves the viewport; short height with keyboard; side-by-side merge.
Result: branch claude/lab-readsteps. Fixes in #394 (5cd73c3b3) and #396 (a4f0535aa). Planted 6, authors' tests caught 2. The screenshots script idea: 16 sizes x text x view, a walker that lists cut-off texts and controls.
Not fixed: getScrollOffset after leaving the list (develop), task 'id' after closing a task (clearer-tasks).
