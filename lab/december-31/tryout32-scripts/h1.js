await find(A, "nyota");
await A.getByRole("button", { name: "Add audio (Word: Sen)" }).click();
await wait(700);
await rec(A, 900);
await file(
  A,
  A.getByRole("button", { name: "Add picture" }).first(),
  "photo3.png",
);
await dlg(A).getByRole("textbox").first().click();
await A.keyboard.type("star pic");
await dlg(A).getByRole("button", { name: "Add picture" }).last().click();
await wait(1500);
await find(A, "nyumba");
await A.getByRole("button", {
  name: "Audio options (Display as: Sen)",
}).click();
await wait(400);
await item(A, /Replace audio/);
await rec(A, 1200);
log(ex("A", "B"));
