await B.getByRole("button", { name: "Undo this change" }).click();
await wait(1200);
await shot(B, "un1");
log(
  await B.getByRole("dialog")
    .or(B.getByRole("alertdialog"))
    .last()
    .innerText()
    .catch(() => ""),
  await toasts(B),
);
await A.getByRole("button", { name: "Restore" }).first().click();
await wait(1500);
await shot(A, "re1");
log(
  await toasts(A),
  await A.getByRole("alertdialog").or(A.getByRole("dialog")).allInnerTexts(),
);
await A.getByText("Removed picture").first().click();
await wait(1500);
await shot(A, "re2");
await btns(A.locator("main").last().or(A.locator("body")).last());
