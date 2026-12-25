#!/usr/bin/env python3
"""shrink.py in.fwdata out.fwdata: drops Scripture, texts, wordforms, key terms and anthropology categories, which
are over 90% of sena-3 and which FW Lite doesn't read. LCM itself fails to delete them, so this edits the file."""
import re
import sys

ROOT_CLASSES = {"Scripture", "Text", "WfiWordform", "ChkTerm", "ChkRef", "CmAnthroItem", "PunctuationForm", "CmBaseAnnotation"}
text = open(sys.argv[1], encoding="utf-8").read()
objects = re.compile(r"<rt [^>]*?(?:/>|>.*?</rt>)\s*", re.S)
attr = lambda name, rt: (re.search(rf'^<rt [^>]*?\b{name}="([^"]+)"', rt) or [None, None])[1]

owner, dropped = {}, set()
for m in objects.finditer(text):
    guid = attr("guid", m[0])
    owner[guid] = attr("ownerguid", m[0])
    if attr("class", m[0]) in ROOT_CLASSES: dropped.add(guid)

def is_dropped(guid):
    chain = []
    while guid and guid not in dropped:
        chain.append(guid)
        guid = owner.get(guid)
    if guid: dropped.update(chain)
    return guid is not None

for guid in owner: is_dropped(guid)
text = objects.sub(lambda m: "" if attr("guid", m[0]) in dropped else m[0], text)
text = re.sub(r'<objsur guid="([^"]+)" t="[or]" ?/>\s*', lambda m: "" if m[1] in dropped else m[0], text)
open(sys.argv[2], "w", encoding="utf-8", newline="").write(text)
print(f"dropped {len(dropped)} of {len(owner)} objects")
