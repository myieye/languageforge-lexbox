# bothreview (started 10:50)
## My own risk list, before reading the tests
1 translations (e43e2ad6c)
 a. FwData: order create-on-new vs remove-on-old. Collection diff of old example: RemoveTranslation(old, id) after the move -> deletes moved one (not deferred, unlike examples)
 b. Crdt: translations live inside ExampleSentence row (json): add + remove are separate changes per example, fine; but duplicate ids in two examples
 c. type of translation: old create = free; moved keeps type; literal/back
 d. text cleared then set: alternatives not known to Lite (audio ws, unknown ws) lost
 e. example deleted in the same sync before the new example is created (delete deferred?); sense deleted; entry deleted
 f. placeholder/empty ids: MissingTranslationId in FwData TryGetObject; Lite->FW with default id
 g. dry run api: CreateTranslation on example that doesn't exist
 h. UpdateExample/SyncFull from viewer: move accepted now, stale screens
 i. swap of two translations between two examples
 j. TryGetObject finds an id of an object of ANOTHER class -> factory create throws dup guid
 k. create of a NEW example whose Translations hold an existing id (CreateExampleSentence path uses CreateExampleSentenceTranslation too) incl. copies/restores: a copy with same translation id STEALS from living example
2 HasMovedIn
 a. moved in + moved out same word; b. moved thing deleted in FW -> now not in fwdata -> not kept, right; c. moved within deleted word between its senses; d. picture moved
 e. keep whole word with its own senses back; links (component both dirs), homograph, publishIn, subsenses; f. settle; g. sense moved to sense/word new in Lite; h. target deleted both sides; i. first diff takes the entry as still there -> 2nd creates again: ids equal? j. example moved into sense of deleted entry; k. parts whose sense moved to another word meanwhile
3 OrderPicker
 a. IQueryable vs list overload replays: only one fixed -> asymmetric; b. previousId null & next unknown because deleted (stale screen) -> new behaviour also first: same sense; c. NaN/0 orders negative; d. (null,null) both ids null? order must stay "append" when no position given; e. empty list value 1; f. movedId only item; g. result stored so replicas same; but reorder within replay?
- 11:00 findings by reading (to prove): F1 translation Remove from old example runs before Add -> object deleted, created anew as Free translation (type + unknown ws lost); F2 CRDT with same translation id in 2 examples (restored old example + the moved one): FW create steals it from the living example, next sync deletes there -> the removed check was protecting; F3 HasMovedIn true though FW itself moved the thing elsewhere -> deleted word comes back for nothing
- FixFwData gives unique translation ids (full-During: copy of X0 has T0 old, X1' has a new T1), so no double owner in FW.
- 11:10 table ZzSmallHistories (lab wt, throwaway): 400 single pairs, 2500 random (up to 3 ops each) before fix: sides equal + settled always; word back for nothing 1x, example lost 1x (Lite moves it inside a word that FW empties and deletes). After fix (parent compare in HasMovedIn) 1200 random: neither. MIRROR (FW moves into what Lite deleted) loses on both sides = develop's tested rule "deletion wins".
- branches local: claude/moved-translation (wt br-dev), claude/first-stays-first on #260 (wt br-first), claude/moved-into-deleted (wt br-keep), lab in wt bothreview (branch bothreview-lab)
- 11:25 pushed claude/moved-translation, PR opened; queue logs br-q3..q6.log
- 11:32 PRs 369 (moved-translation 01d77ad46), 370 (first-stays-first a23f9b374, CI 52740199776), 371 (moved-into-deleted fa0ee471c); Devin launched on each. left: lmid test+push, lab test+push+CI
- 11:36 Devin on 369 (type lost when example deleted at once), 370 (3rd item jumps over), 371 (stale component link, needless keep, component order) - all real, fixed in worktrees, being tested q7-q9; then amend? no: new commits, push, update bodies (COMMIT rows), merge into lab, push lab + CI
- 12:00 all pushed, throwaway table kept in /tmp/run/br-ZzSmallHistoriesTests.cs (put in FwLiteProjectSync.Tests; BR_MODE/BR_COUNT/BR_SEED/BR_OUT)
