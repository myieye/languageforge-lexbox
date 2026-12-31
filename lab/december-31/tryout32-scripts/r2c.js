// B edits nyota's lexeme (FieldWorks renamed it), A deletes mto (FieldWorks edited it)
await find(B, "nyota");
await app(B, "lexemeForm", 0, "B");
await app(B, "lexemeForm", 1, "ب");
await B.keyboard.press("Tab");
await find(A, "mto");
await A.getByRole("button", { name: "More options" }).click();
await wait(400);
await shot(A, "more");
await A.getByRole("menuitem", { name: /Delete/ }).click();
await wait(500);
await A.getByRole("alertdialog")
  .or(A.getByRole("dialog"))
  .last()
  .getByRole("button", { name: /Delete/ })
  .last()
  .click();
await wait(800);
log(ex("A", "B", "A"));
await wait(1500);
await find(B, "mvua");
await shot(B, "mvuaB");
await find(A, "maji");
await wait(500);
await shot(A, "majiA");
log(await A.locator("[data-field-id=semanticDomains]").innerText());
