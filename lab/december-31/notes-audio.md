# The cost of asking for missing files, and removing a recording

- **#415:** a project that ever deleted a file had all its words read in every sync: 1.8 to 2.0 s and 900 MB with 30,000 words. `LcmMediaService.FilesInUse` searches the stored JSON first: 0.12 s.
- **Links from FieldWorks have no id,** and reading it asserts. Serialize entries from FieldWorks with `AddExternalMiniLcmModifiers`. develop has no simulator, so changes to FwHeadless need a run of it on a combined branch before they are called done. Python 3.12 has to be `python3` in the PATH.
- **#251:** "Remove audio" asks first, like every other deletion. Undo was the UX review's choice and can still be added with the notices of the combined app.
- **Trap:** in a UI test, `popstate` closes an open question, so a test that opens another word that way shows nothing. Click the word with `dispatchEvent`.
- **#251's UI job needs more than its 30 minutes on a slow runner,** and "the app stops during the upload" fails there in WebKit.
