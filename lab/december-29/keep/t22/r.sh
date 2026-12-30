#!/bin/bash
cd $(dirname $0); timeout ${TL:-280} node $@ 2>&1 | grep -v "FLOG\|^\s*- \|\[2m\|^    \|^$\|^  log:\|^  \]\|^  name\|^}\|Node.js v\|run_main\|triggerUncaught" | cut -c1-${W:-1200} | head -${L:-60}
