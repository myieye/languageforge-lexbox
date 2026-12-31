# Is the door open? (throwaway lab, never merge)

A small version of the typed-sense trial's layer for liblcm (`MiniLcm/Models/Lcm`, `EditFieldsChange`, `CreateLcmEntityChange`: its own code, shortened),
added beside what 61408af01 stores, as model version 11. The tests put it beside a real build of 61408af01 in a process of its own.

```sh
git worktree add --detach ../old61408 61408af01
mkdir ../old61408/backend/FwLite/OldApp
cd backend/FwLite/LcmCrdt.Tests/DoorOpen
cp DeviceApp.cs OldApp.cs ../../../../../old61408/backend/FwLite/OldApp/
cp OldApp.csproj.txt ../../../../../old61408/backend/FwLite/OldApp/OldApp.csproj
(cd ../../../../../old61408/backend/FwLite/OldApp && dotnet build)
OLD_APP=<that folder>/bin/Debug/net11.0/OldApp.dll dotnet test --filter DoorOpen
```

The server is imitated: it keeps the JSON of the commits with sorted properties, and fails when a device sends a commit back changed.
The accepted lists of change types and model versions weren't updated on this branch, so the `Verified` tests fail here.
