g.act = async (p, n) => {
  await p
    .locator("[data-field-id=pictures]")
    .first()
    .getByRole("button", { name: "Picture actions" })
    .nth(n)
    .click();
  await wait(600);
};
await act(A, 0);
log((await A.getByRole("menuitem").allInnerTexts()).join("|"));
await shot(A, "pacts");
await A.keyboard.press("Escape");
await wait(300);
await act(B, 0);
await shot(B, "pactsB");
log(
  await dlg(B)
    .innerText()
    .catch(() => ""),
  (await B.getByRole("menuitem").allInnerTexts()).join("|"),
);
await B.keyboard.press("Escape");
await A.getByRole("button", { name: "Audio options (Word: Sen)" }).click();
await wait(500);
log((await A.getByRole("menuitem").allInnerTexts()).join("|"));
await shot(A, "aacts");
await A.keyboard.press("Escape");
