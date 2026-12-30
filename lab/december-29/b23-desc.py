"""Usage: b23-desc.py <old body file> <new body file> <short head> <ci text>. Fetch the body again first:
gh api repos/myieye/languageforge-lexbox/pulls/149 --jq .body > old.md
Adds batch twenty-three to #149's description. The markers @TRIED@ and EXTRA are filled below."""
import sys
old, new, head, ci = sys.argv[1:5]
s = open(old).read()
def once(a, b):
    global s
    assert s.count(a) == 1, (s.count(a), a[:80])
    s = s.replace(a, b)

once("5 custom fields (#202), 6 reversal entries (#219, #233). Harmony refuses",
     "5 custom fields (#202, #314), 6 reversal entries (#219, #233), 7 the reviewed mark (#304), 8 subsenses (#308). Versions 3 to 6 are as they were, so test projects made since then still open; "
     "delete those that have custom fields of the type list or paragraph, because a device doesn't read their list again by itself (#314). Harmony refuses")
once('| #166 | `claude/refresh-role-when-refused` | 9efaeb84b |', '| #166 | `claude/refresh-role-when-refused` | 0c1c900e7 |')
row = next(l for l in s.split('\n') if l.startswith('| Harmony fork PR 2 |'))
once(row, '''| #304 | `claude/reviewed-mark` | 28356be51 |
| #309 | `claude/reviewed-mark-screens` | 9830db34c |
| none | `claude/lab-reviewed-on-everything` (how #304 and #309 fit the rest) | a0a90468d |
| #314 | `claude/custom-field-targets` | 0cd79fd17 |
| #310 | `claude/reversal-3-screen` | 10409a453 |
| #308 | `claude/subsenses-read-only` | @308@ |
| #320 | `claude/live-update-older-change` | ea34a870e |
| none | E2E tests with two devices, taken over as one commit from `claude/lab-two-devices-e2e` | at fde561459 |
''' + row)
section = open('/tmp/run/b23-section.md').read()
anchor = '**The sync checks have far fewer known failures now.**'
once(anchor, section + '\n' + anchor)
start = '**Changed since the last review:** 025d501a7:'
once(start, f"**Changed since the last review:** {head}: {open('/tmp/run/b23-changed.md').read().strip()} {ci}\n\nBefore that: 025d501a7:")
s = s.replace('@308@', open('/tmp/run/b23-308.txt').read().strip())
assert len(s) < 65536 * 4
open(new, 'w').write(s)
print(len(s), 'characters')
