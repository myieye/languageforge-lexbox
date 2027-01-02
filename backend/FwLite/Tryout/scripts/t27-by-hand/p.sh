#!/bin/bash
# p.sh < code
curl -s -m ${TL:-110} --data-binary @- http://localhost:6099/ | cut -c1-${W:-1500} | head -${L:-120}
