# reviewcritic notes
## Own design, written before reading the design (14:32 UTC)
- One change type creates/updates a mark for a word. State on the mark: Reviewed | NotReviewed (string/open enum for "suggested/approved" later). Author and time come from the commit metadata, not from the JSON.
- What was seen = per-client heads: for each client that touched the word, its last (time,counter) this device had. Harmony sync already relies on "a client's commits are a prefix by time", so this is exact where sync is. Size = devices per word, not edits per word.
- A commit touching the word is unseen when its client is missing or it is later than that client's head. Can still say what changed since.
- Rule changes ("what counts as touching") don't stale old marks: head covers the commit whatever the rule says. A list or hash of ids does go stale when the rule grows.
- Weak spots to check: same client id with clock set back, copied databases, client id reused after re-download, FwHeadless client id, commits written with old dates.
- mark-all: one change per word in one or few commits; vector shared per change is ~70 bytes per client.
- One record per (word), later wins by commit order; alternative per reviewer: union of coverage. I lean per word, but later-wins can lose a mark that covers more -> becomes stale, which is the safe side.
- Id must be derived from the word id (two offline devices create the same record).
- FieldWorks untouched: separate object type, never in sync diff.
## Attacks found by reading (design + Harmony), to prove in LcmCrdt.Tests/Lab/ReviewMarkCriticTests
1. commit with a readable and an unreadable change to one word: Seen without it = never clearable or a missed edit. Fix idea: Seen = commits the device HAD; the mark's AuthoredModelVersion (stored by Harmony) says what it could read.
2. a patch of a newer field isn't OpaqueChange: Harmony skips it silently.
3. mark in the same commit as its edit (approval) is stale at once: the id isn't known before. Fix: own commit counts as seen.
4. later mark that saw less replaces one that saw more; "mark all" by somebody a week offline. Fix: keep the old one if it covers strictly more.
5. unmark that the later marker never saw is lost. Fix: put unmark commits in the wide list.
6. risk 8 (wrong clock wins for good) looks false: hybrid clock. But "written before" by time is unusable -> use model version.
7. id-hash: fails when two app versions have different rules; the list doesn't (subset). That decides it.
- 14:41 first run: 3 (same commit), 4 (saw less), 5 (unmark) fail on the prototype as predicted; 1, 2, 6 confirmed by passing tests. Script size.py: all ids 9 MB (4 MB zipped) for 20,000 words worked on in Lite; per device + count 6.2 (1.4); hash 3.5 (1.4). One word with 300 edits: 12 KB sent, 35 KB stored per mark.
## Verdict 14:52: keep the JSON, change what goes into Seen and how it applies
- Pushed. 37 of 37 lab tests pass with the two fixes in SetReviewMarkChange (own commit added to the record; strictly wider older mark stays).
- Unmark: only the storing is recommended; "later wins" test kept as it was. What to show is open.
- Trap of the "wider stays" rule: the list an app writes may never get narrower, or a word can't be cleared.
- Not run: lexbox server keeps AuthoredModelVersion (read in the code only: ChangeEntity<ServerJsonChange>); merge with #288; reset/re-import (read only); shorter ids.
