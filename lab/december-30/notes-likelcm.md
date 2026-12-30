# Notes: likelcm (Behave like LibLCM: headwords without the default language, circumfix parts)
Started Dec 30. Worktree /home/user/wt/likelcm, lab later /home/user/wt/likelcm-lab. FLEx source: scratchpad/lcm.

## Circumfix: how FLEx does it
InsertEntryDlg refuses a circumfix unless every text splits at space/period (StringServices.GetCircumfixLeftAndRightParts).
LexEntryFactory.Create -> MoAffixAllomorphFactory.CreateCircumfix: whole IsAbstract=true, AlternateForms = [prefix or infix, suffix or infix]; markers stripped; infix part gets HandleInfix position. Other writing systems via SetLexemeFormAlt (only Prefix/Suffix parts, an infix part's other texts stay empty = oversight).
Parser: HCLoader pairs each prefix with each suffix form; without both it skips the word.
CreateCircumfix can't be called: needs a sense, replaces the lexeme form.
## Risk list, written before coding
C1 Existing circumfixes change -> only in CreateEntry. Test: edited old one stays without parts, second sync writes nothing.
C2 A text that can't be split (typed in an older app, plugin) -> liblcm's factory would make "ab" both prefix and suffix. FLEx's dialog refuses. -> no parts for it. Test.
C3 Text around spaces: trailing space makes the right part empty -> trim. But never write the whole form again, a trimmed one would differ from the CRDT -> sync sees an edit. Test text unchanged.
C4 Recordings: file name "a.wav" would be split at the period -> skip audio. Test.
C5 Several languages: parts in each; default one empty. Test.
C6 Infix halves need a position (#294) -> branch is based on it. Test against liblcm's factory.
C7 Sync sees the parts as an edit / morph type read from a part -> PrimaryMorphType = lexeme form's. Test two syncs.
C8 Delete+restore, parts twice -> parts owned by the entry. Test? by reading: owned.
C9 Homographs: MorphTypes includes the parts, as in FLEx.
C10 #328's test ListsBothHalvesOfACircumfix adds halves itself -> will have four on the lab branch, adapt.
C11 Changing the word's text later: FLEx's edit screen doesn't change the parts either -> left.
## Headwords without the default language, measured on sena-3 (lab-notes/lcm/headword-probe.cs.txt on the lab branch)
FLEx: HeadWord "???", MLHeadWord[default] empty (blank cell in the list), sorted as "???" near the top, homograph number 0, only the default language counts for numbers.
FW Lite, both project kinds: sorted at the top, number 0, found by search in any language, list shows the other language. Same order on both sides. Second sync writes nothing. sena-3: 0 of 1462 words are such.
Different: name on a link was empty in CRDT; in FieldWorks projects a citation form in another language won over the lexeme form in the default one. -> claude/link-names-other-language (both: per language, first with a headword).
Left: a word whose text is literally "???" (numbered in Lite until the sync); FLEx's fallback to the first allomorph (Lite doesn't have allomorphs); homographs by the "homograph writing system" instead of the first vernacular; Entry.Headword() in stored snapshots (upstream issue 1284, read back only where no query fills it).
Cost: 30,000 links 0.06 s -> 0.2 s in SQLite.
## State 02:25 UTC
#337 claude/circumfix-parts-like-flex 6c64d41be (on #294); #338 claude/link-names-other-language 078727934 (develop). Lab: claude/lab-lcm-rest-on-everything (from 025d501a7).
CI: #338 run 52660971699, #337 run 52658985960.
Now: three new comparisons in SyncChecks/FlexJudge (merge with combined senses twice, nested list items), uncommitted in likelcm-lab, waiting for a slot: /tmp/run/likelcm-sc4.log
## Done, 03:00 UTC
Lab 1d11f0ba7, CI run 52664398073. Details for merging and the new comparisons: lab-notes/lcm/rest.md on claude/lab-lcm-rest-on-everything. No CI result read.
