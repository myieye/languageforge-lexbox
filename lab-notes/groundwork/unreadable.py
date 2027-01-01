# Lists dictionary records with text in a custom field that their class no longer has. Usage: python3 unreadable.py <projects folder, or an unpacked backup>
import os, sys, xml.etree.ElementTree as ET
outside = {"Text", "StText", "StTxtPara", "StFootnote", "StStyle", "RnResearchNbk", "RnGenericRec", "CmPerson", "CmLocation", "CmAnthroItem", "ChkRef", "ChkTerm", "Scripture"}
base = {"MoStemAllomorph": "MoForm", "MoAffixAllomorph": "MoAffixForm", "MoAffixProcess": "MoAffixForm", "MoAffixForm": "MoForm"}
base |= dict.fromkeys(["PartOfSpeech", "CmSemanticDomain", "LexEntryType", "LexRefType", "MoMorphType", "CmCustomItem"], "CmPossibility")
projects = hits = 0
for folder, _, files in os.walk(sys.argv[1]):
    for path in (os.path.join(folder, f) for f in files if f.endswith(".fwdata")):
        projects, found, fields = projects + 1, 0, set()  # each class has its own fields, even with the same name
        try:
            events = ET.iterparse(path, events=("start", "end"))
            _, root = next(events)
            for event, e in events:
                if event == "start": continue
                if e.tag == "CustomField": fields.add((e.get("class"), e.get("name")))
                elif e.tag == "rt":
                    record = c = e.get("class", "")
                    classes = [c]
                    while c := base.get(c): classes.append(c)
                    bad = sorted({x.get("name") for x in e.findall("Custom") if not any((k, x.get("name")) in fields for k in classes)})
                    if bad and record not in outside and not record.startswith("Scr"):
                        found += 1
                        if found <= 5: print(f"{path}: {record} {e.get('guid')}, field: {', '.join(bad)}")
                    root.clear()
            if found > 5: print(f"{path}: and {found - 5} more")
        except (ET.ParseError, StopIteration) as x: print(f"{path}: can't be read as XML: {x}")
        hits += found > 0
print(f"{projects} project files looked at, {hits} with such records")
