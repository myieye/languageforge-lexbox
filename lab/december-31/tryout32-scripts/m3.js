g.rec = async (p, ms) => {
  await dlg(p).getByRole("button", { name: "Start recording" }).click();
  await wait(ms);
  await dlg(p).getByRole("button", { name: /stop/i }).click();
  await wait(1200);
  await dlg(p).getByRole("button", { name: /^Save/ }).click();
  await wait(1500);
};
g.file = async (p, b, f) => {
  const [fc] = await Promise.all([p.waitForEvent("filechooser"), b.click()]);
  await fc.setFiles(S + "/T/media/" + f);
  await wait(1000);
};
await dlg(A).getByRole("button", { name: "Save audio" }).click();
await wait(1500);
log(await toasts(A));
await file(
  A,
  A.getByRole("button", { name: "Add picture" }).first(),
  "photo2.png",
);
await shot(A, "addpic");
await btns(dlg(A));
