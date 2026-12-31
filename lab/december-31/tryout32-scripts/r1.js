// kisu
await find(A, "kisu");
await find(B, "kisu");
await Promise.all([
  (async () => {
    await put(A, inp(A, "gloss", 0), "knife A");
    await app(A, "definition", 0, " A-def");
    await app(A, "lexemeForm", 1, "أ");
  })(),
  (async () => {
    await app(B, "gloss", 1, " B-fr");
    await put(B, inp(B, "note", 0), "B note");
    await app(B, "definition", 1, "B définition");
  })(),
]);
// B adds a meaning; A adds an example
await B.getByRole("button", { name: "Add meaning" }).last().click();
await wait(700);
await dlg(B).locator("[data-field-id=gloss] input").first().click();
await B.keyboard.type("blade B");
await dlg(B)
  .getByRole("button", { name: /Add meaning/ })
  .last()
  .click();
await A.getByRole("button", { name: "Add example" }).first().click();
await wait(700);
await dlg(A)
  .locator("[data-field-id=sentence] [contenteditable=true]")
  .first()
  .click();
await A.keyboard.type("kisu mfano A");
await dlg(A)
  .getByRole("button", { name: /Add example/ })
  .last()
  .click();
await wait(1500);
await find(A, "jiwe");
await find(B, "jiwe");
await put(A, inp(A, "gloss", 0), "stone A");
await app(A, "definition", 0, " from A");
await wait(300);
await put(B, inp(B, "gloss", 0), "stone B");
await app(B, "definition", 0, " from B");
await app(A, "note", 0, "A first ");
await app(B, "note", 0, "B later ");
await A.keyboard.press("Tab");
await B.keyboard.press("Tab");
await wait(800);
log(await toasts(A), await toasts(B));
log(ex("A", "B", "A"));
await wait(2500);
await shot(A, "r1a");
await shot(B, "r1b");
