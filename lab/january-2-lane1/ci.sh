R=repos/myieye/languageforge-lexbox; sleep 90
for i in $(seq 75); do o=""; n=0; for r in "$@"; do s=$(gh api $R/actions/runs/$r --jq '.status+" "+(.conclusion//"")+" "+.name+" "+.head_branch+" "+(.id|tostring)'); o="$o$s
"; case "$s" in completed*cancelled*) n=$((n+1));; completed*failure*) n=99;; completed*) n=$((n+1));; esac; done; [ $n -ge $# ] && break; sleep 60; done; echo "$o"
