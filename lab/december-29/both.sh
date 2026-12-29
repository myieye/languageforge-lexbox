#!/bin/bash
# both.sh worktree filter: FwDataMiniLcmBridge tests with today's liblcm and with pr430
cd $1/backend/FwLite/FwDataMiniLcmBridge.Tests
echo TODAY; timeout 1400 /tmp/run/dn test --filter "$2" 2>&1 | grep -E " error |Failed|Passed|Expected|Exception" | sort -u| cut -c1-330 | tail -40
echo PR430; /tmp/claude-0/-home-user/b79e1262-c717-5fd2-a2d8-4223995ea084/scratchpad/new.sh $PWD/bin/Debug/net11.0 FwDataMiniLcmBridge.Tests "$2" 400 | grep -E "Failed|Passed|Expected|Exception"| tail -40
