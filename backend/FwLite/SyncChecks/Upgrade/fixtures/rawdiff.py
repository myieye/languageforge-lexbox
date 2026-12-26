#!/usr/bin/env python3
"""rawdiff.py before.fwdata after.fwdata [-v]: every difference in the raw FLEx file, counted by class and property."""
import sys
import xml.etree.ElementTree as ET
from collections import Counter


def load(path):
    objects = {}
    for _, el in ET.iterparse(path):
        if el.tag == "rt":
            props = {(c.get("name") if c.tag == "Custom" else c.tag): ET.tostring(c, encoding="unicode").strip() for c in el}
            objects[el.get("guid")] = (el.get("class"), el.get("ownerguid"), props)
            el.clear()
    return objects


before, after = load(sys.argv[1]), load(sys.argv[2])
counts, examples = Counter(), {}
def add(kind, guid, detail=""):
    counts[kind] += 1
    examples.setdefault(kind, (guid, detail))

for guid in before.keys() | after.keys():
    if guid not in after: add(f"deleted {before[guid][0]}", guid)
    elif guid not in before: add(f"added {after[guid][0]}", guid)
    else:
        (cls, owner, a), (_, new_owner, b) = before[guid], after[guid]
        if owner != new_owner: add(f"moved {cls}", guid)
        for prop in a.keys() | b.keys():
            if a.get(prop) != b.get(prop): add(f"changed {cls}.{prop}", guid, f"{a.get(prop)}\n     -> {b.get(prop)}")
for kind, count in sorted(counts.items()):
    print(f"{count:6} {kind}")
    if "-v" in sys.argv: print("    ", *examples[kind])
if not counts: print("       no difference")
