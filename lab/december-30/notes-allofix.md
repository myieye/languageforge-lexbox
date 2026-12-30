# allofix
- Error toast (stays until closed, stack trace up to 30vh) lay over dialog buttons bottom right. Not WebKit only: Chromium clicked while it slid in; with 0.9 s wait it fails the same. New Word on develop too.
- Fix (bfffbd5e2, #329): NotificationOutlet position top-left while getOpenDialogCount(); phones offset 4rem. Test notifications-over-dialogs.test.ts.
- ResizeObserver notice: twice at page load in Chromium too, with and without allomorphs, then stops; Playwright reports it only in WebKit. Filtered as in 4 other tests; test counts requests now (90e5503f1, #328).
- add-object-dialog:27: no toast; its neighbour took 28 s, passed on retry: slow WebKit.
