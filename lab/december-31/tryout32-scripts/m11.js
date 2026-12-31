await A.getByRole("button", { name: "Load all" }).click();
await wait(4000);
await shot(A, "mm2");
log(await toasts(A));
fs.writeFileSync(S + "/offline-B", "");
await B.goto("http://localhost:5971/project/lab/browse");
await wait(3000);
await B.getByRole("button", { name: /sidebar|menu/i })
  .first()
  .click();
await wait(700);
await B.getByText("Add words").last().click();
await wait(2500);
await shot(B, "aw");
await btns(B);
