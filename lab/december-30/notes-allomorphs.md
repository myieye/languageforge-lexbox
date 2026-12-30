# Notes: allomorphs
Branches: claude/allomorphs-show (from origin/develop a4187395b), claude/allomorphs-add on it. Worktree /home/user/wt/allomorphs.

## Risk list (written before coding, Dec 29)
### Verified in source (FieldWorks 7c93fe6, liblcm a970bcb, machine v3.9.6)
- HCLoader loads AlternateForms, then the lexeme form. Allomorph.IsWordValid rejects a form where an EARLIER one also fits,
  unless "FreeFluctuatesWith" (all neighbours between have equal constraints: environments, IsBound; affixes also inflection classes, required features, left-hand pattern). The fault is real.
- A new affix form with "[" (a pattern): "[...]" does NOT hide the lexeme form (same left-hand side, checked by running). Any other "[" is skipped by the parser without an environment, so it would silently do nothing. -> refuse "[" in new forms, like infixes.
- XAmple: only environments of earlier forms are negated; a new form has none. Not affected.
- Headword in another ws falls back to AlternateForms[0] (StringServices.FirstAlternateForm). Real.
### Show
S1 A save/sync touches allomorphs -> not on Entry. Test: UpdateEntry leaves them; JSON has none.
S2 Null for an affix process' environments; no type; no text; no lexeme form -> tests.
S3 Lite project shows an empty list = wrong answer -> NotSupported, feature flag off.
S4 Shown list belongs to another entry after fast switching -> compare the id.
S5 A failed load takes the entry editor down -> only the field is missing. 
S6 Position of the field/grid area breaks other views -> only in Classic, Playwright.
### Add
A1 HermitCrab stops recognising the lexeme form -> only its own type, no conditions, no "[".
A2 Wrong class of form for a type; half a form after failure; used/empty id; no text; unknown/audio ws.
A3 Headword or homograph number changes -> lexeme form needed in each ws of the new form.
A4 Anything else in the file changes -> compare file before/after.
A5 Type or conditions change between opening the dialog and saving -> checked again in the backend, in one place.
A6 Double add (double click, lost answer, retry) -> same id refused; UI looks first.
A7 Typed text lost on refusal -> dialog stays open.
A8 Text not normalised (NFD) -> normalisation wrapper; Other windows not told -> notify wrapper.
A9 Not undoable -> said in dialog and docs.
### HermitCrab checked by running it (package 3.9.6, small made-up entries, loader order): scratchpad/hc/T.cs
stem tap + bound tad: "taps" no longer parses; bound tap + stem tad: same; prefix with an environment + plain prefix: same.
Same type and no conditions: old and new form both parse.
## State (Dec 30, 00:35 UTC)
#328 show (ebd96acde) <- develop; #329 add (4171039c9) <- show; stack 330. #234, #241 closed. claude/lab-allomorphs-on-everything 39edf9f08 (from everything 025d501a7).
Good places for the reviewer to look:
- FwDataMiniLcmApi.Allomorphs.cs: HasConditions / NeedsOnlyAText are the heart. A lexeme form with a stem name is allowed on purpose (HermitCrab doesn't compare stem names); that case was only read, not run. Same for an abstract lexeme form.
- Retry after a lost answer with changed text: the first text stays, dialog closes, no message.
- Failed load of the list = field missing without a message.
- Clitic families, phrases: read in HCLoader, not run.
- Nothing ran in FieldWorks itself.
