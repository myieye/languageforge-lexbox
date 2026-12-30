python3 /tmp/run/wp2-show.py /tmp/run/$1 "$2" ${3:-260} | grep -E "not expected|not there|Findings"
