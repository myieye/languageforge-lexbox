"""Replaces people's names and notebook text in .fwdata files, so that the fixtures name nobody.
Usage: anonymize.py <file.fwdata>..."""
import re
import sys

OBJECT = re.compile(rb'<rt class="(CmPerson|RnGenericRec)".*?</rt>', re.S)
TEXT = re.compile(rb'(<(AUni|Uni|Run)\b[^>]*>)[^<]+(</\2>)')

for path in sys.argv[1:]:
    with open(path, 'rb') as f:
        data = f.read()
    data = OBJECT.sub(lambda m: TEXT.sub(rb'\1Example\3', m[0]), data)
    with open(path, 'wb') as f:
        f.write(data)
