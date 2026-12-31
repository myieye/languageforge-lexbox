await open("C", 5972, "/fwdata/kamusi/browse", { phone: true });
await wait(7000);
const f = C.locator("input.real-input").first();
await f.fill("mbuzix");
await wait(1500);
await shot(C, "p1");
log(
  "search allomorph",
  (await C.locator("[role=table]").innerText()).slice(0, 200),
);
await find(C, "mbuzi");
await shot(C, "p2");
await C.getByRole("button", { name: "View options" }).last().click();
await wait(600);
await C.getByText("FieldWorks Classic").last().click();
await wait(500);
await C.keyboard.press("Escape");
await wait(700);
await al().scrollIntoViewIfNeeded();
await wait(400);
await shot(C, "p3");
log(await list());
await al()
  .getByRole("button", { name: /Add allomorph/ })
  .click();
await wait(800);
await shot(C, "p4");
await dlg(C).getByRole("textbox").first().click();
await C.keyboard.type("mbuziphone");
await dlg(C).getByRole("button", { name: "Add allomorph" }).last().click();
await wait(1000);
log(await list());
await al().scrollIntoViewIfNeeded();
await shot(C, "p5");
// morph type of a word with allomorphs
await C.locator("[data-field-id=morphType]")
  .first()
  .locator("button")
  .last()
  .click();
await wait(600);
await shot(C, "p6");
log(
  (await C.getByRole("option").allInnerTexts()).join("|").replace(/\n/g, " "),
);
