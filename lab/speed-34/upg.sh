export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna TEMPLATES=/root/.nuget/packages/sil.lcmodel/11.0.0-beta0184/contentFiles/Templates
cd /tmp/run/r34; rm -rf base-new; cp -r base base-new; cd lab-new; dotnet SpeedLab.dll /tmp/run/r34/base-new upgrade extra vacuum counts 2>&1 | cut -c1-300
