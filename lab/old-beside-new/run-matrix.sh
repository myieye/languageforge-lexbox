#!/bin/bash
# one worker, because the machine is shared
cd /tmp/run/obn
python3 matrix.py --quick --groups > m-groups.log 2>&1
