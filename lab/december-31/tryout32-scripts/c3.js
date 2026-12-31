g.al = () => C.locator("[data-field-id=allomorphs]");
g.list = async () => (await al().innerText()).replace(/\s*\n\s*/g, " ; ");
g.add = async (vals, go = true) => {
  if (!(await C.getByRole("dialog").count()))
    await al()
      .getByRole("button", { name: /Add allomorph/ })
      .click();
  await wait(600);
  const d = dlg(C);
  for (let i = 0; i < vals.length; i++)
    if (vals[i] !== null) {
      await d.getByRole("textbox").nth(i).fill("");
      await d.getByRole("textbox").nth(i).click();
      await C.keyboard.type(vals[i]);
    }
  if (go) {
    await d.getByRole("button", { name: "Add allomorph" }).last().click();
    await wait(1000);
  }
  const o = await C.getByRole("dialog").count();
  log(
    vals,
    "->",
    o
      ? "DIALOG " + (await dlg(C).innerText()).replace(/\s*\n\s*/g, " ; ")
      : await list(),
    await toasts(C),
  );
};
await add(["mbuzix", "عنز"]);
await add([""]);
await C.keyboard.press("Escape");
await wait(500);
await add([null, "عنزات"]);
await C.keyboard.press("Escape");
await wait(400);
await add(["mbuzi0"]);
await shot(C, "dup");
await C.keyboard.press("Escape");
await wait(500);
await add(["mbuzi"]);
await C.keyboard.press("Escape");
await wait(500);
await add(["  mbuzi  y "]);
await C.keyboard.press("Escape");
await wait(500);
await add(["-mbuzis"]);
await C.keyboard.press("Escape");
await wait(500);
await add(["half"], false);
await C.keyboard.press("Escape");
await wait(700);
log(
  "after esc",
  await C.getByRole("dialog").or(C.getByRole("alertdialog")).allInnerTexts(),
);
await shot(C, "esc");
