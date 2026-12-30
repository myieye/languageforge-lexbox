"""subsenses.py <project.fwdata>: gives the first three words a second meaning, and two meanings below their first one.
FW Lite can't make those itself yet."""
import sys, uuid
import xml.etree.ElementTree as ET

path = sys.argv[1]
tree = ET.parse(path)
root = tree.getroot()
by_id = {rt.get('guid'): rt for rt in root.findall('rt')}

def own(parent, field, child):
    at = parent.find(field)
    if at is None:
        at = ET.SubElement(parent, field)
    ET.SubElement(at, 'objsur', guid=child, t='o')

def sense(parent, gloss):
    guid = str(uuid.uuid5(uuid.NAMESPACE_URL, gloss))
    rt = ET.SubElement(root, 'rt', {'class': 'LexSense', 'guid': guid, 'ownerguid': parent.get('guid')})
    ET.SubElement(ET.SubElement(rt, 'Gloss'), 'AUni', ws='en').text = gloss
    own(parent, 'Senses', guid)

entries = [rt for rt in root.findall('rt') if rt.get('class') == 'LexEntry' and rt.find('Senses') is not None][:3]
for entry in entries:
    first = by_id[entry.find('Senses/objsur').get('guid')]
    name = first.find('Gloss/AUni').text
    for n in (1, 2):
        sense(first, f'{name}, kind {n}')
    sense(entry, f'{name}, second')
tree.write(path, encoding='utf-8', xml_declaration=True)
