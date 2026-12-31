await B.getByRole("button", { name: "Audio options (Word: Sen)" }).click();
await wait(500);
await item(B, /Replace audio/);
await shot(B, "replaud");
await btns(dlg(B));
if (
  await dlg(B)
    .getByRole("button", { name: /Discard/ })
    .count()
)
  log("has discard");
await rec(B, 2100);
log(await toasts(B));
fs.rmSync(S + "/offline-B");
log(ex("A", "B", "A"));
await wait(2000);
await shot(A, "m8A");
await shot(B, "m8B");
log(
  (await A.locator("[data-field-id=pictures]").first().innerText()).replace(
    /\n/g,
    "|",
  ),
  (await B.locator("[data-field-id=pictures]").first().innerText()).replace(
    /\n/g,
    "|",
  ),
);
await A.getByRole("button", { name: "Play audio (Word: Sen)" }).click();
await wait(1500);
log("A play", await toasts(A));
for (const n of ["Load picture"])
  if (await B.getByRole("button", { name: n }).count())
    await B.getByRole("button", { name: n }).first().click();
await wait(1800);
await shot(B, "m8B");
