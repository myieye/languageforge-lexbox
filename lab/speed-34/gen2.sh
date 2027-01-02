export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna TEMPLATES=/root/.nuget/packages/sil.lcmodel/11.0.0-beta0184/contentFiles/Templates EDITS=3000
cd /root/wt/r34-dev/backend/FwLite/SpeedLab; grep -c "MediaUri.NotFound" Program.cs; dotnet publish -c Release -o /tmp/run/r34/lab-dev2 -clp:ErrorsOnly --nologo; echo built $?
B=/tmp/run/r34/base2; rm -rf $B; mkdir $B; cd /tmp/run/r34/lab-dev2; for p in make import history remote vacuum counts; do dotnet SpeedLab.dll $B $p 2>&1 | grep -v chunk | cut -c1-300; done
rm -rf ${B}-new; cp -r $B ${B}-new; cd ../lab-new2; dotnet SpeedLab.dll ${B}-new upgrade extra vacuum | cut -c1-200; date
