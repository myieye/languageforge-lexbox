await find(B, "mti");
await edcap(B, 0, " Bcap");
await find(B, "mbuzi");
await act(B, 0);
await item(B, /Delete/);
await ok(B, /Delete/);
await find(A, "mti");
await act(A, 1);
await item(A, /Edit/);
await file(
  A,
  dlg(A).getByRole("button", { name: "Replace picture" }),
  "b/photo2.png",
);
await dlg(A).getByRole("button", { name: "Save" }).last().click();
await wait(1500);
await find(B, "moto");
await B.getByRole("button", { name: "Audio options (Word: Sen)" }).click();
await wait(500);
await item(B, /Replace audio/);
await rec(B, 600);
await find(A, "kisu");
await file(
  A,
  A.getByRole("button", { name: "Add picture" }).first(),
  "photo.png",
);
await dlg(A).getByRole("textbox").first().click();
await A.keyboard.type("photo from A");
await dlg(A).getByRole("button", { name: "Add picture" }).last().click();
await wait(1500);
log(ex("A", "B"));
