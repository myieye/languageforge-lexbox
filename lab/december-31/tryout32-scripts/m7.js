g.item = async (p, t) => {
  const m = p.getByRole("menuitem", { name: t });
  if (await m.count()) await m.first().click();
  else await dlg(p).getByRole("button", { name: t }).first().click();
  await wait(700);
};
g.ok = async (p, t) => {
  const x = p.getByRole("alertdialog").or(p.getByRole("dialog")).last();
  log("ask", (await x.innerText()).replace(/\s*\n\s*/g, " | ").slice(0, 200));
  await x.getByRole("button", { name: t }).last().click();
  await wait(900);
};
fs.writeFileSync(S + "/offline-B", "");
// a: A replaces picture 1, B changes its caption
await act(A, 0);
await item(A, /Edit/);
await file(
  A,
  dlg(A).getByRole("button", { name: "Replace picture" }),
  "big.jpg",
);
await shot(A, "repl");
await btns(dlg(A));
await dlg(A)
  .getByRole("button", { name: /^\W*(Save|Update|Submit|Done)/ })
  .last()
  .click();
await wait(2500);
await act(B, 0);
await item(B, /Edit/);
await shot(B, "editB");
await btns(dlg(B));
await dlg(B).getByRole("textbox").first().click();
await B.keyboard.press("End");
await B.keyboard.type(" +B");
await dlg(B)
  .getByRole("button", { name: /^\W*(Save|Update|Submit|Done)/ })
  .last()
  .click();
await wait(1000);
// b: B deletes picture 2, A edits its caption
await act(B, 1);
await item(B, /Delete/);
await ok(B, /Delete/);
await act(A, 1);
await item(A, /Edit/);
await dlg(A).getByRole("textbox").first().click();
await A.keyboard.press("End");
await A.keyboard.type(" +A");
await dlg(A)
  .getByRole("button", { name: /^\W*(Save|Update|Submit|Done)/ })
  .last()
  .click();
await wait(1000);
// c: A removes the word's recording, B records again
await A.getByRole("button", { name: "Audio options (Word: Sen)" }).click();
await wait(500);
await item(A, /Remove audio/);
await wait(500);
log(await A.getByRole("alertdialog").or(A.getByRole("dialog")).allInnerTexts());
await shot(A, "rmaud");
