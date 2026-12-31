const t = () => B.getByRole("textbox");
await t().nth(0).click();
await B.keyboard.type("paka");
await t().nth(1).click();
await B.keyboard.type("cat B");
await B.keyboard.press("Enter");
await wait(1500);
await shot(B, "aw1");
await B.getByRole("button", { name: "Record a word" }).click();
await wait(1500);
await shot(B, "aw2");
await btns(B);
await B.getByRole("button", { name: /stop/i })
  .first()
  .click()
  .catch((e) => log("nostop"));
await wait(1500);
await shot(B, "aw3");
await file(B, B.getByRole("button", { name: "Add a photo" }), "big.jpg");
await wait(1500);
await shot(B, "aw4");
await btns(B);
await find(A, "paka").catch(() => {});
