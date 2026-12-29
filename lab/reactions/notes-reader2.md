# reader2 notes (start 05:10 UTC Dec 29)
Worktrees /home/user/wt/reader2-{save,start,upload,letter}, local branches r2-*. Logs /tmp/run/r2.
- #300: no fault. Measured with real Kestrel + the middleware: 8 x 500 MB at once 2 s, heap 10 MB, all got the reason; slow client (100 B/s) cut after 6.5 s (Kestrel min rate); NetworkPolicy lets only lexbox in; auth before forwarding. Only the review record to update.
- #133: fault: relaunch on Windows gives up after 15 s (SingleInstance) while quitting now takes up to 5 min -> crash. Fixed + test (harness /tmp/run/r2/si on Linux proves fail/pass). Also: failed save after the page closed is now logged. mut-save.sh = planted bugs.
- #191: LetterFinder faults: characters the sort skips (Thai ฯ, ignored glottal) swallow all later letters; Amharic homophones; more Ethiopic rows; labels with tone; zh Z/z; æ/œ. New version /tmp/run/r2/LetterFinder.new.cs, tests in LetterFinderTests, R2Probe.cs is throwaway.
- 05:45 UTC pushed: #133 caf1034ca (label ci:fw-lite on, remove when the run is done), #277 018858ff0, #191 225d72be4 (71a34c1fa + small fix). Devin launched on all three. Left: CI, records, merge trial with everything.
- 05:43 Devin clean on all three. Bodies updated except CI lines. Waiting for CI (/tmp/run/r2/ci.sh); then remove label ci:fw-lite from #133, write CI lines, hand back.
- 06:20: Windows test of mine deadlocked (test only), fixed in 48f0c71a4 / #277 0540432fa. Waiting for the Windows job of the label run on #133, then remove the label, CI lines, hand back.
- 07:05 DONE. Heads: #133 48f0c71a4, #277 0540432fa, #300 58672502d, #191 225d72be4. Worktrees removed.
