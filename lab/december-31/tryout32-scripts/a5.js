for (const p of [A, B]) {
  await p
    .locator("[data-field-id=lexemeForm]")
    .first()
    .getByRole("button", { name: "Turn on audio" })
    .click();
  await wait(1000);
  log((await dlg(p).innerText()).replace(/\s*\n\s*/g, "|"));
  await shot(p, "to" + (p === A ? "A" : "B"));
  const r = dlg(p).getByRole("radio");
  if (await r.count()) await r.first().click();
  await dlg(p)
    .getByRole("button", { name: /^\W*Turn on audio/ })
    .last()
    .click();
  await wait(2000);
  await shot(p, "tp" + (p === A ? "A" : "B"));
  log(await toasts(p));
  log(
    (await p.getByRole("dialog").count())
      ? (await dlg(p).innerText()).replace(/\s*\n\s*/g, "|")
      : "",
  );
  if (
    (await p.getByRole("dialog").count()) &&
    (await dlg(p).getByRole("button", { name: "Start recording" }).count())
  )
    await rec(p, 700 + (p === A ? 0 : 500));
}
await find(B, "moto");
await btns(B.locator("[data-field-id=lexemeForm]").first());
await B.getByRole("button", { name: "Add audio (Word: Sen)" }).click();
await wait(700);
await rec(B, 900);
log(ex("A", "B", "A"));
