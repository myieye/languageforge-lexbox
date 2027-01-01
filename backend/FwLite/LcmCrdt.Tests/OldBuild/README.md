# What an older build makes of our changes

`OldBuildTests.Written.verified.txt` has every change type that `develop` knows, as this build writes it and the server returns it:
once with a value for each member, and once with as little as possible.
`OldBuildTests.StoredByDevelop.txt` has what a real `develop` build stores after receiving them, in the same order.
The test fails if reading the second gives another change than reading the first: a device that had an old app would then differ from the others for good.

## When it fails

- **`WhatThisBuildWrites`:** a change got a new member, or is written differently. Accept the new file, then renew the other one.
- **`AnUpdatedDeviceReplaysTheSameAsANewOne`:** the old build stores a default for something that means more to this one, or drops it. Don't edit the
  file. Write something that an old app keeps: a value it knows on a member it knows. Members it doesn't know are kept since Harmony #178
  (December 2026, only on the change itself, never inside a nested object). Builds before that drop them.

## Renew `StoredByDevelop.txt`

`OldBuild.cs` runs inside a checkout of the old build and uses its types, options and packages. From the root of this repository:

```sh
git worktree add --detach ../old-build 73da8090a
cp backend/FwLite/LcmCrdt.Tests/OldBuild/OldBuild.cs ../old-build/backend/FwLite/
tests=$PWD/backend/FwLite/LcmCrdt.Tests/OldBuild
(cd ../old-build/backend/FwLite && dotnet run OldBuild.cs changes $tests/OldBuildTests.Written.verified.txt $tests/OldBuildTests.StoredByDevelop.txt)
```

Last made with 73da8090a, `develop` of December 23, 2026. Use the last build that people have from before the model version with the new member, never one
that has it: `OldModelVersion` in the test is that build's latest model version.
