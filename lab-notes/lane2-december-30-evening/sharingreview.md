# Risk list, written before reading tests/description/author notes
1. Any web page/app sends a link: must never download/open/navigate without a yes; repeated links spam dialogs; malformed/huge/odd URIs crash the exported activity (null data, opaque uri, extras).
2. Unknown/hostile server in the link or referrer -> login sent to other host; server list must be fixed set.
3. Unsaved text (entry dialog, inline editor, comment, plugin studio) lost when "Open" navigates; also via auto-download-first-run.
4. Offline: "not found" wrongly said to be "no access"; request lost; endless spinner.
5. Logged in as another account: message; forced fresh login; does cancel of login log out the old account? unsynced data of the old account?
6. Already have project locally: match by project id (and server), not code/name; same id from other server; just open; offline too.
7. Same-named/code local project not this id: download collides/overwrites.
8. Single use: two windows / two listeners both show; request consumed then process killed; re-delivered intent from Recents (LAUNCHED_FROM_HISTORY) replays; rotation.
9. Stale: stored request pops up days later; expiry; clock change.
10. Referrer: read more than once, after backup restore, after update; organic referrer (utm_source); crash when Play missing; blocking startup; connection never closed.
11. Activity: exported + own taskAffinity/launchMode, second MainActivity/webview from other task; started while the login browser tab is open; noHistory/excludeFromRecents.
12. Manifest: autoVerify hosts only release host; dev flavour; path prefix only /open/; /open/id/extra; http scheme.
13. Server: assetlinks 404 when off/empty fingerprints; JSON type, no auth, no redirect; /open page needs login? leaks project name/existence? id validation -> injection into intent: URL.
14. intent: link: package, fallback encoded, S.browser_fallback_url; only on Android; iOS/desktop text.
15. Download twice: dialog + home both download; progress shared; failure retry; dialog closed while downloading then opens project unexpectedly while person types elsewhere.
16. Role: viewer/pending member; waiting for approval must not show "open app".
17. Key must never reach app/Play: only the id.
18. Login token refresh before download: failure offline logs out person.

# Outcome (Dec 30, 13:40 UTC), head 508bc25cd
- Fixed: link that arrives during a login stayed hidden after Cancel; launch intent needs SetPackage(null) on Android 7-10 (else 2nd main activity over the login page).
- 12 planted bugs, 7 missed, tests added (start of app, home page with a dialog, code prefix, slow answer, timeout, failed download, download wiring).
- Real run: web pages + API + throwaway Postgres; FwLiteWeb logs in, downloads, reopens.
- CI: 52748781552 Android build and emulator green on feb9a8f38; 52760686662 started on 508bc25cd.
- Open: login page + link on Android 7-10, account change with a real login, Play, verified link.
