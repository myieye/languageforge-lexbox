# sharingapp: the way from the join page into the app

## Design
- Web: after joining (or already a member) the join page shows "Open in FieldWorks Lite". `/open/<project id>` is a small page with the same buttons. Both only exist while ProjectLinks:Enabled is on; so does `/.well-known/assetlinks.json`.
- Android button: `intent://<host>/open/<id>#Intent;scheme=https;package=org.sil.FwLiteMaui;S.browser_fallback_url=<Play, with referrer>;end`. Works without a verified link because the package is named. Verified link: only https://lexbox.org/open/ (test servers only in Debug builds).
- App: own link activity, no window, own task; checks address, stores one pending request in the preferences, starts the app the way its icon does. The viewer gets an event and asks for the request; it is never a page address.
- One dialog at app level (UX expert): checking, not logged in, can download, not available (wrong account and unknown id are one state), offline, server error, not set up, code in use, on this device. Nothing downloads or switches without a press. Open straight away only from the home page or at the start of the app.
- Play install referrer carries the same address, read once per install (compared with the install time), and goes through the same check.
- Desktop: download page, then the project is in the list after login. iPhone: page says there is no version yet.

## Risks -> test
1. Hostile address (other host, port, http, user info, not an id, query, very long) -> parser tests
2. Link downloads/opens/switches by itself -> dialog tests, Playwright
3. Unsaved text lost by opening -> registry of unsaved text, Playwright
4. Same request shown again at every start -> used once, tests
5. Newer link during login is lost, or answered by the older answer -> "done" names the request it answers
6. Offline looks like "log in" or "not a member" -> service tests per state
7. Old login doesn't know the new project -> refresh first, test
8. Cancelled account change logs out -> test
9. Same project downloaded twice, or over one with the same code -> tests
10. Verified link off when server setting is off -> 404 test
11. Second main activity / web view -> only on a device

## Docs checked (Dec 30)
- assetlinks: application/json, https, no redirect, list of fingerprints. Android 11 and older: all hosts in the manifest must verify. Android 15+: re-checked within 7 days; older: only at install/update, so the file must be there before the app version is installed.
- Referrer: library 2.2, kept 90 days, changes only on reinstall, read once.
- Chrome: intent needs a tap and a BROWSABLE activity; fallback address is used if the app is missing.

## State (Dec 30, 12:20 UTC)
- PR #372, head feb9a8f38, platforms run 52748781552 started once.
- Fixed after review: downloading projects open too early, same link twice, unsaved work in Plugin Studio and new conversations, unreadable local copy, admins.
- Not tested: phone, Play, verified link, real login, website pages in a browser.
