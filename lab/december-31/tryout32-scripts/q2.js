await A.keyboard.press("Escape");
await wait(400);
g.addPos = async (p, w, name, std) => {
  await find(p, w);
  await sel(p, "partOfSpeechId").click();
  await wait(600);
  await p.getByText("Add or rename").click();
  await wait(1000);
  if (std)
    await dlg(p)
      .getByRole("button", { name: "Add " + name })
      .click();
  else {
    await dlg(p).getByRole("textbox").first().fill(name);
    await wait(500);
    await dlg(p)
      .getByRole("button", { name: /^\W*Add/ })
      .first()
      .click();
  }
  await wait(1200);
  if (await p.getByRole("dialog").count()) {
    await shot(p, "qq");
    log(
      name,
      (await dlg(p).innerText()).replace(/\s*\n\s*/g, "|").slice(0, 200),
    );
    await p.keyboard.press("Escape");
    await wait(500);
  }
  log(
    w,
    (
      await p.locator("[data-field-id=partOfSpeechId]").first().innerText()
    ).replace(/\n/g, "|"),
  );
};
await addPos(A, "maji", "Adjective", true);
await addPos(B, "moto", "Adjective", true);
await addPos(A, "mwana", "Ideophone");
await addPos(B, "nyama", "Ideophone");
log(ex("A", "B", "A"));
await wait(1000);
log(
  (await api(5970, "Harmony", "lab", "parts-of-speech")).map?.(
    (x) => x.name.en,
  ),
);
