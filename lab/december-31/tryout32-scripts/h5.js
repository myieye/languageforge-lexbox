await dlg(B).getByRole("button", { name: "Undo this change" }).last().click();
await wait(1500);
log(await toasts(B));
await A.getByText("Activity", { exact: true }).first().click();
await wait(2000);
await A.getByText("Removed picture").first().click();
await wait(1500);
await shot(A, "re2");
await btns(A);
const u = A.getByRole("button", {
  name: /^\W*(Restore|Undo this change)/,
}).last();
if (await u.count()) {
  await u.click();
  await wait(1200);
  await shot(A, "re3");
  const d = A.getByRole("dialog");
  if (await d.count()) {
    log((await d.last().innerText()).replace(/\s*\n\s*/g, "|"));
    await d
      .last()
      .getByRole("button", { name: /Undo|Restore/ })
      .last()
      .click();
    await wait(1500);
  }
  log(await toasts(A), A.url());
  await shot(A, "re4");
}
