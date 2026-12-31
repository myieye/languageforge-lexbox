await C.getByRole("option", { name: /^phrase/ }).click();
await wait(1000);
log(
  "type",
  (await C.locator("[data-field-id=morphType]").first().innerText()).replace(
    /\n/g,
    "|",
  ),
);
await open("C", 5972, "/fwdata/kamusi/browse");
await wait(6000);
await C.setViewportSize({ width: 1280, height: 1500 });
await C.getByRole("button", { name: "View options" }).last().click();
await wait(500);
await C.getByText("FieldWorks Classic").last().click();
await C.keyboard.press("Escape");
await wait(500);
await C.getByRole("button", { name: "New entry" }).first().click();
await wait(1000);
let d = dlg(C);
await d.locator("[data-field-id=lexemeForm] input").first().click();
await C.keyboard.type("-ini");
await wait(700);
await shot(C, "s1");
await d.locator("[data-field-id=gloss] input").first().click();
await C.keyboard.type("LOC");
log((await d.innerText()).replace(/\s*\n\s*/g, "|").slice(0, 500));
await d.getByRole("button", { name: "Add entry", exact: true }).last().click();
await wait(2000);
await shot(C, "s2");
log(
  await C.locator("[data-field-id]").evaluateAll((l) =>
    l
      .slice(0, 4)
      .map(
        (e) =>
          e.dataset.fieldId +
          ":" +
          [...e.querySelectorAll("input,button")]
            .map((x) => x.value || x.innerText)
            .join("/"),
      ),
  ),
);
await add(["ni"]);
await add(["-ani"]);
await C.keyboard.press("Escape");
await add(["ani-"]);
await C.keyboard.press("Escape");
await wait(400);
