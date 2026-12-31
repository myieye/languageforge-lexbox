const d = dlg(A);
await d.getByRole("textbox").first().click();
await A.keyboard.type("kisu picha A");
await d.getByRole("textbox").nth(1).click();
await A.keyboard.type("صورة");
await d.getByRole("button", { name: "Add audio (Caption: Sen)" }).click();
await wait(800);
await rec(A, 900);
await shot(A, "cap");
await dlg(A).getByRole("button", { name: "Add picture" }).click();
await wait(1500);
log(await toasts(A));
await A.getByRole("button", { name: "Add audio (Sentence: Sen)" })
  .first()
  .click();
await wait(800);
await rec(A, 700);
// B offline
fs.writeFileSync(S + "/offline-B", "");
await find(B, "kisu");
await B.getByRole("button", { name: "Add audio (Word: Sen)" }).click();
await wait(800);
await shot(B, "recB");
await rec(B, 1300);
log("B", await toasts(B));
await file(
  B,
  B.getByRole("button", { name: "Add picture" }).first(),
  "b/photo2.png",
);
await shot(B, "addpicB");
await dlg(B).getByRole("textbox").first().click();
await B.keyboard.type("picha B");
await dlg(B).getByRole("button", { name: "Add picture" }).last().click();
await wait(1500);
log("B", await toasts(B));
await shot(B, "afterB");
