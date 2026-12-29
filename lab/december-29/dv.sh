PR=github.com/myieye/languageforge-lexbox/pull/$1; A=https://app.devin.ai/api/pr-review
J=$(curl -s --compressed "$A/jobs?pr_path=$PR" | jq --arg s "$2" '[.jobs[]|select(.commit_sha|startswith($s))][0]')
jq -r .status <<<"$J"; I=$(jq -r .job_id <<<"$J"); V=$(jq -r '[.versions[]|select(.metadata.is_finished==true)]|last|.id' <<<"$J")
curl -s --compressed "$A/job-result/$I/$V?pr_path=$PR" | jq -r '.lifeguard_result.bugs[]|"[\(.severity)] \(.head_sha|tostring|.) \(.title) \(.file_path):\(.start_line)\n   \(.description|tostring|.[:900])"'
