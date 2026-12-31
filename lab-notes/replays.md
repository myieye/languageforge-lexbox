# Replays run so far

The sync checks can replay 521 commits of a FieldWorks history. A normal run takes 26. This lists every commit that has been through it, so that the next one can continue. State of December 31, 2026, on `claude/lab-replays-3`.

**521 replayed, 0 never.** Of the first 272, 59 have run a second time, on newer code (see below). An agent has judged the proposals of the last 249, and Tim hasn't yet. No person has approved the entries under `OutsideTheNormalRun`.

## Normal run

- No finding (11): 6d53fedf07fb c93f67042186 374edfb2d120 e3a3f92e7352 67c805c09eeb 38ee99cf1304 d2f0459cd6ce 7d341a841af1 5e66522f02bc ee20d4b44b2c 935e6a9e7834
- Only findings on the list (15): f84968209677 9fa123437514 fad224e434ea e1173e162cf7 73f56f17d9d2 2612c66affb0 4cebe65071e9 b6e15dc63109 cdaa868cb260 547cdc6ee4d9 cf1566a28cb7 a57a55e0f7d1 594857a4001e 89ec3eceb976 46de7b5cf060

## Outside the normal run

- No finding (79): 24fd8819ca28 ebc1e2ee26cf 624b3fcbe11a da097de322b7 531359f3f850 c0d0d95a1723 45e6bb3cc804 e0180a1bf936 9210b7d51bc7 63424c7ab31a 04601a4140e7 af5cd13df226 7d56ae990853 23bb2b435a0e 95c3d7d40ce1 f4c93184ae46 61995455a14d ff36e730913a 8fcb7e966d15 9a0477fceafa 1cae86b78305 b116e6ddff0e e48e4ae46430 90789e83b9a7 caa832bb2215 a50c8223f0ea 9397daf6d9e5 c9681eaa370c ab360bbc73d1 ae2bd9d5525a 8d5add3e3c4b e8decc279368 6668c26d5a91 3f8a84fb12f4 ab6a704bd1d4 75e25a67ba59 e23e94f33cce cac44bde9400 791f53f64f2d 624e4ef48bf9 465f8e39a030 71004517c2c5 97a8fd980e6f a286ff3e38fc 6d5475336331 9c5933a9cb0d 7063407e7d9a 8ace66e11069 1180898bb90a 0b1cf17fbbc3 e3f6219ac5b3 dd24c91c92b8 10c0262d134e 1047586aed54 a43550904f5f abc5d9e5b2e9 4a301c0b0c0f f834705a4c70 1ff76b9c2dc0 4aa7ac0786bf dfbdc2486066 577564bc0abd 3ce018999f6c b092fe3f1b95 8365c8bcfaaf a3573efcbbb2 6b31ed2c019e ae0f2f5bb156 61ce16fb042e 6aa164dbcf99 543e0a4cce97 1484c4f74d0a 23315c4f6729 3cea21d47c5f d17cdcc3f4a6 6fe00e943c0b 27b25f6958ce 1b84d0829fae 07a205afd7ba
- Only findings on the list (47): 46be07a2d2c1 ed23e06340f3 b86fb585b2f9 b7dc3f74e90d 7fb4f4fb1be3 b862c9104873 1dfdb749997e d20ade48fba3 668a62ae7fb9 6ec6a25d6087 8818ec955fa0 776ceaa96f20 ab2c9c6db661 659ac6c510be 36055aa26e9b 6af6529cdd15 3a915dd34cbc f531bb5eea10 5edd41a1bc30 5e92fe1282d7 52c9b3e32c28 dbd16b871c84 31c55fa6f091 f107578de4ff 5f0db1e9c379 fac44ee798af 0ff2edb440a1 a2c7779e90db 8b74151edd13 2e25a7bdc648 c53a530d84e1 61e79327ccf5 335142376d1e 669b9af703c7 416f0dcfee43 a812bfe882a3 da7ab13ace70 a8094c9a0b4c 83b9fdc5dd09 69a24b0d7cf6 1ec435292622 7efeca067837 aa5475c21480 2f6153c2226d d4206a7769a6 7c0a91a8f3d5 5fcc62f803db

The clean ones of the first round ran on 8fd9eb162, before the date check was corrected. That change only takes findings away.

## The next 120

Chosen to differ most from the ones before: by what was edited in the same entry, not only by the kinds of change in the list of commits. They ran on 8e90d170f, and the last 32 with the fix below.

- No finding (83): cd0b380fb1c5 3842ebc7bbe4 478635e7715d 1e1042a495a2 e00d942cea8f b1ab13ea8986 444c8e2e0c08 8871d7bf0eed c9e0854e77c7 1ce34210bf1b 8343d46b3677 fda4e6a4e81c ce3058eac3ca 87ffb42ab919 5e9c16211ec0 2e298f2fffd1 5f747bac4f06 358eaf67b52b e2b10163e842 8182fb8e1ab9 5b8e6a37abe6 878ff1b86329 ff83af02bdd4 a1539ca3af4d f2a34c8dc5a1 c6a70489dced f093ea81cc6c 5127c386208d 6bc43ecbec13 f202b32d61fd 7150efa3e4cb 403c292341ce 349ae038ae77 70a6dde7fc76 a6b60226f33e 202da8ef023f a8ceae351f3f bf4aab5cc8d2 d613dc02aa4e 62757e6c2d8d 2fb48b53935f fd9a618b3479 9afb7f33647c ee55e219402c 654fb820cdbb a9a8cfed4a1b d4de0461491a 5d2fb30f6dae 49d743f557a6 ab85333286ac a84da360551e 002bd52b2cdf b5231312a863 1989e31e8ae3 443c2e9546ea 3e957847b6d4 33a5d2a869eb fc2da7ec3853 76d363288bb4 5ac65581e50c d61d6b13ef91 8378d593f361 eee8eecc8e35 89db66291520 69befaad39f5 f5b6d8d0b2a1 d15c3751bfec ac16f41060ce 8081d9c7aae1 adc5a8e016cc 9af4fbd436e2 939815dde184 b843e657b3e1 041173b9130f 2a364021c112 77a17159a673 686a8e40c845 cc67aa0f1a6a ba47ec458edf 38128a5f440a 11b0064004db 4a1467eaaa5f 473173ea31b6
- Findings, see below (37, one of them clean since the check was corrected): 6354686c9540 9dec9a02bbf2 6f4141322c40 fe23cf6a2f66 d4153ca52d8c d95016652f26 2307f8a179d1 7eea47ad5759 4d36319f4875 83bdb60fecde ae793e352171 0b15943683bb 2498af3dd670 47542ec72d84 7e78a0808756 a6f833f33eaf 09c281204449 2fb7b6a884e0 15f75eb9af03 c1cef53a7d2c 5975b832b000 9965b4c413fd 7e32ea336740 134fa9724b30 49fdc9c54ffd ac128ab2114a 1d22f42b6e7c 5ef6d26db592 120da58da810 cf69f3796da5 30495e3ce79c 4460401389a8 0230b8719be1 6192daed173e e617dd76a474 46431225888f 3d3d6492102c

### Fixed

In bf4aab5cc8d2 and 478635e7715d, words without a headword still had homograph numbers, and FLEx set them to 0. Sync wrote the old numbers to FLEx again and liblcm took them out, so only the dates of these words changed. Fixed in #293 with a test that failed first. Both replays are clean now.

### Corrected in the check

In 7eea47ad5759 a word got a new date, and nothing in it had changed. Its meaning was in a lexical relation of two, and the other word was deleted. liblcm deletes such a relation and dates the word that is left, as FLEx did in this commit too. `RawComparison` now accepts a new date on the words of a relation that is gone together with one of its words. A word without such a relation, or in one that is still there, is still a finding. Also in #132.

### On the list, not approved by a person

All 37 ran again with the corrected check and the new lines, on `claude/everything` at 61408af01: green. With the list as it was before, the same findings leave 36 of them red. All 58 new lines (commit, kind and count) are needed. The three listed commits with false dates of homographs (416f0dcfee43, b7dc3f74e90d, a8094c9a0b4c) are still as listed. With two words dated for no reason during 7eea47ad5759, one of them in another relation, the check reports exactly these two.

Each was traced in the raw files of the two commits, twice and independently. The number is the count. In the direction from FLEx to FwLite none of them loses anything. In the other one, only the new kind loses something that a user entered.

- **FLEx deleted a complex form reference that had a type and no components.** Sync takes the type out and leaves an empty reference, as liblcm does. Known kind. The reference in the older commit has a type and no component.
  - `NotApplied`, `LexEntryRef.(deleted)`: 0b15943683bb (1), c1cef53a7d2c (1), 7e32ea336740 (1)
- **FLEx deleted a complex form reference that says nothing.** It has no type, component or comment in the older commit, so FwLite doesn't show it. FLEx's edit screen takes such references out itself. Known kind.
  - `NotApplied`, `LexEntryRef.(deleted)`: 4d36319f4875 (1), 83bdb60fecde (1), 2498af3dd670 (1), 47542ec72d84 (1), 134fa9724b30 (1)
- **FLEx deleted a variant reference together with its main entry.** Sync deletes the main entry, and liblcm keeps the variant's reference with its type, as FLEx does when only the main entry is deleted. FwLite doesn't know that the reference went too. This is the limit that #284 names.
  - `NotApplied`, `LexEntryRef(variant).(deleted)`: a6f833f33eaf (1)
- **FLEx deleted or added a variant reference without a main entry.** It has a type and no main entry in the files. FwLite doesn't show it. Known kind.
  - `NotApplied`, `LexEntryRef(variant).(deleted)`: 120da58da810 (1)
  - `NotApplied`, `LexEntryRef(variant).(created)`: 9dec9a02bbf2 (1)
- **New kind: FLEx deleted the main entry of a variant and changed the type of the reference that was left.** The same edit in both commits. A reference without a main entry isn't in FwLite.
  - From FLEx to FwLite nothing is lost: FLEx's files stay as they were, with the new type. The link is gone in FwLite, and the word itself stays.
  - From FwLite to FLEx, a user who changes the type (or the comment) of a link and deletes its main entry before the next sync loses that change: FLEx keeps the reference with the old type. FwLite shows neither. `DeletedMainEntryTests` expects this already ("without the edits that Lite made to its links since the last sync"). The user has deleted the link, so it is small, but a FLEx user sees the old type on the word.
  - `NotApplied`, `LexEntryRef(variant).VariantEntryTypes`: 6f4141322c40 (1), fe23cf6a2f66 (1)
- **FLEx added a pronunciation, which FwLite doesn't support, to an entry with an empty list of them.** The older commit has the empty list. liblcm leaves it out when it saves the entry. Known kind.
  - `WrongValue`, `LexEntry.Pronunciations`: 7e78a0808756 (1), a6f833f33eaf (5), 2fb7b6a884e0 (1), 15f75eb9af03 (1), 5975b832b000 (1), 9965b4c413fd (1), 134fa9724b30 (2), 49fdc9c54ffd (1), ac128ab2114a (1)
- **FLEx added a part of speech.** FwLite doesn't sync its abbreviation. `CreatePartOfSpeech` fills it in from the name, and the abbreviation in FLEx is another text or missing. Known kind.
  - `WrongValue`, `PartOfSpeech.Abbreviation`: 2307f8a179d1 (2), 4d36319f4875 (1), 83bdb60fecde (1), ae793e352171 (1)
- **FLEx added several parts of speech.** Sync adds them at the end too, in another order among themselves. The list is marked as sorted, so FLEx shows it by name. Known kind.
  - `WrongValue`, `CmPossibilityList.Possibilities`: 2307f8a179d1 (1), 4d36319f4875 (1), 83bdb60fecde (1)
- **FLEx chose another default font for a writing system.** The font is the only thing that differs in the file. Sync adds the new one, and the old one stays marked as the default. Known kind.
  - `WrongValue`, `(writing system file).special/external-resources`: cf69f3796da5 (1), 30495e3ce79c (1), 4460401389a8 (1)
- **FLEx gave two senses the same new part of speech and one new grammatical info object.** Sync changes the object of one of them and uses it for both. The part of speech is right, or it would be a finding too. Known kind.
  - `WrongValue`, `LexSense.MorphoSyntaxAnalysis`: ae793e352171 (1)
- **FLEx left a homograph number on a word without a headword.** In four of the commits the word had the number 0 before, or is new, so somebody typed one and took it out again. The word has no text in the writing system that FLEx numbers by, and no homograph. Such a word has the number 0, and sync corrects it in FLEx. Known kind.
  - `DiffersFromImport`, `Entries.HomographNumber`: 6354686c9540 (1), d4153ca52d8c (1), 09c281204449 (1), 9965b4c413fd (1), 1d22f42b6e7c (1)
  - `Echo`, `Forward, FLEx files`: 6354686c9540 (1), d4153ca52d8c (1), 09c281204449 (1), 9965b4c413fd (1), 1d22f42b6e7c (1)
  - `Damaged`, `LexEntry.HomographNumber`: 6354686c9540 (1), d4153ca52d8c (1), 09c281204449 (1), 9965b4c413fd (1), 1d22f42b6e7c (1)
- **FLEx moved a sense that is used in a text to a new entry.** The sense of the word analysis is the one that moved. liblcm copies the old form into the analysis, and adds it to the new entry as an allomorph if that has another form. Known kind.
  - `Damaged`, `WfiMorphBundle.Form`: 6192daed173e (1), 46431225888f (1)
  - `WrongValue`, `WfiMorphBundle.Morph`: 6192daed173e (1)
  - `WrongValue`, `LexEntry.AlternateForms`: 6192daed173e (1)
  - `Damaged`, `MoForm(not the lexeme form).(created)`: 6192daed173e (1)
- **Reversal entries only go from FLEx to FwLite, so far.** In the files a reversal entry was deleted (`Create…`) or added (`delete…`). On the way back sync gives FwLite FLEx's old state again. Known kind.
  - `Echo`, `Backward, CreateReversalEntryChange`: 0230b8719be1 (1), e617dd76a474 (1)
  - `Echo`, `Backward, delete:ReversalEntry`: 5ef6d26db592 (1)
- **FLEx had an example sentence that is only a space.** The merge turned `xml:space` into `space` in the newer commit, so FLEx reads it as empty. Sync takes the empty text out. Known kind.
  - `WrongValue`, `LexExampleSentence.Example (EmptyVsMissing)`: 3d3d6492102c (1)
- **FLEx deleted a word and gave another word its headword.** A third word with that headword has the number 2 in both commits. Sync numbers homographs one after the other, so liblcm dated it on the way. FLEx dated it in this commit too. Known kind.
  - `Damaged`, `LexEntry.DateModified (nothing else changed)`: d95016652f26 (1)

## The 249 after them

On `claude/lab-batch32` at fc22d76ea, all 249 that were left. First, 12 replays from before ran again there, 6 without and 6 with findings on the list: all passed, with the same findings.

- No finding (229): 755231cf4c83 9dc54cab1e4b 17f61eb92625 e8bd972ea329 327879690a25 7dd67d11dfa1 0783ed6122a5 de785e3a81e7 e5cf61f6015f 76069c7587e6 a3f9a0578b14 6bc844b91ec5 197eee04d616 ec041251f81a a416783a140e 35501684ca9d 931191ed3814 37a2db4d6399 02537975cb57 a5bd863abcd1 7c8fbb3ffde2 6df1887b80d1 af1431887b93 d02973666983 e9d276ece6a0 4375880126b8 c1eac09884fa c868174ac89b 77b809007af5 437927e1c472 d3c6200688c7 f4579d94d026 926ee543c867 be806ab198a1 dcd013b65b83 915cc8769587 0eea655bf53e a01be7c0a2f9 4102ac2177d2 e052b6fe30f5 260d5f784c66 257fd0fe776f a7af3b4292bc 61678e73fadf 73c810bb17b6 0ca749f42b4a 4df06e08424d 9c023dd97395 e3140fd2fd90 6606dab32664 8079fb975670 78b7995a8421 fd636461647e 56ed9d7e45f8 fa903e71e869 c6891da9b654 7ccde7eec0d0 b41d5a63ebc1 f59800dd38e6 92d45e073859 31a6d2faf8bd 3294d6c6a14a d8ba6a3601dc f4c1135f1be6 289f2268bd19 a136e87d4482 39a4aae8fc82 005c628f872a a34a7c581b65 e25f787e9b97 62b444dd5fcb 1d3618840fe6 5fd8f983c91a b2c5ece17034 ec889f2c4a86 b7bcf56c4782 081b77f4d848 489338fa6204 bed0f6748fd1 755538df488b 138150e12ee0 83f141fcb5b1 bbf6f508be5f d8369e11045a f00900baaf77 2f211a06308a 4d65738ca7a4 931023e658d5 4ca6740ff37f 42223561a45e 7c8fa88ef2ee 29e49637d678 6fa9aa0b1fb6 96399829abe8 3bc37209cbde b7dd66965df8 a5885acfe1ef e530366291c8 3de30db190c0 dd73a4d5d1ef b130a90d8b53 ca14d6192afa c9f3c1a4c6ac 1e0012679872 93e5c06e429e 6f96a68f4753 bf86de31bb4d 7a11e0b67c21 524e90fb1ef9 2cea0deb43d0 3e70d601c3c7 7c430b3fb822 26b4a6c0fc9d 82137d2967c7 80099a6dde0a f4e5dcb3b177 956defe3f1e3 5208b2497d94 155c0c14ae9a 289f018c5a36 0889b4e296eb 8e18975a1509 1d33bdd65fe3 fab76e525690 518e53431068 a4b125fdbd3c 0901589bef11 962d36651f18 c6a06900599d 634427159629 cede42fdedb8 ff0015c9b103 90ae71cc506d de85e478b57a a45f93bd4583 68c04700a832 98386656c1b3 83ddf70531c0 fdc24576f0b4 7c740c9dc9f3 1c6b8af242cc 45e5efdf3ff0 8a45f07000f8 57fc6c2940cc 2cf7ca615467 8708dd2ad1c1 0900074c9023 abfeccb48853 ab6ad450a054 8557172a0f8e 0d5b01302ef7 4b65a1bae194 6aa24dea3384 8604805cf891 f64718a484b1 70a2398692d6 ac9d02aa6af7 426fd2a77e1a 40a735c4f96d 695fe4cc2664 ef17033f5655 5041cd1b6310 b621662ad718 cdcd598158aa e37533fb333e b4b8bf2c24cb dc4d4d7efd47 479ddf761248 9641a0811ec6 35d5820ccba7 a8514ed7c967 7f7af29b2982 42e31c2a1ae0 e8310e4aa9b3 d4d453bb9c90 eb9152e2d86a 2c0668d2a6db 3428d3a0cb02 f7e756b53f15 3aab5d120ce5 ee1ee897bc7e 15ad005bfd4e d0a0ddf4196a 1b73f0e042db 8589cdc12eb3 288ace5f48f1 f7bb445625f6 801a97f49352 772fcb5c3939 5d55aa0313a3 54a5ed99b1cf 85fc555b514a 86b95610ef58 40a5e1d53654 fea202801d11 2e3ae5e0aa5a 809fb7ebdf20 391160e02631 3e47337cbfd3 284d5151ec72 d4aaf872a956 8d3a5f8a9640 47414067ccc9 90aa7cadb8ae b255af832543 2a484a6c86f0 4f1e5cd0aab2 39ed3f2772fe d845f10ba03e 43b5b4b53aeb 4d3a07eeeae1 3e1761a60b5f df7d77966dec 9f39e0ce2a48 e21860b522c0 725b25a20628 c2ca67ab6157 0bf1d333d0b3 5e00c5185350 199e14d65eb3 dc3829db23cb fed5c412e3d1 008f83e7ff44 75a411ba2ba1 358466cac1e9 4e067cd42607 d5c06338afd1 b1e58fbff1aa af32a4e93de0
- Findings, see below (20): 09b0f242c1e5 d865cc282407 f188666e6051 a26ee69f958b 5098742b99d4 fd0370e20c45 68247cf94b24 e672cfa8db3f d53ec8d70cc1 cb65fd4e63a9 e861825e69ec 66d4ece1d2ad ddab6594f395 25bfade147cb 8cb3a3e2f8c0 1022298e07e8 ad3472e8d25c 80e262c447e8 a0e549c71d8e 5624239f198a

### Judged

An agent that hadn't proposed them read the files of both commits, and ran all 20 again with the changes below. Of the 20 commits, 4 are on the list and 16 have no finding any more.

- **On the list, not yet approved by Tim:** FLEx deleted a complex form reference with a type and without components, in an entry that stays. Sync takes the type out and leaves an empty reference, as liblcm does. The finding has a name of its own now, `LexEntryRef.(deleted, but only emptied)`, so a type that stays is another finding: ddab6594f395, 66d4ece1d2ad, 5624239f198a, ad3472e8d25c (1 each).
- **A fault of the sync, fixed: another default font** (8 commits, and 10 of the older ones). The new font had no mark in the file, and the old one kept it. Only the settings of the same machine knew of the new one, so FieldWorks users would have kept the old font. In three commits the files are older, and FieldWorks converts them without the mark; the only font of a file counts as the default now.
- **The check says what has to happen: references that link nothing** (7 commits). They have to stay as they were. In 25bfade147cb and 8cb3a3e2f8c0 the entry of the new ones is new too, unlike the proposal said.
- **The check says what has to happen: homograph numbers that FLEx left wrong** (f188666e6051, a26ee69f958b, e861825e69ec). In e861825e69ec two words with the same headword and morph type had 1 and 2, and have 0 and 2 since an edit of both. The sync has to make a wrong number right, without changing the order and without touching anything else.
- **The check says what has to happen: sorting rules** (25bfade147cb, 8cb3a3e2f8c0). The stored change was read from both databases: it takes the rules of Thai out, and nothing else. On the way back FwLite has to have the rules of the older FLEx project.

**Is it right that sorting rules only go from FLEx to FwLite?** Yes, with one gap that is closed now.
- Only FieldWorks users can edit them, so FwLite normally holds a copy of what FLEx has.
- The gap: when a writing system was deleted in FieldWorks, the sync brings it back (upstream issue 3204). It made it new, without its rules, if the machine had no copy of its settings, as after FwHeadless was started again. Then it took them out of FwLite too, and nobody had them any more. Now it comes back with them.
- Later syncs report nothing: the second one is empty (`SortingRulesSyncTests` and both replays).
- The order of the word list changes on a device once, when new rules arrive from FLEx, as it should. In these two commits it is an analysis language, so only sorting by its glosses changes.

**Three planted faults, each in a replay with a judged finding, all red:** the rules stay in FwLite (25bfade147cb), a homograph number that is 2 too high (e861825e69ec), a type that isn't taken out (ddab6594f395).

The proposals, as they were:

The count is behind the replay. Each was looked at in the raw files of both commits. None loses anything that a user entered.

- **FLEx added or deleted a complex form reference that says nothing.** It has no type, component or comment, so FwLite doesn't show it, and sync leaves it. The entry is in both commits. Known kind.
  - `NotApplied`, `LexEntryRef.(deleted)`: fd0370e20c45 (1), e672cfa8db3f (1), cb65fd4e63a9 (1), 68247cf94b24 (1), d53ec8d70cc1 (1)
  - `NotApplied`, `LexEntryRef.(created)`: 25bfade147cb (2), 8cb3a3e2f8c0 (2)
- **FLEx deleted a complex form reference that had a type and no components.** Sync takes out the type and leaves the empty reference, as liblcm does. The entry is in both commits. Known kind.
  - `NotApplied`, `LexEntryRef.(deleted)`: ddab6594f395 (1), 66d4ece1d2ad (1), 5624239f198a (1), ad3472e8d25c (1)
- **FLEx left a homograph number on a word without a headword.** Both commits have no text and no citation form in the writing system that FLEx numbers by, only in others. The number went from 0 to 1 or 3, and nothing else in the entry changed. Control with liblcm alone: typing a headword there and taking it out again leaves exactly this number, and liblcm's own correction makes it 0, as sync does. Known kind.
  - `DiffersFromImport`, `Entries.HomographNumber`: f188666e6051 (1), a26ee69f958b (1)
  - `Echo`, `Forward, FLEx files`: f188666e6051 (1), a26ee69f958b (1)
  - `Damaged`, `LexEntry.HomographNumber`: f188666e6051 (1), a26ee69f958b (1)
- **New variant: FLEx left the numbers 0 and 2 on two homographs.** They had 1 and 2 in the older commit, with the same headword and morph type. FLEx shows no number for 0. Sync makes them 1 and 2 again, which is what liblcm's own correction does alone with this commit (control). The list has the same with twice 0.
  - `DiffersFromImport`, `Entries.HomographNumber`: e861825e69ec (1)
  - `Echo`, `Forward, FLEx files`: e861825e69ec (1)
  - `Damaged`, `LexEntry.HomographNumber`: e861825e69ec (1)
- **FLEx chose another default font for a writing system.** In each file the default font is another one. Sync adds the new one, and the old one stays marked as the default. Known kind.
  - `WrongValue`, `(writing system file).special/external-resources`: 5098742b99d4 (1), 25bfade147cb (3), 8cb3a3e2f8c0 (3), d865cc282407 (3), 1022298e07e8 (1), a0e549c71d8e (1), 09b0f242c1e5 (2), 80e262c447e8 (1)
- **New kind: FLEx gave a writing system its own sorting rules.** These only go from FLEx to FwLite, by design (`UpdateWritingSystemProxy`), and no FwLite user can edit them. FwLite gets them. On the way back, sync can't bring them to the older FLEx project, so it gives FwLite the state of that one again: the stored change takes `IcuCollationRules` out. The same as with reversal entries. 8cb3a3e2f8c0 is the merge that follows 25bfade147cb two minutes later and holds the same edits.
  - `Echo`, `Backward, jsonPatch:WritingSystem`: 25bfade147cb (1), 8cb3a3e2f8c0 (1)

## The first 272 again

They had run on older builds. State: 59 of 272 have run again, the first on `claude/everything` at 7c8ef3323 (as 6692df15c), the others with the judge's changes on top (3e671efad and 91169e5b5). All are green with the list as it is now.

Nothing was found that the list didn't expect. What no longer happens, and why:

- **The product:** the findings about the default font (10 commits), since the fix above.
- **The checks:** all findings about homograph numbers (8 commits) and about references that link nothing (18 commits). The sync does the same as before, and the replay demands it now.
- **The full run:** f84968209677, the commit with a merge, was red. The general test synced the merge back to a FLEx project that hadn't made it, while merges aren't repeated, and no server does that. The commit has two tests of its own, and only these run now.
- Not run again yet (213): f107578de4ff fac44ee798af 8b74151edd13 61e79327ccf5 a812bfe882a3 a8094c9a0b4c 83b9fdc5dd09 aa5475c21480 d4206a7769a6 7c0a91a8f3d5 5fcc62f803db 6f4141322c40 fe23cf6a2f66 d4153ca52d8c d95016652f26 83bdb60fecde 7e78a0808756 a6f833f33eaf 15f75eb9af03 c1cef53a7d2c 9965b4c413fd 7e32ea336740 49fdc9c54ffd ac128ab2114a 5ef6d26db592 cf69f3796da5 30495e3ce79c 0230b8719be1 6192daed173e e617dd76a474 46431225888f 3d3d6492102c 6d53fedf07fb c93f67042186 374edfb2d120 e3a3f92e7352 67c805c09eeb 38ee99cf1304 d2f0459cd6ce 7d341a841af1 5e66522f02bc ee20d4b44b2c 935e6a9e7834 4cebe65071e9 b6e15dc63109 a57a55e0f7d1 24fd8819ca28 ebc1e2ee26cf 624b3fcbe11a da097de322b7 531359f3f850 c0d0d95a1723 45e6bb3cc804 e0180a1bf936 9210b7d51bc7 63424c7ab31a 04601a4140e7 af5cd13df226 7d56ae990853 23bb2b435a0e 95c3d7d40ce1 f4c93184ae46 61995455a14d ff36e730913a 8fcb7e966d15 9a0477fceafa 1cae86b78305 b116e6ddff0e e48e4ae46430 90789e83b9a7 caa832bb2215 a50c8223f0ea 9397daf6d9e5 c9681eaa370c ab360bbc73d1 ae2bd9d5525a 8d5add3e3c4b e8decc279368 6668c26d5a91 3f8a84fb12f4 ab6a704bd1d4 75e25a67ba59 e23e94f33cce cac44bde9400 791f53f64f2d 624e4ef48bf9 465f8e39a030 71004517c2c5 97a8fd980e6f a286ff3e38fc 6d5475336331 9c5933a9cb0d 7063407e7d9a 8ace66e11069 1180898bb90a 0b1cf17fbbc3 e3f6219ac5b3 dd24c91c92b8 10c0262d134e 1047586aed54 a43550904f5f abc5d9e5b2e9 4a301c0b0c0f f834705a4c70 1ff76b9c2dc0 4aa7ac0786bf dfbdc2486066 577564bc0abd 3ce018999f6c b092fe3f1b95 8365c8bcfaaf a3573efcbbb2 6b31ed2c019e ae0f2f5bb156 61ce16fb042e 6aa164dbcf99 543e0a4cce97 1484c4f74d0a 23315c4f6729 3cea21d47c5f d17cdcc3f4a6 6fe00e943c0b 27b25f6958ce 1b84d0829fae 07a205afd7ba 7fb4f4fb1be3 3a915dd34cbc 31c55fa6f091 2e25a7bdc648 cd0b380fb1c5 3842ebc7bbe4 478635e7715d 1e1042a495a2 e00d942cea8f b1ab13ea8986 444c8e2e0c08 8871d7bf0eed c9e0854e77c7 1ce34210bf1b 8343d46b3677 fda4e6a4e81c ce3058eac3ca 87ffb42ab919 5e9c16211ec0 2e298f2fffd1 5f747bac4f06 358eaf67b52b e2b10163e842 8182fb8e1ab9 5b8e6a37abe6 878ff1b86329 ff83af02bdd4 a1539ca3af4d f2a34c8dc5a1 c6a70489dced f093ea81cc6c 5127c386208d 6bc43ecbec13 f202b32d61fd 7150efa3e4cb 403c292341ce 349ae038ae77 70a6dde7fc76 a6b60226f33e 202da8ef023f a8ceae351f3f bf4aab5cc8d2 d613dc02aa4e 62757e6c2d8d 2fb48b53935f fd9a618b3479 9afb7f33647c ee55e219402c 654fb820cdbb a9a8cfed4a1b d4de0461491a 5d2fb30f6dae 49d743f557a6 ab85333286ac a84da360551e 002bd52b2cdf b5231312a863 1989e31e8ae3 443c2e9546ea 3e957847b6d4 33a5d2a869eb fc2da7ec3853 76d363288bb4 5ac65581e50c d61d6b13ef91 8378d593f361 eee8eecc8e35 89db66291520 69befaad39f5 f5b6d8d0b2a1 d15c3751bfec ac16f41060ce 8081d9c7aae1 adc5a8e016cc 9af4fbd436e2 939815dde184 b843e657b3e1 041173b9130f 2a364021c112 77a17159a673 686a8e40c845 cc67aa0f1a6a ba47ec458edf 38128a5f440a 11b0064004db 4a1467eaaa5f 473173ea31b6 7eea47ad5759

## Never replayed

None are left.

## How to go on

Every commit has run. A full run must be green, except for what is named above.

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

## Tools

`replays-tools` holds the scripts of the second job, with fixed paths in `/tmp/run/r2`. `content.py` describes what each commit edited, `choose2.py` orders the commits that are left, `loop.sh` replays them in batches, and `parse.py` lists the results. `why.py <commit>` shows what the raw files say about each finding, `hom.py` the homographs of a word, and `q.py`, `lr.py` and `diff.py` an object, what refers to a word, and what changed in it. None of them prints texts, except the names of parts of speech in `why.py`.
