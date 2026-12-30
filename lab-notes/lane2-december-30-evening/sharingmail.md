# sharingmail: mails and limits for project links (branch claude/project-link-mails, on #317)

## Design
- A job every 15 minutes. Per project: if people wait for a working link, one of them is new since the last mail, and nobody got a mail about this project in 24 h -> one mail to its managers with the number and a button to the project page.
- When mailed: nullable column ProjectLinks.ManagersMailedAt (additive). Read over all links of the project, so a new link doesn't restart the day.
- Only one pod sends: Postgres advisory lock of the session, gone when the pod dies. Marked after sending: a crash gives a second mail, never none.
- Recipients: managers of the project and the maker, verified address only; admins of owning organizations only when that leaves nobody.
- Limits: opening and joining in memory (per person, or per link for people who aren't logged in); making in the database (per project and per person in 24 h). Turning off, approving, declining: no limit.

## Risks, before coding -> test
1. Two pods send the same mail (Quartz isn't clustered) -> two at once, and one after the other
2. Crash between sending and marking; mail server down -> not marked when nobody could be mailed, next run sends
3. One bad address makes the others get the mail every 15 min -> marked when anyone got it
4. Flood: many people, new links, people who ask and vanish -> one mail a day per project, over all links
5. Someone who asks just while a mail goes out is never mentioned -> overlap of 10 min
6. Manager acts first / link off, expired, replaced, maker no manager, project deleted, person's account gone or added by hand -> no mail
7. Mail goes to an ex-manager, locked account, unverified address, every site admin -> recipients test
8. Name or address of the waiting person, or the key, in the mail -> arguments of the mail, template render
9. Setting off: job touches the database -> null database test; job not registered
10. A workshop behind one address is locked out -> no limit by address at all; test 100 people
11. Someone uses up the link's budget and locks others out -> only people who aren't logged in share it, page offers login
12. Limit locks a manager out of turning off -> test off after the limit for making
13. Limit in memory: pods count separately; budget per key must need a valid key (no memory growth) -> test
14. Limits run while waiting on a lock, deadlock -> count inside the project's lock, no new lock
15. Migration not additive / model drift -> has-pending-model-changes
16. Page: unknown answer looks like a dead link; key lost on "too many" -> unit test, browser

## State (Dec 30, 13:45 UTC), head 96a1b13c4
- 125 .NET tests, 76 vitest, svelte-check, browser run with two API servers: green. 11 planted bugs caught. /code-review high (4 fixed), medium on the fixes (1 fixed).
- Frontend vitest needs PNPM_CONFIG_VIRTUAL_STORE_TYPE=project here, or @babel/core isn't found.
- To run the site without hg: anything that answers 200 on port 8088, or every page is a 500.
