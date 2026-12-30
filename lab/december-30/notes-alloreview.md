# alloreview notes. Own risk list (before description, tests, author's notes)
1. New form breaks parser/HC/XAmple: wrong class (stem vs affix), IsAbstract, no morph type, duplicate w/o conditions.
2. Order: new allomorph after existing ones (elsewhere ordering) -- parser picks first; lexeme form is last. FW inserts where?
3. Morph type derived from text markers ("-a") - FW does; ours may store "-a" literally in Form.
4. Homograph renumbering/headword changing by adding. Shouldn't.
5. Conflict with the lexeme form / duplicates in other entries.
6. ws: only current/vernacular; audio ws gets text; ws not in project crash; empty; multi ws forms.
7. Normalisation NFD on store, compare.
8. Lost answer -> retry creates second (not removable). ID chosen by client? retry with changed text.
9. double click; closed dialog mid-save; dialog on another entry; entry deleted; stale list.
10. Two windows; list not refreshed. Notify.
11. Wrong entry when the user navigates.
12. CRDT projects: refuse by API, HTTP route, MiniLcm import; feature flag.
13. Sync: FwHeadless/dry run/other IMiniLcmApi wrappers miss method -> default interface method.
14. S&R merge: owned sequence both-add = both kept, order ambiguous. GUID collisions if deterministic.
15. half-way fail: UoW rollback.
16. Fail to load: missing field silently.
17. Undo stack / save persisted.
18. Permission: read-only FwData? View role.
FW check: FW's MakeMorph/CreateAllomorph/insert: append to AlternateForms, morph type of lexeme form (MoForm.SetDefaultValuesAfterInit), IsAbstract false, no env/stem name. Same as ours.
HC proof: new N sits directly before lexeme form L (HC reads alternates then L); equal constraints => L fluctuates freely; A..N same as A..L before. StemName isn't part of HC constraints: OK. Adding can't stop a word from parsing.
XAmple: only envs of earlier forms are negated; fine. sena-3: 1440 of 1462 can get a form; 17 conditions (12 of 57 prefixes), 5 discontiguous phrases.
Fixed: load failure silent (show), RTL order (bdi, show), lost answer + changed text silent (add), error swallowed when form was added but save threw (add). Backend tests missing for: differs in one ws, blank 2nd ws, same text other type.
Mutations (backend): insert-first, abstract, no-lexform-text, nfd-off, dup-lexeme-only, msenvfeatures caught; dup-any-ws, shown-empty-ws, dup-type survived -> tests added.
Also fixed: infix positions listed (show, Devin). Four backend tests added; all then caught. Real backend tried on lab: double click, two windows. State: see final report.
