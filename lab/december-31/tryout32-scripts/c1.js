await open("C", 5972, "/fwdata/kamusi/browse");
await wait(9000);
await C.setViewportSize({ width: 1280, height: 1500 });
await find(C, "nyumba");
await wait(800);
await shot(C, "c1");
log(
  await C.locator("[data-field-id]").evaluateAll((l) =>
    l
      .map(
        (e) =>
          e.dataset.fieldId +
          ":" +
          [...e.querySelectorAll("input,[contenteditable=true]")]
            .map((x) => x.value ?? x.innerText)
            .join("/"),
      )
      .slice(0, 20),
  ),
);
await btns(C);
