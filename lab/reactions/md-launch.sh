A=https://app.devin.ai/api/pr-review; P=github.com/myieye/$1/pull/$2; S=$(gh api repos/myieye/$1/pulls/$2 --jq .head.sha)
curl -s --compressed -X POST $A/maybe-launch -H 'content-type: application/json' -d "{\"pr_path\":\"$P\",\"commit_sha\":\"$S\"}" | head -c 300
