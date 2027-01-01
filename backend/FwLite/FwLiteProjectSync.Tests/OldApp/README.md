# A device with an older app

`RandomRestoreWithOldAppTests` has an older app among its devices. Without `OLD_APP` a device of this build takes its place, one that leaves out a step.
With it, a real older build does. `OldApp.cs` runs inside a checkout of that build and uses its types and packages. From the root of this repository:

```sh
git worktree add --detach ../old-build 73da8090a
mkdir ../old-build/backend/FwLite/OldApp && cp backend/FwLite/FwLiteProjectSync.Tests/OldApp/OldApp.cs ../old-build/backend/FwLite/OldApp/
dotnet build ../old-build/backend/FwLite/OldApp/OldApp.cs -o ../old-app
OLD_APP=$PWD/../old-app/OldApp.dll RESTORE_SEEDS=1-20 dotnet test backend/FwLite/FwLiteProjectSync.Tests --filter "FullyQualifiedName~RandomRestoreWithOldAppTests"
```

73da8090a is `develop` of December 23, 2026. The workflow "Fork long tests" does the same.
