#!/bin/bash
# newfarm <code>: fresh synced project
. /tmp/claude-0/-home-user/d8b712f2-56db-58d8-9eaa-ba47d4e268d4/scratchpad/env.sh; T=$S/tryout
$T/t.sh seed $1 2>&1 | tail -5; $T/t.sh sync $T/crdt $1 $1 2>&1 | tail -3
