# Can a dictionary that was started in FW Lite get a FieldWorks project later?

An experiment, not meant to be merged. It uses real liblcm, two real CRDT databases and the real sync code.

```bash
dotnet test backend/FwLite/FwLiteProjectSync.Tests --filter "FullyQualifiedName~StartedInFwLiteExperiment"
```

FwHeadless refuses this case today: `SetupCrdtProject` in `SyncHostedService.cs` throws, so every sync fails but nothing is
lost. The test shows what would happen without that check. It creates a dictionary from the template with one word
("liteword"), and a FieldWorks project with another ("fwword"), and then syncs three times.

| How the server starts | After the 2nd sync |
| --- | --- |
| Import FieldWorks into an empty database, then fetch the FW Lite words | Both words on both sides. No duplicate parts of speech, domains, types, publications or writing systems |
| Fetch the FW Lite words first, then import | **Every word from FW Lite is deleted, on the devices too.** The snapshot has them and FieldWorks doesn't, so they look deleted in FieldWorks |
| The first way, but the FieldWorks project is in another language | The two dictionaries are mixed for good, without a question |

So it can work, but only in the first order, and something must check that it is the right FieldWorks project.
The tests assert these results as they are, also the bad ones.

## Before the check in FwHeadless is lifted

- Decide where a FieldWorks project comes from: made by Lexbox from the template (nobody can send a wrong one), or sent by people.
- Test the same table in the order of `SyncWorker`, and a stop between the import and the snapshot.
- Test two people sending at once, a wrong project, pictures and recordings, a project code that is taken, and an upload that is cut off.
