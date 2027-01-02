#!/bin/bash
# round <code>: sync and show what changed in the raw file, then sync again (must be 0/0)
. /tmp/claude-0/-home-user/d8b712f2-56db-58d8-9eaa-ba47d4e268d4/scratchpad/env.sh; T=$S/tryout; f=$T/fwsync/$1/$1.fwdata
cp $f $T/before.fwdata; $T/t.sh sync $T/crdt $1 $1 2>&1 | tail -${2:-6}; python3 $T/fwdiff.py $T/before.fwdata $f; $T/t.sh sync $T/crdt $1 $1 2>&1 | tail -1
