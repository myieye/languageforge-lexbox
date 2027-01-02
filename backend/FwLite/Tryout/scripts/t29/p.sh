#!/bin/bash
curl -s -m ${TL:-110} --data-binary @- http://localhost:5977/ | cut -c1-${W:-1500} | head -${L:-120}
