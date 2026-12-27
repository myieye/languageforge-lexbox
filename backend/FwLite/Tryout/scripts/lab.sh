#!/bin/bash
export TRYOUT_ROOT=/tmp/claude-0/t3 Analytics__Enabled=false
exec /tmp/claude-0/dn /home/user/wt/lab3/backend/FwLite/Tryout/bin/Debug/net11.0/Tryout.dll "$@"
