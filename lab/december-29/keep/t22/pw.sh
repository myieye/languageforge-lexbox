#!/bin/bash
cd /home/user/wt/tryout/frontend/viewer; export PATH=/root/.dotnet:$PATH FwLite__DevAssetsPort=5670 AUTO_START_SERVER=true
timeout 570 pnpm exec playwright test --config tests/ui/zz-local.config.ts --project=chromium --trace off "$@" 2>&1 | grep -v "^ *at \|✓\|^$" | tail -${L:-40} | cut -c1-220
