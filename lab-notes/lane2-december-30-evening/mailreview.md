# mailreview: #378
## Own risk list (before reading tests/notes), 13:50
1 setting off after having been on: job stays in quartz tables; 2 rollback: old code finds a job type it doesn't have (scheduler error, health check?);
3 two pods at once; 4 lock's connection drops while sending; 5 killed between send and mark; 6 mail host fails/hangs (mail per manager, lock held); 7 failing mail queued for retry counts as mailed;
8 maker removed / link off / replaced / full / expired between find and send; 9 names with braces, <, newline, addresses; 10 nobody to mail; 11 100 people behind one address, logged out; 12 memory of limiter with invalid keys;
13 clock of server vs database; 14 deleted project; 15 many links -> count query; 16 self-deadlock: second context while the project row is held (30 s command timeout)
## Planted
1 ignore the lock; 2 mark before sending; 3 maker not checked; 4 no second look before sending; 5 mark though nobody was mailed; 7 mail each day although nobody new waits; 8 people who are logged in share the link's tries; 9 made-up keys fill the limiter; 10 replaced links not counted for "10 a day"
(6 = control)
## State 14:26
- plants: all caught except 9 (test added). a23b36f69: deadlock of two removals with a join. Next: idle_in_transaction_session_timeout 10 s for the project lock (30 s hang reproduced by freezing one server: SIGSTOP; not by load, 150 at once, kill -9, mail server that hangs)
- mail server that hangs: add/approve wait as long as it hangs (>120 s), hold no lock and no connection. Same as all mails today.
- rollback: old code logs one error, trigger goes to ERROR, health stays 200, next upgrade puts it back
## Done 15:00
- #378 at 92faa6771. Combined: claude/lab-sharing-on-batch26 at be38f6c23; CI 52775462268 (API), 52775466122 (UI), 52775470975 (FwLite).
- The combined app keeps comment drafts, but the link dialog still warns that such text is lost (harmless, too careful).
- Load rig: a server frozen with SIGSTOP is the only way that gave the 30 s hang. Playwright: don't run pnpm exec with another store setting while it runs, it swaps @playwright/test.
