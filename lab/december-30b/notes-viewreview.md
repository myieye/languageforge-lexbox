# viewreview (started 11:39)
#133: 28 histories run against real Autosave, nothing hidden that is missing; random test 600 seeds x4 ok. Added autosave-messages test.
 Residual (safe direction): refusal arrives while the longer text is still uncommitted in the field -> message stays though the longer text is saved later (seen in Playwright). Later edits of other fields are folded in the refused edit -> message may stay longer.
 Planted: 4 of 5 caught; missed: shared-message guard (`missing.some`) redundant.
#358: double Back at 0..600 ms, Back while saving, both probed in Chromium: no trap, second Back = keep editing; history stays balanced. No fault.
#366: 90 codes run (vr-codes.mjs). arc (Aramaic, ancient script by default) as analysis was forced ltr -> fix. Uses Intl.Locale.maximize not getTextInfo (Chrome 74+, Safari 14+; without it -> auto). bej/swb/zdj/mfa without script -> rtl though often Latin: FieldWorks adds Latn then; uncertain.
#352/#191/#360/#361/#359: read; no fault. Ctrl+B never makes bold anywhere (no such feature); PR 359 says so.
FAULT (combination #251+#366): `pe-11` on rtl input = left padding, text ran under the audio button. Fixed on claude/audio-in-fields bd9d7deb8, test in lab right-to-left.test.ts (failed first).
#366 ancient scripts b4de87e93. Tests added: #358 3dc5a98be, #361 7b9730f36, #368 662712024, #133 13333104f.
#167 merged 161cd8751 (123 UI tests passed). #277 da0776768, #185 in /home/user/wt/vr-185.
Virtual list: 200 scroll steps with 38 long definitions, no jump.
Planted 20: P3,P5,P7,P8,P9,P12,P15 + missing.some missed; P3,P5,P8 have tests now; P9,P12 equivalent
#185 546d4156d, #277 da0776768, #167 161cd8751 pushed. Lab 2d912b84a (103 UI tests passed before the last merge of lab-batch26-lane3, which brought .NET only as far as looked at).
CI: 52748685118 lab, 52748469471 #277, 52748466273 #185, 52747062244 #251, 52745831967 #167, 52744142495 #366. All queued/in progress at 12:22.
Planted 20: 12 caught, 8 missed (3 now tested, 3 harmless, 2 open: SenseRow clamp, single rich field dir)
DONE 12:22
