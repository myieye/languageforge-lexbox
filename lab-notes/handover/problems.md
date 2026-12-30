# What could mislead you, and what must go together

State of December 30, 2026. L is the lexbox fork, H the Harmony fork. Nothing here has been closed or changed.

## The ten most important problems

1. **Everything was tried against a `develop` from December 23.** The forks haven't been brought up to date since, so conflicts with newer real work are unknown.
2. **Four pull requests can't be merged as they are:** L316, L332, L349 and L355. Their branches contain all of #149.
3. **Some fixes exist only in #149,** see the next table. A branch can be green and well reviewed, and still have a fault that is long fixed elsewhere.
4. **Many green or red marks mean nothing.** 39 pull requests had no CI run at their head, because their base isn't `develop`. That includes most of releases 2 and 3 and 13 of the 19 for Harmony. For five of them the last run was red (L288, L290, L302, L308, L314). And 22 are red only because of WebKit tests that L139 steadies.
5. **#149 itself is red at its head** (ed81b7891): two test files with two devices. The cause is a test that looks for the old label of a button that L332 renamed. It is fixed on `claude/lab-batch25`. The unit and screen tests of that commit were cancelled, so its last full green state is 04bbbca87.
6. **110 of the 202 branches can't be rebased.** They hold merges with solved conflicts, and the fork's way of moving a branch to the real repository is a rebase. README.md has another way.
7. **19 replaced pull requests are still open,** nine of them large and with long review records (L154, L168, L177, L224, L255, L256, L268, L273, L280). Their code is gone from #149. L195 and L226 still stand on them.
8. **The row "In the combined branch" is often wrong; use the column "In #149" of the table instead.** 88 records say no although the branch is in #149. 30 records say "In the combined branch: yes" for an older commit: the newest commits of these branches are only in the next batch, or not in #149 at all: L117, L191, L287, L292, L316, L349, L351, L352, L355 to L364, H20 and H21.
9. **L305 changes the names stored in links, and only its author has read it.** The same goes for H21, L362 and L363, which are in the path of every replay or list. L320 has no review record at all.
10. **The formats of custom fields, reversal entries and variants are still provisional.** They were compared with another design only from its description, because its code isn't on the fork. After release 2 they can't change.

## Fixes that a branch lacks

| Branch | Lacks | From |
| --- | --- | --- |
| L288 | Texts that FieldWorks wrote on a meaning are lost, if FW Lite had merged it into one that is in another word by now | 704b23033 |
| L320 | A file that was deleted on both devices stops every announcement of that sync | 7948ec51d |
| L288 with L272, the second one | Undoing a merge after FieldWorks swapped the lexeme form | d428267ad, 1999b4bba, 3781fb158 |
| L288 with L302, the second one | Undoing an older note takes the text along that a merge had joined to it | 79ac67060 |
| L288 with L202, the second one | Custom texts follow a merge and its undo | `CustomTextMerge` on `claude/lab-batch25` |
| L288 with L308, the second one | The sync moves the subsenses, not the meanings around them | 540355dc7 |
| L304 with L283 and L288 | What counts as a change of a word when links and merges are in | 5f3baecfa, 270e46dbf |
| L319 with L243 | Words in texts follow a meaning that moves and is then combined | 5183119d1 |
| L276 with H6 | One file that fails doesn't stop the uploads of the others | 7858259d0 |
| L303 with L133 | Other offline edits of a word survive when a custom text conflicts | 40ae94734 |
| L353 with L303 | A project shows its words only when the custom fields are known | cc41b7197 |

## What must go together

- **H3 not without H2. H16 not without H4.** H20 best with H3.
- **L267 not without L123 and L180. L269 and L275 not without L267.** L324 best with L164.
- **L243 not without L171.** L171's branch has a test that L243 corrects.
- **L288 not without L243 and L111:** undoing a merge could take the part of speech from a meaning in FieldWorks.
- **L281, L283, L284, L288 and L293 in one release.** They are one model version.
- **L202 and L314 in one release,** for the same reason.
- **L304 not before links, variants, custom fields and L308:** their first sync would make every reviewed mark outdated.
- **L260 with or after L138,** and L308 with L260.
- **L315 with L344,** or servers that start together can fail when several migrations wait.
- **Server before the apps:** L259 and every release from release 2 on. For release 1 both orders work.
- **No way back:** after release 2, never to a version before release 1. After an app that edits reversal entries, no server without them.

## What I would close

| Pull request | Because |
| --- | --- |
| L154, L168, L177, L224, L255, L256, L268, L273, L280 | Replaced by L283, L284, L285, L288 and L298 |
| L96, L73, L74, L13, L109, H1 | Replaced by L296, L162, L133, L181, L281, H17 |
| L66, L68, L244, L187 | Contained in L183, L218, L257, L181 |
| L69, L88 | Replaced by L173, and by L290 with L193. Look at "Try again" in L69 first |
| L205, L206, L209 to L213, L215, L216, L246, L249, L250, L252, L253, L93 | Experiments. The result is built elsewhere, see the table |

The 37 marked "old" are from before December 23. Compare them with the real repository, which this session can't read: some may be merged there already. L17 and L110 wait for a decision.

## What I would correct

| Where | What is wrong |
| --- | --- |
| L202, L203 | Called a prototype. L202 still says that nothing shows custom fields and that the sync isn't started |
| L195, L226 | Need a new base: L285 and L284 |
| L189, L198, L201, L222, L233, L235, L245, L257 | Tell the reader to look at pull requests that were replaced |
| L222, L233, L257 | Give other model version numbers than the final ones (4 links, variants and merging, 5 custom fields, 6 reversal entries) |
| L207 | Its warning contradicts L214 |
| L320, L204, H8, H10 | No review record in the usual form. H8, H10 and L204 have one in prose |
| L126, L132, L185, L203, L296, H2 | The record names a commit that isn't in the branch, mostly from before the branch was rewritten |
| L117, L118, L119, L122, L131 | The record says that a review was done, but not at which commit |
| L305, L322 | The record says "not in the combined branch", but they are in it |
| L298, L254 | Their base is a frozen copy of other work. It must become L293 and L251 |
| L167, L185 | Conflict with their own base, which moved on |
| #149 | Its table names older commits for about 30 pull requests |
| L111, L123 to L127, L133 to L135, L143, L144, L107, L279 | Not marked as drafts, unlike all others. That doesn't mean that they are more ready |
