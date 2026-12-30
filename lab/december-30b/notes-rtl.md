# Lane 3, right-to-left and small faults (December 30, 10:38 to 11:50)
- Direction: RightToLeftScript of liblcm isn't in MiniLcm's WritingSystem. Chosen: derived from the code (text-direction.ts), auto where uncertain. Vernacular without a script subtag -> auto; analysis with a known script -> ltr, so an English note starting with an Arabic word stays.
- Combined branch: glosses/definitions with a known ws use directionFor; AddWords (lane 2) keeps dir=auto; merge screens, captions auto.
- Follow-up ideas: isolate words inside sentences ("Delete ...?", toasts); FieldWorks' own direction as a stored property (needs a decision).
- #133 7bf5549d9 not merged up into #167/#185/#277; the solved clash is dda872434 on claude/lab-rtl-on-batch26. When the newer save answers while it is looked up what was deleted, the message never appears.
- Cut rows: with #162's match line, isCutOff in EntryRow.svelte (lab only) must go along when #367 and #162 meet.
- Test data for the demo must have complete entries (clone an existing one; no copied picture ids) or combined screens fail.
