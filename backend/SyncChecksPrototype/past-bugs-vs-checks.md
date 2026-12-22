# Past FwLite, FwHeadless and Harmony bugs, and what would catch them

121 distinct bugs, merged from 241 issues and PRs. Scope: bugs that lose, change, hide or block data. Pure layout bugs and Lexbox website bugs are left out.

- **Caught in a real run**: I recreated the bug, or it is still open, and a check failed on it.
- **Should catch**: my judgement from reading the issue or PR. Not run.
- **Needs addition X**: missed by the original five checks. See the additions below.
- **Not covered**: needs an ordinary test.

## Additions

- **A.** Check the changes written, not only the end result
- **B.** Include media files in every scenario
- **C.** Compare every file in the FLEx repository, not only the main data
- **D.** Add an untidy project: missing names, styled text, odd links
- **E.** Add a very large project with time limits
- **F.** Ask both sides the same question: searches, filters, headwords, list order
- **G.** Simulate hostile conditions: wrong clocks, restored backups, two windows, daylight saving
- **H.** Test the screen, including updates arriving while someone types
- **I.** Run the merge scenario once inside the shipped container

## FLEx and FwLite sync

| Bug | Issues and PRs | Check | Result |
|---|---|---|---|
| Adding publications support wiped "Publish In" in FLEx | [#1912](https://github.com/sillsdev/languageforge-lexbox/issues/1912) | Upgrade | **Caught in a real run** |
| Send/Receive rolled back, then FwLite edits were lost | [#2052](https://github.com/sillsdev/languageforge-lexbox/issues/2052) [#2069](https://github.com/sillsdev/languageforge-lexbox/issues/2069) | Simulator | **Caught in a real run** |
| Merge silently dropped FLEx edits and reported success | [#2508](https://github.com/sillsdev/languageforge-lexbox/issues/2508) [#2513](https://github.com/sillsdev/languageforge-lexbox/issues/2513) | Simulator (also needs addition I) | **Caught in a real run** |
| Senses moved between entries in FLEx were lost | [#2251](https://github.com/sillsdev/languageforge-lexbox/issues/2251) [#2252](https://github.com/sillsdev/languageforge-lexbox/issues/2252) | Replay | **Caught in a real run** |
| Example sentences moved between senses were lost | [#2577](https://github.com/sillsdev/languageforge-lexbox/issues/2577) [fork#16](https://github.com/myieye/languageforge-lexbox/issues/16) [fork#45](https://github.com/myieye/languageforge-lexbox/issues/45) | Replay | **Caught in a real run** |
| Writing system order not synced | [#1887](https://github.com/sillsdev/languageforge-lexbox/issues/1887) [#1890](https://github.com/sillsdev/languageforge-lexbox/issues/1890) | Replay | **Caught in a real run** |
| Empty reference made every second sync rewrite data | [#2035](https://github.com/sillsdev/languageforge-lexbox/issues/2035) [#2036](https://github.com/sillsdev/languageforge-lexbox/issues/2036) | Replay | **Caught in a real run** |
| Accented text not normalized, so sync echoed changes | [#2146](https://github.com/sillsdev/languageforge-lexbox/issues/2146) [#2318](https://github.com/sillsdev/languageforge-lexbox/issues/2318) | Footprint | **Caught in a real run** |
| Sync wrote pointless reorder changes | [#2304](https://github.com/sillsdev/languageforge-lexbox/issues/2304) | Footprint (only after addition A) | **Caught in a real run** |
| Deleting a complex form crashed sync | [#2373](https://github.com/sillsdev/languageforge-lexbox/issues/2373) [#2374](https://github.com/sillsdev/languageforge-lexbox/issues/2374) | Footprint | **Caught in a real run** |
| Edited in FLEx, deleted in FwLite: sync crashed | [#2361](https://github.com/sillsdev/languageforge-lexbox/issues/2361) [#2367](https://github.com/sillsdev/languageforge-lexbox/issues/2367) | Simulator | **Caught in a real run** |
| Deleting a part of speech deleted its children in FLEx | [#3145](https://github.com/sillsdev/languageforge-lexbox/issues/3145) | Footprint | **Caught in a real run** |
| Changing one sense's part of speech changes others | [#3246](https://github.com/sillsdev/languageforge-lexbox/issues/3246) [fork#111](https://github.com/myieye/languageforge-lexbox/issues/111) (open) | Footprint | **Caught in a real run** |
| Homograph numbers drift between the two sides | [#3246](https://github.com/sillsdev/languageforge-lexbox/issues/3246) [fork#89](https://github.com/myieye/languageforge-lexbox/issues/89) (open) | Footprint | **Caught in a real run** |
| First component adds an extra complex form type | [#3246](https://github.com/sillsdev/languageforge-lexbox/issues/3246) [fork#87](https://github.com/myieye/languageforge-lexbox/issues/87) [fork#88](https://github.com/myieye/languageforge-lexbox/issues/88) (open) | Footprint | **Caught in a real run** |
| Morph type edits don't reach FLEx | [#3246](https://github.com/sillsdev/languageforge-lexbox/issues/3246) [fork#87](https://github.com/myieye/languageforge-lexbox/issues/87) (open) | Replay | **Caught in a real run** |
| Circumfix created without FLEx's left and right parts | [#3224](https://github.com/sillsdev/languageforge-lexbox/issues/3224) (open) | FLEx judge | **Caught in a real run** |
| Writing system shared by both lists gets out of sync | [#2762](https://github.com/sillsdev/languageforge-lexbox/issues/2762) [#2770](https://github.com/sillsdev/languageforge-lexbox/issues/2770) (open) | Footprint | **Caught in a real run** |
| Writing system hidden in FLEx breaks every sync | [#2229](https://github.com/sillsdev/languageforge-lexbox/issues/2229) [#3204](https://github.com/sillsdev/languageforge-lexbox/issues/3204) (open) | Replay | **Caught in a real run** |
| Component linked to a sense of another entry crashes sync | [#3237](https://github.com/sillsdev/languageforge-lexbox/issues/3237) (open) | Footprint | **Caught in a real run** |
| Translations without ids break later edits and echo | [#2868](https://github.com/sillsdev/languageforge-lexbox/issues/2868) (open) | Footprint | **Caught in a real run** |
| Part of speech abbreviation isn't synced (counted as unsupported) | [#3091](https://github.com/sillsdev/languageforge-lexbox/issues/3091) (open) | Replay | **Caught in a real run** |
| Clearing text in a writing system ending in a digit breaks sync | new, no issue found (open) | Replay | **Caught in a real run** |
| Pictures moved to another sense blocked sync | [#3002](https://github.com/sillsdev/languageforge-lexbox/issues/3002) | Replay, Footprint | Should catch |
| Components pointing at moved senses crashed sync | [#2234](https://github.com/sillsdev/languageforge-lexbox/issues/2234) [#2250](https://github.com/sillsdev/languageforge-lexbox/issues/2250) | Replay | Should catch |
| Fields couldn't be cleared in FLEx projects | [#1711](https://github.com/sillsdev/languageforge-lexbox/issues/1711) [#1713](https://github.com/sillsdev/languageforge-lexbox/issues/1713) | Footprint | Should catch |
| First translation of an example wasn't saved | [#1621](https://github.com/sillsdev/languageforge-lexbox/issues/1621) | Footprint | Should catch |
| Reordering with subsenses put the sense in the wrong place | [#1645](https://github.com/sillsdev/languageforge-lexbox/issues/1645) | Footprint | Should catch |
| Only the first of several translations was kept | [#1948](https://github.com/sillsdev/languageforge-lexbox/issues/1948) | Replay | Should catch |
| Part of speech couldn't be cleared | [#1963](https://github.com/sillsdev/languageforge-lexbox/issues/1963) [#2051](https://github.com/sillsdev/languageforge-lexbox/issues/2051) | Footprint | Should catch |
| New entries had no morph type in FLEx | [#1807](https://github.com/sillsdev/languageforge-lexbox/issues/1807) [#1808](https://github.com/sillsdev/languageforge-lexbox/issues/1808) | FLEx judge | Should catch |
| FLEx merge restored a deleted entry, then sync broke | [#2060](https://github.com/sillsdev/languageforge-lexbox/issues/2060) [harmony#54](https://github.com/sillsdev/harmony/issues/54) [harmony#55](https://github.com/sillsdev/harmony/issues/55) | Simulator | Should catch |
| FwHeadless stuck with commits it never sent | [#2059](https://github.com/sillsdev/languageforge-lexbox/issues/2059) | Simulator | Should catch |
| Sending failed but sync reported success | [#2057](https://github.com/sillsdev/languageforge-lexbox/issues/2057) | Simulator | Should catch |
| Merge rollback wasn't reported | [#1888](https://github.com/sillsdev/languageforge-lexbox/issues/1888) | Simulator | Should catch |
| Half-finished syncs replay changes | [#2062](https://github.com/sillsdev/languageforge-lexbox/issues/2062) [#2512](https://github.com/sillsdev/languageforge-lexbox/issues/2512) (open) | Simulator | Should catch |
| Failed import could never resume | [#1735](https://github.com/sillsdev/languageforge-lexbox/issues/1735) [#1753](https://github.com/sillsdev/languageforge-lexbox/issues/1753) | Simulator | Should catch |
| New items referring to each other crashed sync | [#1251](https://github.com/sillsdev/languageforge-lexbox/issues/1251) [#1264](https://github.com/sillsdev/languageforge-lexbox/issues/1264) [#1592](https://github.com/sillsdev/languageforge-lexbox/issues/1592) [#1594](https://github.com/sillsdev/languageforge-lexbox/issues/1594) [#1944](https://github.com/sillsdev/languageforge-lexbox/issues/1944) [#1945](https://github.com/sillsdev/languageforge-lexbox/issues/1945) | Replay | Should catch |
| Duplicate complex form components | [#1433](https://github.com/sillsdev/languageforge-lexbox/issues/1433) [#1541](https://github.com/sillsdev/languageforge-lexbox/issues/1541) [#1560](https://github.com/sillsdev/languageforge-lexbox/issues/1560) [#1563](https://github.com/sillsdev/languageforge-lexbox/issues/1563) [#1615](https://github.com/sillsdev/languageforge-lexbox/issues/1615) | Simulator | Should catch |
| Duplicate complex form types | [#1737](https://github.com/sillsdev/languageforge-lexbox/issues/1737) [#1796](https://github.com/sillsdev/languageforge-lexbox/issues/1796) [#1914](https://github.com/sillsdev/languageforge-lexbox/issues/1914) | Simulator | Should catch |
| Deleting a part of speech blocked sync | [#1915](https://github.com/sillsdev/languageforge-lexbox/issues/1915) [#1919](https://github.com/sillsdev/languageforge-lexbox/issues/1919) | Footprint | Should catch |
| Circular complex forms | [#1401](https://github.com/sillsdev/languageforge-lexbox/issues/1401) | Simulator | Should catch |
| Writing system name read from the wrong field | [#2464](https://github.com/sillsdev/languageforge-lexbox/issues/2464) | Footprint | Should catch |
| Reading ids that FLEx doesn't have broke sync | [#1972](https://github.com/sillsdev/languageforge-lexbox/issues/1972) [#1991](https://github.com/sillsdev/languageforge-lexbox/issues/1991) [#2070](https://github.com/sillsdev/languageforge-lexbox/issues/2070) | Replay | Should catch |
| Some morph types couldn't be created in FLEx | [#2108](https://github.com/sillsdev/languageforge-lexbox/issues/2108) | FLEx judge | Should catch |
| Changing semantic domains failed | [#1090](https://github.com/sillsdev/languageforge-lexbox/issues/1090) [#1098](https://github.com/sillsdev/languageforge-lexbox/issues/1098) [#1099](https://github.com/sillsdev/languageforge-lexbox/issues/1099) | Footprint | Should catch |
| Fields silently dropped when objects were copied | [#1304](https://github.com/sillsdev/languageforge-lexbox/issues/1304) [#1488](https://github.com/sillsdev/languageforge-lexbox/issues/1488) [#2322](https://github.com/sillsdev/languageforge-lexbox/issues/2322) | Footprint | Should catch |
| Reordering items didn't work | [#1988](https://github.com/sillsdev/languageforge-lexbox/issues/1988) | Footprint | Should catch |
| Reusing an id overwrites data or breaks the project | [#1931](https://github.com/sillsdev/languageforge-lexbox/issues/1931) [fork#96](https://github.com/myieye/languageforge-lexbox/issues/96) | Footprint | Should catch |
| Styled text flattened when edited | [#1307](https://github.com/sillsdev/languageforge-lexbox/issues/1307) | Footprint, needs styled text in the data | Needs addition D |
| Missing names or lexeme forms broke import | [#1407](https://github.com/sillsdev/languageforge-lexbox/issues/1407) [#1546](https://github.com/sillsdev/languageforge-lexbox/issues/1546) [#1799](https://github.com/sillsdev/languageforge-lexbox/issues/1799) [#3189](https://github.com/sillsdev/languageforge-lexbox/issues/3189) | Replay | Needs addition D |
| Entries with several complex form references | [#1538](https://github.com/sillsdev/languageforge-lexbox/issues/1538) [#3246](https://github.com/sillsdev/languageforge-lexbox/issues/3246) (partly open) | Replay | Needs addition D |
| Reversal-index parts of speech shown as normal ones | [#2084](https://github.com/sillsdev/languageforge-lexbox/issues/2084) | FLEx judge | Needs addition D |
| Settings files deleted in FLEx keep coming back | [#2506](https://github.com/sillsdev/languageforge-lexbox/issues/2506) (open) | Simulator | Needs addition C |
| Long syncs lost their FLEx project mid-run | [#2050](https://github.com/sillsdev/languageforge-lexbox/issues/2050) [#2500](https://github.com/sillsdev/languageforge-lexbox/issues/2500) [#2875](https://github.com/sillsdev/languageforge-lexbox/issues/2875) | Simulator | Needs addition E |
| Merge or repair tool missing or broken in the shipped container | [#2244](https://github.com/sillsdev/languageforge-lexbox/issues/2244) [#2405](https://github.com/sillsdev/languageforge-lexbox/issues/2405) | Simulator, in the shipped container | Needs addition I |

## Media files

| Bug | Issues and PRs | Check | Result |
|---|---|---|---|
| Rollback lost new media files | [#1870](https://github.com/sillsdev/languageforge-lexbox/issues/1870) [#1876](https://github.com/sillsdev/languageforge-lexbox/issues/1876) | Simulator | Needs addition B |
| Media not uploaded yet crashed sync | [#2605](https://github.com/sillsdev/languageforge-lexbox/issues/2605) | Simulator | Needs addition B |
| Different photos with the same name treated as one | [#2700](https://github.com/sillsdev/languageforge-lexbox/issues/2700) [#2962](https://github.com/sillsdev/languageforge-lexbox/issues/2962) [#2968](https://github.com/sillsdev/languageforge-lexbox/issues/2968) | Simulator | Needs addition B |
| Accented media file names not found or crashed | [#2290](https://github.com/sillsdev/languageforge-lexbox/issues/2290) [#2302](https://github.com/sillsdev/languageforge-lexbox/issues/2302) [#2986](https://github.com/sillsdev/languageforge-lexbox/issues/2986) | Simulator | Needs addition B |
| Deleting or re-uploading media failed | [#2754](https://github.com/sillsdev/languageforge-lexbox/issues/2754) [#2761](https://github.com/sillsdev/languageforge-lexbox/issues/2761) [#2764](https://github.com/sillsdev/languageforge-lexbox/issues/2764) | Simulator | Needs addition B |
| Pictures stored outside the project broke the entry list | [#2865](https://github.com/sillsdev/languageforge-lexbox/issues/2865) | Replay | Needs addition B |
| Media names Windows can't store | [#2912](https://github.com/sillsdev/languageforge-lexbox/issues/2912) | Simulator | Needs addition B |
| Failed download left a cut-off file | [#3083](https://github.com/sillsdev/languageforge-lexbox/issues/3083) | Simulator | Needs addition B |
| Unused media is never cleaned up | [#2607](https://github.com/sillsdev/languageforge-lexbox/issues/2607) (open) | - | Not covered |
| Media lost after an iOS app update | [#2693](https://github.com/sillsdev/languageforge-lexbox/issues/2693) [harmony#136](https://github.com/sillsdev/harmony/issues/136) | Needs a real device test | Not covered |

## Syncing between FwLite clients

| Bug | Issues and PRs | Check | Result |
|---|---|---|---|
| Late-arriving commit lost edits | [harmony#105](https://github.com/sillsdev/harmony/issues/105) [#106](https://github.com/sillsdev/harmony/issues/106) [#107](https://github.com/sillsdev/harmony/issues/107) | Simulator | Should catch |
| Delete order gave clients different data | [harmony#186](https://github.com/sillsdev/harmony/issues/186) | Simulator | Should catch |
| Timestamps sorted wrongly, so an old value showed | [harmony#121](https://github.com/sillsdev/harmony/issues/121) | Simulator | Should catch |
| Moved items lost when the old parent was deleted | [#3179](https://github.com/sillsdev/languageforge-lexbox/issues/3179) [harmony#187](https://github.com/sillsdev/harmony/issues/187) [#190](https://github.com/sillsdev/harmony/issues/190) [#191](https://github.com/sillsdev/harmony/issues/191) | Simulator | Should catch |
| Clients missing commits never recovered | [harmony#119](https://github.com/sillsdev/harmony/issues/119) [#133](https://github.com/sillsdev/harmony/issues/133) [#137](https://github.com/sillsdev/harmony/issues/137) [#138](https://github.com/sillsdev/harmony/issues/138) [#148](https://github.com/sillsdev/harmony/issues/148) | Simulator | Should catch |
| Unsent changes marked as synced | [#2498](https://github.com/sillsdev/languageforge-lexbox/issues/2498) (open) | Simulator | Should catch |
| Upgrading clients separately left them permanently apart | [#2343](https://github.com/sillsdev/languageforge-lexbox/issues/2343) [#2344](https://github.com/sillsdev/languageforge-lexbox/issues/2344) [#3003](https://github.com/sillsdev/languageforge-lexbox/issues/3003) (partly open) | Upgrade + Simulator | Should catch |
| Same item created twice behind the scenes | [#1439](https://github.com/sillsdev/languageforge-lexbox/issues/1439) [harmony#57](https://github.com/sillsdev/harmony/issues/57) [#58](https://github.com/sillsdev/harmony/issues/58) | Simulator | Should catch |
| Changes lost when removing references | [harmony#29](https://github.com/sillsdev/harmony/issues/29) [#30](https://github.com/sillsdev/harmony/issues/30) [#31](https://github.com/sillsdev/harmony/issues/31) [#32](https://github.com/sillsdev/harmony/issues/32) | Simulator | Should catch |
| Dependent or duplicate changes broke sync | [harmony#16](https://github.com/sillsdev/harmony/issues/16) [#40](https://github.com/sillsdev/harmony/issues/40) | Simulator | Should catch |
| Failed rebuild left an empty project | [harmony#108](https://github.com/sillsdev/harmony/issues/108) | Simulator | Should catch |
| Unplugged drive broke folder sync | [harmony#154](https://github.com/sillsdev/harmony/issues/154) | Simulator | Should catch |
| Older apps lose or choke on new fields | [#2625](https://github.com/sillsdev/languageforge-lexbox/issues/2625) [harmony#159](https://github.com/sillsdev/harmony/issues/159) [#170](https://github.com/sillsdev/harmony/issues/170) [#173](https://github.com/sillsdev/harmony/issues/173) [#178](https://github.com/sillsdev/harmony/issues/178) (partly open) | Simulator with an old release | Should catch |
| Older apps fail on unknown changes | [#2915](https://github.com/sillsdev/languageforge-lexbox/issues/2915) [harmony#80](https://github.com/sillsdev/harmony/issues/80) [#90](https://github.com/sillsdev/harmony/issues/90) (partly open) | Simulator with an old release | Should catch |
| Random ids created during replay differ per client | [#2815](https://github.com/sillsdev/languageforge-lexbox/issues/2815) | Simulator | Should catch |
| New download tried to send its starter data | [#1028](https://github.com/sillsdev/languageforge-lexbox/issues/1028) | Simulator | Should catch |
| Projects couldn't be downloaded | [#1257](https://github.com/sillsdev/languageforge-lexbox/issues/1257) [#1310](https://github.com/sillsdev/languageforge-lexbox/issues/1310) [#1784](https://github.com/sillsdev/languageforge-lexbox/issues/1784) | Simulator | Should catch |
| Failed create or download left a broken project | [#2011](https://github.com/sillsdev/languageforge-lexbox/issues/2011) [#2012](https://github.com/sillsdev/languageforge-lexbox/issues/2012) [#2292](https://github.com/sillsdev/languageforge-lexbox/issues/2292) (partly open) | Simulator | Should catch |
| Two items get the same sort position | [fork#17](https://github.com/myieye/languageforge-lexbox/issues/17) [#21](https://github.com/myieye/languageforge-lexbox/issues/21) [#31](https://github.com/myieye/languageforge-lexbox/issues/31) (open) | Replay | Needs addition A |
| Empty commits written | [harmony#166](https://github.com/sillsdev/harmony/issues/166) | Simulator | Should catch |
| One wrong clock disturbs ordering for everyone | [harmony#7](https://github.com/sillsdev/harmony/issues/7) (open) | Simulator | Needs addition G |
| Edits within a millisecond never sync | [harmony#89](https://github.com/sillsdev/harmony/issues/89) (open) | Simulator | Needs addition G |
| Copied or restored project silently diverges | [harmony#79](https://github.com/sillsdev/harmony/issues/79) (open) | Simulator | Needs addition G |
| Simultaneous writes lost data | [#1461](https://github.com/sillsdev/languageforge-lexbox/issues/1461) [#1794](https://github.com/sillsdev/languageforge-lexbox/issues/1794) [harmony#28](https://github.com/sillsdev/harmony/issues/28) [#66](https://github.com/sillsdev/harmony/issues/66) [#163](https://github.com/sillsdev/harmony/issues/163) | Simulator | Needs addition G |
| Two windows on one FLEx project clash | [fork#55](https://github.com/myieye/languageforge-lexbox/issues/55) [fork#102](https://github.com/myieye/languageforge-lexbox/issues/102) (open) | Simulator | Needs addition G |
| Timestamps an hour off after daylight saving | [#2092](https://github.com/sillsdev/languageforge-lexbox/issues/2092) [#2391](https://github.com/sillsdev/languageforge-lexbox/issues/2391) | Simulator | Needs addition G |
| Large projects couldn't be downloaded | [#2339](https://github.com/sillsdev/languageforge-lexbox/issues/2339) [harmony#72](https://github.com/sillsdev/harmony/issues/72) | Simulator | Needs addition E |
| Large deletes can't finish | [harmony#196](https://github.com/sillsdev/harmony/issues/196) [#197](https://github.com/sillsdev/harmony/issues/197) (open) | Simulator | Needs addition E |
| Commits with missing fields accepted | [harmony#104](https://github.com/sillsdev/harmony/issues/104) [#152](https://github.com/sillsdev/harmony/issues/152) | Unit test | Not covered |
| Internal misuse not rejected | [harmony#21](https://github.com/sillsdev/harmony/issues/21) [#146](https://github.com/sillsdev/harmony/issues/146) [#165](https://github.com/sillsdev/harmony/issues/165) | Unit test | Not covered |
| Server ignored commit ids used by another project | [#3013](https://github.com/sillsdev/languageforge-lexbox/issues/3013) | Needs the real Lexbox server | Not covered |

## Upgrades and old data

| Bug | Issues and PRs | Check | Result |
|---|---|---|---|
| Upgraded project wouldn't open | [#1499](https://github.com/sillsdev/languageforge-lexbox/issues/1499) [#1500](https://github.com/sillsdev/languageforge-lexbox/issues/1500) | Upgrade | Should catch |
| Old commits couldn't be read | [#1601](https://github.com/sillsdev/languageforge-lexbox/issues/1601) [#1602](https://github.com/sillsdev/languageforge-lexbox/issues/1602) | Upgrade | Should catch |
| Old blank values broke download or rebuild | [#1783](https://github.com/sillsdev/languageforge-lexbox/issues/1783) [#1791](https://github.com/sillsdev/languageforge-lexbox/issues/1791) [#3004](https://github.com/sillsdev/languageforge-lexbox/issues/3004) | Upgrade | Should catch |
| Existing projects couldn't be found after a naming change | [#1525](https://github.com/sillsdev/languageforge-lexbox/issues/1525) | Upgrade | Should catch |
| Very old project wouldn't upgrade | [#1916](https://github.com/sillsdev/languageforge-lexbox/issues/1916) | Upgrade | Should catch |
| Old snapshot without morph types crashed sync | [#2869](https://github.com/sillsdev/languageforge-lexbox/issues/2869) [#3001](https://github.com/sillsdev/languageforge-lexbox/issues/3001) | Upgrade | Should catch |
| Old text format invisible to filters | [fork#42](https://github.com/myieye/languageforge-lexbox/issues/42) [#46](https://github.com/myieye/languageforge-lexbox/issues/46) | Upgrade | Should catch |
| Failed upgrade stuck until restart | [#3095](https://github.com/sillsdev/languageforge-lexbox/issues/3095) | Unit test | Not covered |

## Screen, search and other

| Bug | Issues and PRs | Check | Result |
|---|---|---|---|
| Editing the first sense created a duplicate | [#1073](https://github.com/sillsdev/languageforge-lexbox/issues/1073) | Screen | Needs addition H |
| App showed another project's data | [#1404](https://github.com/sillsdev/languageforge-lexbox/issues/1404) | Screen | Needs addition H |
| Typing overwritten by an incoming update | [#1687](https://github.com/sillsdev/languageforge-lexbox/issues/1687) [#1768](https://github.com/sillsdev/languageforge-lexbox/issues/1768) [#3198](https://github.com/sillsdev/languageforge-lexbox/issues/3198) | Screen | Needs addition H |
| Another person's edits re-sent as yours | [#2089](https://github.com/sillsdev/languageforge-lexbox/issues/2089) | Screen | Needs addition H |
| Adding or deleting a new sense failed | [#1363](https://github.com/sillsdev/languageforge-lexbox/issues/1363) [#1381](https://github.com/sillsdev/languageforge-lexbox/issues/1381) | Screen | Needs addition H |
| Screen shows stale or missing data | [#1369](https://github.com/sillsdev/languageforge-lexbox/issues/1369) [#1475](https://github.com/sillsdev/languageforge-lexbox/issues/1475) [#3005](https://github.com/sillsdev/languageforge-lexbox/issues/3005) [#3218](https://github.com/sillsdev/languageforge-lexbox/issues/3218) (partly open) | Screen | Needs addition H |
| Search results out of date after edits | [#1837](https://github.com/sillsdev/languageforge-lexbox/issues/1837) [#2213](https://github.com/sillsdev/languageforge-lexbox/issues/2213) [#2378](https://github.com/sillsdev/languageforge-lexbox/issues/2378) [#2659](https://github.com/sillsdev/languageforge-lexbox/issues/2659) [#3234](https://github.com/sillsdev/languageforge-lexbox/issues/3234) | Footprint | Needs addition F |
| Search and filters fail or differ from FLEx | [#1830](https://github.com/sillsdev/languageforge-lexbox/issues/1830) [#1860](https://github.com/sillsdev/languageforge-lexbox/issues/1860) [#1874](https://github.com/sillsdev/languageforge-lexbox/issues/1874) [#1980](https://github.com/sillsdev/languageforge-lexbox/issues/1980) [#2202](https://github.com/sillsdev/languageforge-lexbox/issues/2202) [#3151](https://github.com/sillsdev/languageforge-lexbox/issues/3151) | FLEx judge | Needs addition F |
| Headwords shown differently from FLEx | [#1284](https://github.com/sillsdev/languageforge-lexbox/issues/1284) [#2379](https://github.com/sillsdev/languageforge-lexbox/issues/2379) [#3236](https://github.com/sillsdev/languageforge-lexbox/issues/3236) (partly open) | FLEx judge | Needs addition F |
| Lists returned in random order | [#2818](https://github.com/sillsdev/languageforge-lexbox/issues/2818) (open) | Footprint | Needs addition F |
| Live updates stop after sleep | [#2149](https://github.com/sillsdev/languageforge-lexbox/issues/2149) [#2174](https://github.com/sillsdev/languageforge-lexbox/issues/2174) [#2331](https://github.com/sillsdev/languageforge-lexbox/issues/2331) | Connection test | Not covered |
| Edits credited to the wrong user | [#2491](https://github.com/sillsdev/languageforge-lexbox/issues/2491) [fork#3](https://github.com/myieye/languageforge-lexbox/issues/3) (open) | Unit test | Not covered |
| Media edits had no author | [#2909](https://github.com/sillsdev/languageforge-lexbox/issues/2909) | Unit test | Not covered |
| FLEx's lock on open projects ignored | [#1700](https://github.com/sillsdev/languageforge-lexbox/issues/1700) | Unit test | Not covered |
| Validation silently switched off | [#2519](https://github.com/sillsdev/languageforge-lexbox/issues/2519) | Unit test | Not covered |
| Blocked or failing syncs misreported or retried forever | [#2515](https://github.com/sillsdev/languageforge-lexbox/issues/2515) [#3039](https://github.com/sillsdev/languageforge-lexbox/issues/3039) | Unit test | Not covered |
