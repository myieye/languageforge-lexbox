#!/bin/bash
# aw-pr.sh head base title bodyfile
set -eu
cat > /tmp/run/keep/aw-body.md <<X
[Claude, autonomous] Not reviewed by a person yet.

$(cat "$4")

### Review record

| Review | Done | At commit | Result |
| --- | --- | --- | --- |
| Risk agent | no | | |
| /polish | no | | |
| /code-review | no | | |
| Devin | no | | |
| CodeRabbit | no | | |
| In the combined branch | no | | |

**Changed since the last review:** not reviewed
**Worth more review:** ${5}

🤖 Generated with [Claude Code](https://claude.com/claude-code)

https://claude.ai/code/session_01AM78WC3WYWH4euAHNzvjeA
X
gh api repos/myieye/languageforge-lexbox/pulls -f title="$3" -f head="$1" -f base="$2" -F draft=true -F body=@/tmp/run/keep/aw-body.md --jq .number
