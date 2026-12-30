# Replays run so far

The sync checks can replay 521 commits of a FieldWorks history. A normal run takes 26. This lists every commit that has been through it, so that the next one can continue. State of December 30, 2026, on `claude/lab-replays`.

**151 replayed, 369 never.** No replay crashed, and none has a finding that isn't on the list in `Replay/ReplayKnownFailures.cs`. Nobody but Claude has judged the entries under `OutsideTheNormalRun`.

## Normal run

- No finding (11): 6d53fedf07fb c93f67042186 374edfb2d120 e3a3f92e7352 67c805c09eeb 38ee99cf1304 d2f0459cd6ce 7d341a841af1 5e66522f02bc ee20d4b44b2c 935e6a9e7834
- Only findings on the list (15): f84968209677 9fa123437514 fad224e434ea e1173e162cf7 73f56f17d9d2 2612c66affb0 4cebe65071e9 b6e15dc63109 cdaa868cb260 547cdc6ee4d9 cf1566a28cb7 a57a55e0f7d1 594857a4001e 89ec3eceb976 46de7b5cf060

## Outside the normal run

- No finding (79): 24fd8819ca28 ebc1e2ee26cf 624b3fcbe11a da097de322b7 531359f3f850 c0d0d95a1723 45e6bb3cc804 e0180a1bf936 9210b7d51bc7 63424c7ab31a 04601a4140e7 af5cd13df226 7d56ae990853 23bb2b435a0e 95c3d7d40ce1 f4c93184ae46 61995455a14d ff36e730913a 8fcb7e966d15 9a0477fceafa 1cae86b78305 b116e6ddff0e e48e4ae46430 90789e83b9a7 caa832bb2215 a50c8223f0ea 9397daf6d9e5 c9681eaa370c ab360bbc73d1 ae2bd9d5525a 8d5add3e3c4b e8decc279368 6668c26d5a91 3f8a84fb12f4 ab6a704bd1d4 75e25a67ba59 e23e94f33cce cac44bde9400 791f53f64f2d 624e4ef48bf9 465f8e39a030 71004517c2c5 97a8fd980e6f a286ff3e38fc 6d5475336331 9c5933a9cb0d 7063407e7d9a 8ace66e11069 1180898bb90a 0b1cf17fbbc3 e3f6219ac5b3 dd24c91c92b8 10c0262d134e 1047586aed54 a43550904f5f abc5d9e5b2e9 4a301c0b0c0f f834705a4c70 1ff76b9c2dc0 4aa7ac0786bf dfbdc2486066 577564bc0abd 3ce018999f6c b092fe3f1b95 8365c8bcfaaf a3573efcbbb2 6b31ed2c019e ae0f2f5bb156 61ce16fb042e 6aa164dbcf99 543e0a4cce97 1484c4f74d0a 23315c4f6729 3cea21d47c5f d17cdcc3f4a6 6fe00e943c0b 27b25f6958ce 1b84d0829fae 07a205afd7ba
- Only findings on the list (46): 46be07a2d2c1 ed23e06340f3 b86fb585b2f9 b7dc3f74e90d 7fb4f4fb1be3 b862c9104873 1dfdb749997e d20ade48fba3 668a62ae7fb9 6ec6a25d6087 8818ec955fa0 776ceaa96f20 ab2c9c6db661 659ac6c510be 36055aa26e9b 6af6529cdd15 3a915dd34cbc f531bb5eea10 5edd41a1bc30 5e92fe1282d7 52c9b3e32c28 dbd16b871c84 31c55fa6f091 f107578de4ff 5f0db1e9c379 0ff2edb440a1 a2c7779e90db 8b74151edd13 2e25a7bdc648 c53a530d84e1 61e79327ccf5 335142376d1e 669b9af703c7 416f0dcfee43 a812bfe882a3 da7ab13ace70 a8094c9a0b4c 83b9fdc5dd09 69a24b0d7cf6 1ec435292622 7efeca067837 aa5475c21480 2f6153c2226d d4206a7769a6 7c0a91a8f3d5 5fcc62f803db

The clean ones of the first round ran on 8fd9eb162, before the date check was corrected. That change only takes findings away.

## In the list, but not run again on this branch

fac44ee798af

They used to be in the normal run. Their counts may be out of date.

## Never replayed

By how rare their kinds of change are, rarest first, so start at the top.

5d2fb30f6dae d15c3751bfec 2e298f2fffd1 69befaad39f5 a6f833f33eaf 4d36319f4875 a84da360551e 38128a5f440a cf69f3796da5 76d363288bb4 358eaf67b52b 83bdb60fecde 686a8e40c845 ee55e219402c adc5a8e016cc 9afb7f33647c 4460401389a8 90aa7cadb8ae ae793e352171 5e9c16211ec0 cc67aa0f1a6a 8378d593f361 ce3058eac3ca b843e657b3e1 cd0b380fb1c5 349ae038ae77 30495e3ce79c 5ac65581e50c ab85333286ac 8871d7bf0eed 70a6dde7fc76 2307f8a179d1 3e957847b6d4 f093ea81cc6c 878ff1b86329 fd9a618b3479 47542ec72d84 bf4aab5cc8d2 2fb48b53935f 1989e31e8ae3 e617dd76a474 f5b6d8d0b2a1 a6b60226f33e 0b15943683bb eee8eecc8e35 09c281204449 939815dde184 a8ceae351f3f 2a364021c112 6192daed173e 62757e6c2d8d 289f018c5a36 8081d9c7aae1 49d743f557a6 f64718a484b1 ac16f41060ce a9a8cfed4a1b 3d3d6492102c a0e549c71d8e 6f4141322c40 444c8e2e0c08 89db66291520 46431225888f 134fa9724b30 fe23cf6a2f66 1d22f42b6e7c 77a17159a673 8182fb8e1ab9 403c292341ce 49fdc9c54ffd 008f83e7ff44 0889b4e296eb 120da58da810 d61d6b13ef91 1022298e07e8 35d5820ccba7 a136e87d4482 ba47ec458edf d0a0ddf4196a 80e262c447e8 fc2da7ec3853 d613dc02aa4e 654fb820cdbb 1e1042a495a2 ddab6594f395 70a2398692d6 772fcb5c3939 7150efa3e4cb d4153ca52d8c 695fe4cc2664 5127c386208d eb9152e2d86a 443c2e9546ea 45e5efdf3ff0 0230b8719be1 f4e5dcb3b177 62b444dd5fcb 2c0668d2a6db b4b8bf2c24cb 4ca6740ff37f 3428d3a0cb02 5b8e6a37abe6 3842ebc7bbe4 041173b9130f d4aaf872a956 8343d46b3677 e9d276ece6a0 2fb7b6a884e0 1e0012679872 fd0370e20c45 7eea47ad5759 1c6b8af242cc 42223561a45e d95016652f26 518e53431068 d8ba6a3601dc 0ca749f42b4a 6f96a68f4753 bf86de31bb4d d4de0461491a 5d55aa0313a3 260d5f784c66 fda4e6a4e81c 391160e02631 6aa24dea3384 1b73f0e042db 96399829abe8 e25f787e9b97 479ddf761248 33a5d2a869eb 15ad005bfd4e a34a7c581b65 11b0064004db c1cef53a7d2c 61678e73fadf dc4d4d7efd47 a8514ed7c967 0bf1d333d0b3 ff83af02bdd4 005c628f872a d4d453bb9c90 ad3472e8d25c 3de30db190c0 29e49637d678 f7e756b53f15 ac128ab2114a c1eac09884fa c9e0854e77c7 1ce34210bf1b 284d5151ec72 257fd0fe776f 5f747bac4f06 5624239f198a e8310e4aa9b3 f188666e6051 5975b832b000 b5231312a863 5208b2497d94 87ffb42ab919 f202b32d61fd 26b4a6c0fc9d be806ab198a1 dd73a4d5d1ef 15f75eb9af03 cb65fd4e63a9 931023e658d5 68c04700a832 f4c1135f1be6 931191ed3814 37a2db4d6399 56ed9d7e45f8 9641a0811ec6 f7bb445625f6 42e31c2a1ae0 801a97f49352 c6a06900599d 9dec9a02bbf2 68247cf94b24 b1ab13ea8986 b621662ad718 2498af3dd670 7a11e0b67c21 b41d5a63ebc1 7c740c9dc9f3 fd636461647e 7ccde7eec0d0 66d4ece1d2ad 6354686c9540 725b25a20628 3e70d601c3c7 7f7af29b2982 b7dd66965df8 f00900baaf77 e2b10163e842 92d45e073859 b130a90d8b53 962d36651f18 fea202801d11 e672cfa8db3f fa903e71e869 c6891da9b654 e00d942cea8f 35501684ca9d e052b6fe30f5 8589cdc12eb3 cdcd598158aa 155c0c14ae9a cede42fdedb8 f4579d94d026 2f211a06308a 6bc43ecbec13 e37533fb333e 7e32ea336740 ff0015c9b103 6606dab32664 2cf7ca615467 de85e478b57a e3140fd2fd90 c9f3c1a4c6ac 76069c7587e6 489338fa6204 c868174ac89b d3c6200688c7 3294d6c6a14a 5fd8f983c91a 202da8ef023f 1d33bdd65fe3 dcd013b65b83 4102ac2177d2 d865cc282407 8cb3a3e2f8c0 915cc8769587 0eea655bf53e 54a5ed99b1cf 002bd52b2cdf 93e5c06e429e 081b77f4d848 5ef6d26db592 80099a6dde0a 9965b4c413fd 473173ea31b6 8d3a5f8a9640 40a5e1d53654 a26ee69f958b 57fc6c2940cc c6a70489dced 9c023dd97395 25bfade147cb 3aab5d120ce5 809fb7ebdf20 5041cd1b6310 ef17033f5655 9af4fbd436e2 e530366291c8 6df1887b80d1 e861825e69ec a7af3b4292bc 8557172a0f8e 478635e7715d d53ec8d70cc1 fdc24576f0b4 7e78a0808756 437927e1c472 f59800dd38e6 755538df488b d02973666983 09b0f242c1e5 a5885acfe1ef a45f93bd4583 0d5b01302ef7 86b95610ef58 358466cac1e9 197eee04d616 926ee543c867 b2c5ece17034 524e90fb1ef9 fab76e525690 40a735c4f96d ab6ad450a054 3e1761a60b5f e8bd972ea329 2cea0deb43d0 77b809007af5 289f2268bd19 bbf6f508be5f 327879690a25 0783ed6122a5 a1539ca3af4d 02537975cb57 af1431887b93 288ace5f48f1 4f1e5cd0aab2 9f39e0ce2a48 af32a4e93de0 e21860b522c0 ec889f2c4a86 ca14d6192afa 43b5b4b53aeb 2e3ae5e0aa5a dc3829db23cb fed5c412e3d1 8604805cf891 c2ca67ab6157 7dd67d11dfa1 98386656c1b3 83ddf70531c0 75a411ba2ba1 4b65a1bae194 9dc54cab1e4b 5098742b99d4 7c430b3fb822 138150e12ee0 83f141fcb5b1 0900074c9023 ac9d02aa6af7 426fd2a77e1a ee1ee897bc7e 3e47337cbfd3 df7d77966dec 5e00c5185350 956defe3f1e3 4d3a07eeeae1 8079fb975670 4d65738ca7a4 0901589bef11 7c8fbb3ffde2 4375880126b8 39a4aae8fc82 a3f9a0578b14 31a6d2faf8bd f2a34c8dc5a1 634427159629 39ed3f2772fe d845f10ba03e e5cf61f6015f 82137d2967c7 8a45f07000f8 abfeccb48853 755231cf4c83 4df06e08424d a4b125fdbd3c b7bcf56c4782 a416783a140e 47414067ccc9 a5bd863abcd1 78b7995a8421 bed0f6748fd1 7c8fa88ef2ee 6fa9aa0b1fb6 3bc37209cbde 73c810bb17b6 1d3618840fe6 17f61eb92625 de785e3a81e7 6bc844b91ec5 ec041251f81a a01be7c0a2f9 d8369e11045a 8e18975a1509 90ae71cc506d 8708dd2ad1c1 85fc555b514a b255af832543 2a484a6c86f0 4a1467eaaa5f 199e14d65eb3 4e067cd42607 d5c06338afd1 b1e58fbff1aa

## How to go on

1. Build `backend/FwLite/SyncChecks`, copy its output folder and run from the copy, so that you can go on building:
   `SYNC_CHECKS_FULL_HISTORY=1 SYNC_CHECKS_SHOW_OBJECTS=1 dotnet test SyncChecks.dll --filter 'DisplayName~after: "<commit>' --logger "console;verbosity=detailed"`.
   Join several with `|`. Without `after: "`, the filter also runs the commit that follows. About one a minute on four shared cores.
2. For each new finding, compare the object in the two commits (`hg archive` of the cached repository in the temp folder `SyncChecks/cache`), and find out what FieldWorks did.
3. A commit can have only one entry for a finding, with the total count, or the test fails.
4. Add it to the list and to this page.

## What the findings were

| Finding | Cause | Is anything lost? |
| --- | --- | --- |
| `DateModified (nothing else changed)`, reversal index, and most of them for entries | False alarm of the check: the entry had lost a deleted variant link, or the reversal entry a deleted sense. Fixed in `RawComparison`, also in #132 | No |
| The same, entries, 6 in 3 commits | Homographs are numbered one after the other, and end with the number they had | No, only a date |
| `LexEntryRef.(deleted)` not applied, had a type | Sync takes out the type of a complex form and leaves an empty reference | No. FieldWorks still counts the word as a complex form |
| `LexEntryRef.(created)`, `(deleted)`, not applied | References that say nothing. Lite doesn't show them | No |
| `LexEntryRef(variant).(deleted)`, `LexEntry.EntryRefs` | The main entry was deleted. FieldWorks keeps an empty reference with the variant type, sync deletes it. Chosen in #168, not on develop | **The variant type and a comment, in FieldWorks. To decide** |
| `WfiMorphBundle`, `AlternateForms`, `MoForm` | A sense used in a text moved. liblcm keeps the old form in the analysis, sometimes as a new allomorph | No, but an extra allomorph |
| `CurVernWss`, `CurAnalysisWss` and what follows | Upstream issue 3204: hidden or removed writing systems come back. The same on develop | No, but the edit in FieldWorks is undone |
| `PartOfSpeech.Abbreviation`, order of the list, fonts, translation type, reversal entries | Not synced by Lite yet, all known before | No |
| `LexSense.MorphoSyntaxAnalysis` | Another object with the same part of speech | No |
| `HomographNumber` | Two words with 0, or a word without a headword that kept its number | No, sync corrects it |
| `Example (EmptyVsMissing)`, `Pronunciations` | Empty elements that liblcm leaves out | No |
