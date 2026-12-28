. /tmp/x/mut2/env.sh; cd /tmp/x/mut2; W=/home/user/wt-mut2/backend/FwLite
bash synctests.sh LcmCrdt.Tests; bash buildmut.sh FwLiteProjectSync.Tests
for i in 2 3; do rm -rf lc$i; cp -r $W/LcmCrdt.Tests/bin/Debug/net11.0 lc$i; done; rm -rf ps1; cp -r $W/FwLiteProjectSync.Tests/bin/Debug/net11.0 ps1
run(){ (cd $1; JOB=/tmp/x/mut2/$2.json OUT=/tmp/x/mut2/in-$2.json nohup nice timeout 5400 dotnet test $3.Tests.dll --nologo --filter "FullyQualifiedName~InProcMutants" > ../in-$2.out 2>&1 &) ; }
run lc2 job1 LcmCrdt; run lc3 job2 LcmCrdt; run ps1 job4 FwLiteProjectSync
