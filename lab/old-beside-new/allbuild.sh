#!/bin/bash
(/tmp/run/obn-h.sh rel; /tmp/run/obn-h.sh old) & (/tmp/run/obn-h.sh mid; /tmp/run/obn-h.sh new); wait
