await A.getByRole("button", { name: "Load picture" }).first().click();
await wait(1500);
await shot(A, "notup");
log(
  "A load",
  await toasts(A),
  await A.locator("[data-field-id=pictures]").first().innerText(),
);
await A.getByRole("button", { name: "Play audio (Word: Sen)" }).click();
await wait(1500);
log("A play", await toasts(A));
fs.rmSync(S + "/offline-B");
log(ex("B", "A"));
await wait(1500);
await shot(A, "uploaded");
log(await A.locator("[data-field-id=pictures]").first().innerText());
await btns(A.locator("[data-field-id=pictures]").first());
