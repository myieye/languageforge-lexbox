await find(C, "mbuzi");
await wait(500);
await C.getByRole("button", { name: "More options" }).click();
await wait(400);
log(
  (await C.getByRole("menuitem").allInnerTexts()).join("|").replace(/\n/g, ""),
);
await C.getByRole("menuitem", { name: /Merge/ }).click();
await wait(900);
await C.keyboard.type("mto");
await wait(1300);
await shot(C, "g1");
await dlg(C).locator("[role=row]").first().click();
await wait(1200);
await shot(C, "g2");
log(
  (await C.locator("body").innerText())
    .replace(/\s*\n+\s*/g, " | ")
    .slice(-1500),
);
