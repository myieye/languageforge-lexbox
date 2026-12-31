await dlg(A).getByRole("button", { name: "Start recording" }).click();
await wait(1800);
await shot(A, "rec2");
await btns(dlg(A));
await dlg(A).getByRole("button", { name: /stop/i }).click();
await wait(1500);
await shot(A, "rec3");
await btns(dlg(A));
log((await dlg(A).innerText()).slice(0, 400));
