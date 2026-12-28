# search: claude/faster-search-table on develop
- Found: #125 (6415ca540, chunked delete) and #192 (skip unchanged, writing systems) already do most of it, but sit on the extra-fields stack with a migration. Porting #192's reviewed logic to develop instead of dfb5f4b39's, plus dfb5f4b39's single delete.
- PR 282, head 272404e60. Description source /tmp/run/search-pr.md, harness /tmp/run/keep/SearchHarness.cs, mutations /tmp/run/search-mut.sh/.txt
- linq2db bulk copy: literals turn NUL text into "0"; UseParameters cuts at 255 chars; RowByRow is right.
- Merge into dynamic-changes tried in wt/search-old: take this branch's conflict sides; 64 tests pass.
- Open: CI, Devin.
- Done: CI green and Devin clean at 272404e60. wt/search kept.
