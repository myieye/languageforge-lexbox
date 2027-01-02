#!/bin/bash
# base.sh <dir A> <code>: raw changes in the .fwdata since the last call
cd $(dirname $0); f=$1/fw/$2/$2.fwdata; b=last-$1-$2.fwdata; [ -f $b ] || cp fw0/kamusi/kamusi.fwdata $b
python3 fwdiff.py $b $f | cut -c1-${W:-420}; cp $f $b
