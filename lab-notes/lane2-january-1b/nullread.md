# A word without a text made lists unreadable

Fixed. It is in develop too: the two commits below can be cherry-picked there, in this order, without a conflict. Tried on develop: the three tests fail with the first commit and pass with the second.

- ca173a4e9 the failing tests (`NullInFirstRowTests` in LcmCrdt.Tests)
- 71970c532 the fix (`ComputedColumnReaders` in LcmCrdt)

## What went wrong

Read in linq2db 6.6.0 and Microsoft.Data.Sqlite 11.0.1, and shown by the tests.

1. SQLite has no type for a computed column. Where it is null, Microsoft.Data.Sqlite says that the column is a BLOB, and gives the type of the last value that it was asked for, or byte[] if there was none.
2. linq2db builds its reader from the first row. With a null there, the reader casts to byte[]. The first text then fails, linq2db logs "Mapper has switched to slow mode", and reads the row again with one `ColumnReader` for each column.
3. A `ColumnReader` keeps a reader for each type. If its first row is null, but the column had a text in the first row of the query, it gets "text, called BLOB". For that linq2db has a reader that casts to byte[] too, and keeps it as the one for texts.
4. From then on each text in that column throws the InvalidCastException. The reader belongs to the cached query, so that query fails until the project is closed, whatever the data is by then.

So it takes two computed columns A and B in one query, and rows in this order: (null, text), (text, null), (text, text). No threads are needed.

## Who can meet it

Everybody with a word that has no text, which is a component in one link and has a component in another. Links have two computed columns: the headwords of both ends. On develop a word counts as without a text as soon as it has none in the first vernacular writing system.

- Opening the list crashes at once (`AListWithAWordWithoutText_CanBeOpened`). After that so did, in the same project: each list in any order, a single word with links, and giving the word a text. Reopening the project helps only until the list is read again.
- Another project in the same process wasn't affected, with the same services.
- FwHeadless reads links with the same query. Same rows, same order, so each sync of such a project would fail. That is from reading, not tried.
- If only the slow mode comes, the data is right.

## Other columns with the same risk

Only a column that a query returns matters, not one in a filter or a sort. Stored columns have a type in the table, so they are safe.

| Column | On develop | Risk |
|---|---|---|
| Headwords of a component link | yes | crash |
| Headwords of a variant | no | crash |
| `ListActivityAuthors`: id and name of the author | yes | slow mode as soon as some commits have none. A crash needs an author with an id but no name |

Harmony has no linq2db query of its own, and EF Core isn't affected, because it reads by the type of the property. Queries for Postgres aren't either.

## The fix

For a computed column that is null, the type that the query asks for now decides how to read it. That is set once in linq2db's SQLite provider, so it covers all queries, also new ones. It covers string, int, long, bool, double, DateTime and DateTimeOffset, and Guid was right already. A computed column of another type, such as decimal, must be added to `ComputedColumnReaders` and to `EveryType_CanBeNullInAnyRow`. No SQL, stored data or model version changed.

It uses `LinqToDB.Internal`, which may change in a new version of linq2db. The tests would show it.

Time with 30,000 words and 10,000 links, median of 6 rounds each, in one process:

| | Before | After |
|---|---|---|
| Whole list | 1347 ms | 1231 ms |
| First 100 | 59 ms | 64 ms |
| Search, 100 hits | 167 ms | 146 ms |
| Search in glosses | 17 ms | 14 ms |

The differences are noise: other tests ran beside it.

## The slow mode is a failure again

Its known failures are gone from `SimulatorKnownFailures`, `FlexKnownFailures` and `ManyDevicesTests`. Green without them: the devices with seeds 1-20, and at chain step 260 with seeds 100-119, where 101 had it; the plan of a word without a lexeme form that is part of another; all RandomFlex and Twins plans of a normal run.

60 long random FieldWorks plans, seeds 200441-200500, are green too, with 200475 among them. It had the crash, but not every time. A run of the LcmCrdt tests for data, history, search and the MiniLcm API hit its time limit of 10 minutes without a failure, so CI has to confirm these.

## Two red tests of run 53214398747

Both were faults of the tests.

- **`DevicesWithTheSameCommits_AreEqual`** couldn't start on a machine without a cache: nobody had made the folder for `devices.txt`. Behind that was a second fault: `ChainRun.LastSavedState` threw when no state was saved yet (since `MaxBy` of an empty list of pairs throws). Both fixed. With an empty cache it now gets the project, makes its short chain, and runs its 20 plans, in 3 minutes.
- **`AReferenceThatLinksNothing_MayStayAsItWas`**: feeb68f5b gave an empty reference that only the sync made a name of its own, "(created, and empty)", so that the way back can list it by object. It is still reported as Damaged, and no list but `chain-back.tsv` allows it. The comparison is right, and the test had the old name. It now wants the new one. A reference that links something must still be "(created)", which is a new check.
