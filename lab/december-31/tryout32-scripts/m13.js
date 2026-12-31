await B.getByRole("button", { name: "This word is done" })
  .click()
  .catch((e) => log("done?"));
await wait(500);
// a word with only a recording, only a photo, then text later
await B.getByRole("button", { name: "Record a word" }).click();
await wait(1000);
await B.getByRole("button", { name: /stop/i }).first().click();
await wait(1500);
await B.getByRole("button", { name: "This word is done" })
  .click()
  .catch((e) => log("done?"));
await wait(500);
await file(B, B.getByRole("button", { name: "Add a photo" }), "photo3.png");
await wait(1500);
await shot(B, "aw5");
await B.getByRole("textbox").first().click();
await B.keyboard.type("half typed");
await A.goto("http://localhost:5970/project/lab/browse");
await wait(3000);
await A.getByRole("button", { name: "New word" }).first().click();
await wait(1000);
const d = dlg(A);
await d.locator("[data-field-id=lexemeForm] input").first().click();
await A.keyboard.type("paka");
await d.locator("[data-field-id=gloss] input").first().click();
await A.keyboard.type("cat A");
await shot(A, "nw");
await btns(d);
await d.getByRole("button", { name: "Add audio (Word: Sen)" }).click();
await wait(700);
await rec(A, 800);
await shot(A, "nw2");
await dlg(A)
  .getByRole("button", { name: /^\W*(Create|Add) (word|entry)/ })
  .last()
  .click();
await wait(1500);
await file(
  A,
  A.getByRole("button", { name: "Add picture" }).first(),
  "photo2.png",
);
await dlg(A).getByRole("button", { name: "Add picture" }).last().click();
await wait(1500);
