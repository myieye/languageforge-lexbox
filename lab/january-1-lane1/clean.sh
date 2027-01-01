cd /home/user/languageforge-lexbox
used=$(ls -l /proc/[0-9]*/cwd 2>/dev/null | grep -o '/home/user/wt/[^/ ]*' | sort -u); echo "in use: $used"
for d in $(git worktree list --porcelain | sed -n 's/^worktree //p' | grep /home/user/wt/); do n=$(basename $d)
 case $n in notes|tryout39*|rehearsal2*) continue;; esac
 echo "$used" | grep -qx "$d" && { echo "busy $n"; continue; }
 [ -n "$(git -C $d status --porcelain | head -1)" ] && { echo "dirty $n"; continue; }
 h=$(git -C $d rev-parse HEAD); [ -n "$(git branch -r --contains $h 2>/dev/null | head -1)" ] || { echo "unpushed $n"; continue; }
 grep -rlq "/home/user/wt/$n/" /home/user/wt/tryout39/*.local* 2>/dev/null && { echo "borrowed $n"; continue; }
 find $d -maxdepth 3 -type l 2>/dev/null | head -0
 git worktree remove $d 2>&1 | tail -1 && echo "removed $n"; done
df -h /home | tail -1
