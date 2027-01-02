# What could mislead you, and what must go together

State of January 1, 2027. L is the lexbox fork, H the Harmony fork. Nothing here has been closed or changed.

## The most important problems

1. **Open pull requests in the real repository clash with this work, some without a conflict in git.** [upstream.md](upstream.md) has them. `develop` itself had nothing new on December 31.
2. **Release 3 has no branch yet.** It is what #149 has beyond release 2. Pieces that join two features are only there, in commits that start with `[combined]` or `[joins`.
3. **Some fixes exist only in #149 or in a release,** see the next table. A branch can be green and well reviewed, and still have a fault that is long fixed elsewhere. So review releases 1 and 2 on their branches, not pull request by pull request.
4. **"Missing from #149" in the table means commits, not code.** Since batch thirty-six many fixes were carried over as commits of their own, so about 80 branches look as if their newest commits were missing. #149's table names the copies.
5. **Many green or red marks mean little.** 78 pull requests had no CI run at their head, because their base isn't `develop`. Another 23 are red only because of WebKit tests that L139 steadies, and in 14 the run was stopped. The eight that are red for another reason:

   | Pull request | Why |
   | --- | --- |
   | L320, L324 | `LeavingWhileWaiting_WithdrawsTheRequestOnTheHost`, which fails at random. L179 cures it |
   | L430 | A time limit, 6.2 instead of 6 seconds on a busy runner. The same test passes on #149, and here in 1 second |
   | L432 | Its own test, in WebKit on a desktop screen: the button isn't free. **Not explained.** #149 has a later version of both the code and the test, which passes. Take that one |
   | L376 | Lint, and the story `DeleteKeepsOtherRows`, which still looks for a button called "Delete project". It is only meant to be merged last |
   | L281 | Chance. Another test clears the connection pools, and a new connection reads the index settings once more, which the test counts. #149 has a test that doesn't count that |
   | L127 | In WebKit, two tests that ran into the limit of 30 seconds, one of them about deleting a picture. Both are green on #149. Not looked at any further |
   | L323 | The iOS build was stopped. Not looked at any further |

   **A run that was stopped can hide a red test,** because GitHub only says "cancelled". L427 had one, in its own new test: the test was wrong, and is cured (394008fe5). L251 has four in WebKit that ran into the time limit, one of them its own ("the app stops during the upload"). All four are green on #149. Of 16 others most jobs had been stopped before they began, so they were run again on January 2. L151, L178, L199, L202, L312, L343, L358, L363, L369, L408, L425 and L426 are green now. L132, L331 and L371 are red because of WebKit tests that L139 steadies; L371 also because of a test of the local sync, `WhenTheHostMovesToANewAddress_TheJoinerFindsItAgain`, which that pull request doesn't touch and which is green on #149. In L167 the browser tests were stopped by their time limit, with no failure up to there.

6. **141 of the 289 branches can't be rebased.** They hold merges with solved conflicts. README.md has another way.
7. **22 replaced pull requests are still open.** L316, L332, L349 and L355 contain all of #149; L365, L374, L375 and L376 are the same without it.
8. **No review record in the usual form:** H2, H8, H10, L117 to L119, L122, L126, L131, L132, L141, L185, L203, L204, L296, L365, L404, L406, L424, L425, L427, L431, L435. Most have one that leaves something out, for example the commit.
9. **Ten conflict with their own base,** which moved on: L141, L197, L232, L267, L283, L301, L319, L321, L388, L407. In the releases and in #149 that is solved.
10. **The stored formats can't change after release 2.** They were decided on December 31, after both designs were read and tested. ADRs 0003 to 0005 in L314 have the reasons.

## Fixes that a branch lacks

The rows with L288, L283, L202, L243 and L319 are solved in release 2.

| Branch | Lacks | From |
| --- | --- | --- |
| L288 | Texts that FieldWorks wrote on a meaning are lost, if FW Lite had merged it into one that is in another word by now | 704b23033 |
| L320 | A file that was deleted on both devices stops every announcement of that sync | 7948ec51d |
| L288 with L272, the second one | Undoing a merge after FieldWorks swapped the lexeme form | d428267ad, 1999b4bba, 3781fb158 |
| L288 with L302, the second one | Undoing an older note takes the text along that a merge had joined to it | 79ac67060 |
| L288 with L202, the second one | Custom texts follow a merge and its undo | `CustomTextMerge` on `claude/lab-release2-together` |
| L288 with L308, the second one | The sync moves the subsenses, not the meanings around them | 540355dc7 |
| L304 with L283 and L288 | What counts as a change of a word when links and merges are in | 5f3baecfa, 270e46dbf |
| L319 with L243 | Words in texts follow a meaning that moves and is then combined | 5183119d1 |
| L276 with H6 | One file that fails doesn't stop the uploads of the others | 7858259d0 |
| L303 with L133 | Other offline edits of a word survive when a custom text conflicts | 40ae94734 |
| L353 with L303 | A project shows its words only when the custom fields are known | cc41b7197 |

## What must go together

Releases 1 and 2 already have what belongs together. This is for who takes single ones.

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
| L316, L332, L349, L355 | The same without #149: L365, L376, L375, L374 |
| L154, L168, L177, L224, L255, L256, L268, L273, L280 | Replaced by L283, L284, L285, L288 and L298 |
| L96, L73, L74, L13, L109, H1 | Replaced by L296, L162, L133, L181, L281, H17 |
| L66, L68, L244, L187 | Contained in L183, L218, L257, L181 |
| L69, L88 | Replaced by L173, and by L290 with L193. Look at "Try again" in L69 first |
| L205, L206, L209 to L213, L215, L216, L246, L249, L250, L252, L253, L93 | Experiments. The result is built elsewhere, see the table |

The 37 marked "old" are from before December 23. Compare them with the real repository, which the agents couldn't read through the API: some may be merged there already. L17 and L110 wait for a decision.

## What I would correct

| Where | What is wrong |
| --- | --- |
| L195, L226 | Need a new base: L285 and L284 |
| L189, L198, L201, L222, L233, L235, L245, L257 | Tell the reader to look at pull requests that were replaced |
| L222, L233, L257 | Give other model version numbers than the final ones (4 links, variants and merging, 5 custom fields, 6 reversal entries) |
| L207 | Its warning contradicts L214 |
| L320, L204, H8, H10 | No review record in the usual form. H8, H10 and L204 have one in prose |
| L126, L132, L185, L203, L296, H2 | The record names a commit that isn't in the branch, mostly from before the branch was rewritten |
| L117, L118, L119, L122, L131 | The record says that a review was done, but not at which commit |
| L298, L254 | Their base is a frozen copy of other work. It must become L293 and L251 |
| L167, L185 | Conflict with their own base, which moved on |
| L111, L123 to L127, L133 to L135, L143, L144, L107, L279 | Not marked as drafts, unlike all others. That doesn't mean that they are more ready |
