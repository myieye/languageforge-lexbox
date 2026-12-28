import json,sys
b=open('/tmp/run/md-pr.md').read()
def r(a,c):
    global b
    assert a in b,a[:60]; b=b.replace(a,c)
r("""| `Merge:Entry`, `Merge:Sense` | `EntityId`, `IntoId` | Moves everything that points at the merged one, and deletes it |""",
"""| `Merge:Entry` | `EntityId`, `IntoId`, `CombinedSenses` (pairs of `SenseId`, `IntoId`, left out when there are none) | Moves everything that points at the merged word, combines the chosen meanings, and deletes the word |
| `Merge:Sense` | `EntityId`, `IntoId` | The same for a meaning by itself |""")
r("LOSSES","""| | Histories | Old lost something | New |
| --- | --- | --- | --- |
| Three devices, without FieldWorks | 1,080 | 0 | 0 |
| With FieldWorks syncs, some killed halfway | 270 | 5 | 5, the same ones |

With FieldWorks, all 270 also end in the same state both ways. The five: FieldWorks merges and is then edited before the next sync, so the merge isn't recognized; and a picture added in FieldWorks to a meaning after a sync that was killed, where no merge is involved.""")
r("1,112 lines added","1,141 lines added")
r("""**Found while comparing, and fixed:**""","""**Found by Devin, and fixed:** a merge that does nothing still combined the chosen meanings, so `Merge:Entry` holds the pairs now; and the examples of several combined meanings got the same places.

**Found while comparing, and fixed:**""")
r("""- The random merges with a crashed""","""- Two older findings of Devin are in code taken over from #256, neither checked nor changed here: a headword that is a word of a longer form ("snow" in "snow storm") can make a move and a delete look like a merge, and an allomorph with the text of the headword goes although its other spelling differs.
- The random merges with a crashed""")
r("| Risk agent | yes | 704090344 |","| Risk agent | yes | d4e0f3c9f |")
r("| Devin | no | | |","| Devin | yes | d4e0f3c9f | clean. Before that 3 severe at 704090344 (1 fixed, 2 in code of #256, see Known limits) and 1 small, fixed |")
b=b.replace("only its author has read it.","only its author and Devin have read it.")
b=b.replace("\n**Speed,**","\nCI at d4e0f3c9f: "+sys.argv[1]+"\n\n**Speed,**",1)
json.dump({"body":b},open('/tmp/run/md-pr2.json','w'))
