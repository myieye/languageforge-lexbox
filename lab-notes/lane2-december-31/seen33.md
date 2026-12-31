# seen33 (started 14:11 UTC): worktree /root/wt/seen33, branch claude/lab-batch33b-lane2 from a60bcc4da. PR worktrees /root/wt/s33-<n>

- 14:35 fault 7 on #190 pushed (test first): Senses.ExampleSentences=null, .Translations=null, new .ExistingSentence[ws]; HasText = not blank. 20,000 entries / 36,000 examples: count 23 -> 85 ms, 37 -> 197 (translations), first 100 59 -> 222 ms. Task already filled the empty example; now asks for one per meaning, none beside a written one.
