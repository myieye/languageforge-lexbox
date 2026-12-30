#!/bin/bash
# one worker, because the machine is shared
cd /tmp/run/obn
python3 matrix.py --edits all variants "variant types" merge "merge, undone" "links to meanings" subsenses "custom texts" "reversal entries" "reviewed marks" > m1.log 2>&1
python3 matrix.py --deletes all merge "links to meanings" variants subsenses "comment on a meaning" "custom texts" > m2.log 2>&1
python3 matrix.py --edits "variant deleted" "merge, deleted" "custom fields" "custom field deleted" "default view" "read-only fields in views" "comment on a meaning" "a word at once" "word list" > m3.log 2>&1
