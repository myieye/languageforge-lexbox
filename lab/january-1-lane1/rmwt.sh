cd /home/user/languageforge-lexbox
for n in "$@"; do d=/home/user/wt/$n; [ -d $d ] || continue
 ls -l /proc/[0-9]*/cwd 2>/dev/null | grep -q "$d" && { echo "busy $n"; continue; }
 [ -n "$(git -C $d status --porcelain | head -1)" ] && { echo "dirty $n"; git -C $d status --porcelain | head -3; continue; }
 h=$(git -C $d rev-parse HEAD); git branch -r --contains $h 2>/dev/null | grep -q . || { echo "unpushed $n"; continue; }
 git worktree remove $d && echo "removed $n"; done; df -h /home | tail -1
