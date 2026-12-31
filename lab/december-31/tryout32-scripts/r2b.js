g.sel = (p, id, n = 0) =>
  p
    .locator(`[data-field-id="${id}"]`)
    .nth(n)
    .locator("button,[role=combobox]")
    .first();
g.dom = async (p, names) => {
  if (
    !(await p
      .getByPlaceholder(/Filter/)
      .last()
      .isVisible()) ||
    p === B
  )
    await sel(p, "semanticDomains")
      .click()
      .catch(() => {});
  await wait(600);
  for (const n of names) {
    await p.getByText(n, { exact: true }).last().click();
    await wait(250);
  }
  await shot(p, "dom");
  await p.keyboard.press("Escape");
  await wait(400);
};
await dom(A, ["1 Universe, creation", "4.1 Relationships"]);
await dom(B, ["2 Person", "4 Social behavior"]);
log(
  await A.locator("[data-field-id=semanticDomains]").innerText(),
  await B.locator("[data-field-id=semanticDomains]").innerText(),
);
// both add examples to maji
g.addEx = async (p, t, tr) => {
  await p.getByRole("button", { name: "Add example" }).first().click();
  await wait(700);
  await dlg(p)
    .locator("[data-field-id=sentence] [contenteditable=true]")
    .first()
    .click();
  await p.keyboard.type(t);
  if (tr) {
    await dlg(p)
      .locator("[data-field-id=translations] [contenteditable=true]")
      .first()
      .click();
    await p.keyboard.type(tr);
  }
  await dlg(p)
    .getByRole("button", { name: /Add example/ })
    .last()
    .click();
  await wait(700);
};
await addEx(A, "maji A ya moto", "hot water A");
await addEx(B, "maji B baridi", "cold water B");
await put(A, inp(A, "reference", 1), "A 1:1");
await app(B, "custom-6eea91c0-3041-5ffa-8b62-0e6415ed056d", 1, "B checked");
// mvua: A deletes the meaning, B edits it and adds an example to it
await find(A, "mvua");
await find(B, "mvua");
await A.getByRole("button", { name: "Delete Meaning 1" }).click();
await wait(500);
await shot(A, "delA");
await A.getByRole("alertdialog")
  .or(A.getByRole("dialog"))
  .last()
  .getByRole("button", { name: /Delete/ })
  .last()
  .click();
await wait(500);
await app(B, "gloss", 0, " B-edit");
await addEx(B, "mvua B kubwa");
// mti: A renames, B citation, note
await find(A, "mti");
await find(B, "mti");
await app(A, "lexemeForm", 0, "A");
await app(B, "citationForm", 0, "mtiB");
await app(B, "gloss", 1, " B");
await B.keyboard.press("Tab");
await A.keyboard.press("Tab");
await wait(500);
log(await toasts(A), await toasts(B));
