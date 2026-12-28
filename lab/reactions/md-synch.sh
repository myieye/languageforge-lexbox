set -e
cd /home/user/wt/mergedyn
git ls-files -z backend/harmony | xargs -0 rm -f
git -C /home/user/wt/mergedyn-harmony archive HEAD | tar x -C backend/harmony
# plus Harmony fork PR 8, as in the commit before
git checkout HEAD -- backend/harmony/src/SIL.Harmony/Db/FastProjection.cs backend/harmony/src/SIL.Harmony.Tests/Db/ProjectionOrderTests.cs
git add -A backend/harmony
