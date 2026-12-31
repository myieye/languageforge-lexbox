await btns(B.getByRole("dialog").last());
await B.getByRole("dialog")
  .last()
  .getByRole("button", { name: /^\s*Delete/ })
  .last()
  .click();
await wait(700);
log(
  (
    await B.getByRole("dialog")
      .or(B.getByRole("alertdialog"))
      .last()
      .innerText()
  ).slice(0, 300),
);
await shot(B, "bdel");
await B.getByRole("dialog")
  .or(B.getByRole("alertdialog"))
  .last()
  .getByRole("button", { name: /^\W*Delete/ })
  .last()
  .click();
await wait(800);
await inp(A, "note", 0).click();
await A.keyboard.press("ControlOrMeta+End");
await A.keyboard.type(" again", { delay: 30 });
log(ex("B", "A"));
await wait(1500);
await shot(A, "live3");
await A.keyboard.type(" more", { delay: 40 });
await A.keyboard.press("Tab").catch(() => {});
await wait(1000);
await shot(A, "live4");
log(await toasts(A));
