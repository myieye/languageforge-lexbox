# red36 (January 1)
- LiveSena3Sync: snapshot holds the same 11 variant types and 3 custom fields, now in order of id. Renewed on lab-red36 and on #284. Old snapshot synced with 0/0 changes.
- OrderHistoriesSyncTests: linq2db's query cache (10,000, whole process). After ~25 min the sweep has given often used queries 4 to 12+ hours, new ones are dropped first. Measured: Components 30 s with an empty cache, 220 s with one full of hot queries (3,584 compiles instead of 3). Full but not yet "hot": 30 s.
- In the green runs the tests from minute 20 on were already 2 to 4 times slower. The order of the classes is random.
- Fix: AddTestLcmCrdtClient clears the cache every 200 test projects. On lab-red36 and #370.
- Opening a project again in the same app adds no queries; another project adds its own set (6 for opening, about 17 after a sync).
- Full project locally with the cure (crowded machine, about twice as slow all through): no slowdown at the end; the four OrderHistories cases 83-240 s in minutes 21-32. One failure: ImportedProjectTests.AnImportedProjectIsNotListedUntilItIsComplete, which polls every 5 ms for a file that exists only briefly.
- Why each project has its own queries: linq2db's ConnectionOptions id contains the connection string. Same versions and options on develop and 61e5da092.
- One process, 130 projects, room for 300 queries: 15 queries per project, 3 of them stay 24 h. From project 100 on only hot ones are left; sync about 1.2 s instead of 1.0 s. At the real size that is about 3,300 projects in 24 h.
- Cure for the product, not on lab-red36: claude/lab-red36-many-projects. Probes: /tmp/run/r36-ZzLeakTests.cs, /tmp/run/r36-ZzManyProjects.cs
