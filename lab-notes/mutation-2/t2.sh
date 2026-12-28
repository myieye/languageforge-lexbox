# t2.sh "ids" FILTER [PROJECT] : the tests with each mutant on, in wt-mut2
. /tmp/x/mut2/env.sh; cd /home/user/wt-mut2/backend/FwLite; for i in $1; do echo "== $i: $(MUT=$i timeout 400 dotnet test ${3:-FwLiteProjectSync.Tests} --no-build --nologo --filter "$2" 2>&1 | grep -E "^\s+Failed |Passed!|Failed!|Aborted" | cut -c1-170 | head -${4:-4})"; done
