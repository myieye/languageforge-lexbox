# Review of #276, written before reading tests/description/author notes
1. NAME OF A MISSING FILE (serious): AddLocalCopy uses MoveToFreePath without #265's OwnedPaths. #276 newly refetches missing files, so two media with one original name (IMG_0001.jpg, stored x and x-1), both missing: refetch 2 -> lands on x -> 1 "has" 2's file -> never refetched, wrong picture, served on to others under 1's id; uploaded under 1's id when pending with no recorded length. Needs #265.
2. Upload of a damaged pending file: UploadResource doesn't check the length (old, also #262).
3. No flush to disk in AddLocalCopy before the row is written: phone dies -> right length, zero content, then uploaded.
4. HTTP handler: UseProxy default true, AllowAutoRedirect true -> files could leave the local network.
5. NotEnoughSpace on one big file stops all smaller ones after it, each time.
6. 30 s limit covers hashing the whole file on the host (GET describe) and hash+copy (last PUT): very large files on slow phone -> stop at the same file each round.
7. Access: every media route goes through Authorized + AssertHosted; token 32 random bytes, only in memory, revoked by End/Leave. Checked at the start of each piece. No "remove one device" exists. Plain http same as text sync.
8. Two devices sending the same file/ different content for one id; ForgetLocalFile race.
9. Source changed/deleted during copying: hash, name of partial contains hash+length.
10. Closing: DisposeAsync awaits; hash of a big file not cancellable.
## Results (head 1b1751597)
- 1 proved by a failing test, fixed by merging #265 (130a47572). 4 fixed 61f95308a. Download-all race found+fixed 29140518a. 3 flush b7a1bb25d (untested). 2 tests added 1b1751597.
- 5,6: files are <=10 MB, so not a problem in practice. 2: open, pre-existing.
- 8,9,10: reasoned + random runs, no fault.
- Planted 11: 8 seen at once, 2 after new tests, 1 (dispose doesn't wait for the copy) not seen.
- Random: 28 rounds (in-memory db) + 56 (file db), 4 devices; 142 SIGKILLs in two runs (66 with 60 mid-file), 1,643 + 1,114 files. No wrong file. Taking out #265 again: found in every one of 6 runs.
- Later: Devin at 1b1751597 confirmed risk 2 as reachable during a repair -> fixed fd4cc9851 (upload skips damaged/missing, looks again before each), and 10c: own name back. Fuzz 75 rounds more at fd4cc9851, clean. Devin at fd4cc9851: 1 minor (list re-read per upload), left.
