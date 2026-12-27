ps -C python3 -o pid,args | grep 'run.py' | awk '{print $1}' | xargs -r kill; sleep 1
ps -C dotnet -o pid,args | grep -E '/(ps|lc)[12]/|(FwLiteProjectSync|LcmCrdt).Tests.dll' | awk '{print $1}' | xargs -r kill
