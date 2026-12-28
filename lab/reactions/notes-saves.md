# saves (16:05 UTC start)
Worktrees: wt/saves (#133), wt/saves-s (#282), wt/saves-e (#277, later)
Plan #1: closing a project waits without limit; quitting waits via IHostedService on ProjectSaveQueue with 5 min cap; ConfigureAwait(false) in Save so a dead UI thread can't stall the queue; scopes cleaned side by side.
16:55: #133 5fe9e2e22 pushed (fix), #277 4e0068f85 (merge). 31+ random seeds and 21 kills for #282 clean so far (/tmp/claude-0/r1.log,k.log,t.log); my mutations: /tmp/claude-0/mut2.log. Job 3: wt/saves-r at #267 head, plan = one [Collection] on FlexBridgeMetadataCacheTests, UnreadableChangeTests, SyncWorkerTests; #164 is the product cure.
Open: Devin on 133/277(/282), descriptions, real-app try of quitting.
17:30: descriptions of 133, 277, 282 updated; Devin clean on 5fe9e2e22 and 4e0068f85. #282 unchanged, no fault. Patch for #267 in keep/267-liblcm-tests-one-by-one.patch; harness keep/SearchSecondReader.*, mutations keep/search-second-mut.sh. Real app: quitting old lost 2 edits, new saved both. Left: CI run 52343041790 (#277).
17:40 all done, CI green on 277
