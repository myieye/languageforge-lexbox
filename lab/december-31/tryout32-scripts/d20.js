// the FieldWorks user deletes the only picture that uses a file, and the file; meanwhile somebody adds the same photo to another word
fs.writeFileSync(S + "/offline-B", "");
await find(B, "kisu");
await file(
  B,
  B.getByRole("button", { name: "Add picture" }).first(),
  "photo2.png",
);
await dlg(B).getByRole("textbox").first().click();
await B.keyboard.type("again");
await dlg(B).getByRole("button", { name: "Add picture" }).last().click();
await wait(1500);
await shot(B, "d20");
log(await toasts(B));
