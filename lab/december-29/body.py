import re,sys
p='/tmp/claude-0/-home-user/b79e1262-c717-5fd2-a2d8-4223995ea084/scratchpad/pr191.md'
s=open(p).read()
def r(a,b):
    global s
    assert s.count(a)==1,(s.count(a),a[:60]); s=s.replace(a,b)
r('''| Any other with over 100''','''| Tibetan, in ICU's own Tibetan order | its root letters: སྐ and དཀ are under ཀ, where that order puts them. Other orders go by the first letter as written, and so does the grid |
| Tamil | a consonant without a vowel, as in ஸ்ரீ, is under its consonant |
| Any other with over 100''')
r('''### What was compared,''','''Thai, Lao, Tai Viet and New Tai Lue write some vowels before the consonant they sort by. The letter is always the consonant, also when no word starts with it.

ICU's AlphabeticIndex isn't used: icu.net, the ICU binding here, doesn't have it. The Chinese groups come from the same marks in ICU's sort orders that it reads.

A letter never appears twice, with one exception that is meant: a list with Chinese can have a sound and a letter of the same name (the sound A and the Latin letter A), in two places.

### What it costs

Measured with the real app and new CRDT projects of made-up Latin words, with this button and with the same build without it. To stand in for a phone, everything ran at about a fifth of its speed: Chromium with its own CPU throttling, the .NET side by stopping it four fifths of the time. Medians in ms, five runs each, taking turns.

| | 1,500 words: with | without | 20,000 words: with | without |
| --- | --- | --- | --- | --- |
| First word on screen | 3,041 | 3,239 | 2,738 | 2,944 |
| Rows after a jump, right after loading | 761 | 708 | 1,193 | 1,119 |
| Rows after a jump, later | 721 | 746 | 1,191 | 1,133 |
| One frame while scrolling, median / 95% | 32 / 56 | 32 / 47 | 31 / 48 | 30 / 45 |
| Save a gloss | 155 | 174 | 174 | 184 |
| Save again while the list refreshes | 132 | 123 | 152 | 155 |
| Key press to screen, median / slowest | 36 / 58 | 36 / 59 | 34 / 44 | 33 / 54 |
| The button appears after the first word | 90 | | 431 | |
| Working out the letters again after an edit, in the background | 59 | | 406 | |

The differences go both ways and are smaller than those between runs. So the list, typing and saving don't wait for the letters, and nothing was optimized. Nearly all of the time is the sorted query: finding the letters in 20,000 sorted words takes 3 to 11 ms at full speed (Latin, Thai, Tibetan, Ethiopic). Not covered: a real phone, the very first opening after the app starts, and other lists than headwords from A to Z.

### What was compared,''')
s=re.sub(r'\| Slow on a big project \|.*\n','| Slow on a big project | measured, see "What it costs". FieldWorks projects, which only open on computers: 54 to 108 ms for the whole call with 20,000 words, measured before the redesign |\n',s)
s=re.sub(r'\| Letters differ from the sort order \|.*\n','| Letters differ from the sort order, or come twice | tests in about 30 languages and scripts, among them Arabic, Urdu, Persian, Hebrew, Hindi, Bengali, Tamil, Khmer, Burmese, Cherokee, N\'Ko, Adlam, kana, Thai, Lao, Tibetan and Ethiopic, composed and decomposed; random words in 24 scripts, where no letter may come twice; custom rules with digraphs, trigraphs, apostrophe and private characters, and rules that split a consonant; four Chinese orders |\n',s)
r('| Devin | yes | 71a34c1fa | 2 non-severe:','| Devin | yes | DEVSHA | DEVRES At 9dfbc653a: 2 non-severe in the new code, both real: no letters at all if a project sorts a Tibetan stack before every root letter, and a letter shown twice if a project sorts one form of a consonant before the others (also in Ethiopic, older than this). Fixed in e7582e6da, the three new test cases failed before. A Tamil consonant without a vowel that a project puts right before its consonant shares its place, on purpose. At 71a34c1fa: 2 non-severe:')
r('| In the combined branch | yes | 002947856 | In #149','| In the combined branch | trial | e7582e6da | Merged without a conflict on claude/lab-letters-on-everything, CI there: CIEVERY. Before, 002947856 in #149')
s=re.sub(r'\*\*Changed since the last review:\*\*.*\n','**Changed since the last review:** since the risk agent: letters for Tibetan and Tamil (9dfbc653a, e7582e6da), read by Devin.\n',s)
s=re.sub(r'\*\*CI:\*\*.*\n','**CI:** CI191\n',s)
s=re.sub(r'\*\*For #149:\*\* .*\n','**For #149:** merges into a14034dd9 without a conflict.\n',s)
for a in sys.argv[1:]:
    k,v=a.split('=',1); assert k in s; s=s.replace(k,v)
import json; json.dump({'body':s},open('/tmp/run/keep/191.json','w'))
