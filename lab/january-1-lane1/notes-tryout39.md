# tryout39 (started 12:43 UTC, January 1)
Branch claude/lab-tryout39 from 4f4160096. Work folder scratchpad/t39 (/tmp/t39). Ports: A 5840, B 5841, server 5848, Postgres 5849, Vite 5845, repl 5847 (start it with /tmp/run/to39-repl.sh; an old repl that still has the port keeps running with the old lib).
Machine restarted at 13:43; world two (1,530 words) made again after it.
- Harness: LabServer.cs had a line left from a merge (`known = null`): every upload answered 500. Fixed on the branch.
- Harness: a browser without a persistent profile looks like lost drafts after a kill. Use launchPersistentContext.
- fwbulk with 120 edits a round deletes a 65-word project completely.
Fixed: topic lost after restart; Help & more below the screen; deletion in a FieldWorks project didn't say it is final; two names in the guide.
Open: see the report.
Robot, 220 steps, two devices, FieldWorks edits beside it (seed 3902): 195 texts, 12 missing, each in something deleted, merged by choice, or overwritten by a FieldWorks edit; all sides the same.
Processes stopped 14:03.
