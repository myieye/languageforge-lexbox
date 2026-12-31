const cnt = async () =>
  (await D.locator("body").innerText()).match(/[\d,]+ words?\b/g);
await D.getByText("Words missing...").click();
await wait(700);
log(
  (
    await D.getByRole("option")
      .or(D.getByRole("menuitemcheckbox"))
      .allInnerTexts()
  )
    .join("|")
    .replace(/\n/g, " "),
);
const a = performance.now();
await D.getByRole("option")
  .or(D.getByRole("menuitemcheckbox"))
  .filter({ hasText: /part of speech/i })
  .first()
  .click();
log(
  "missing pos",
  await till(
    D,
    (l) =>
      full(l) &&
      l
        .slice(0, 3)
        .every((x) => !/Noun|Verb|Adverb|Pro-form|Kin|Place/.test(x)),
    30000,
  ),
  await cnt(),
);
await D.keyboard.press("Escape");
await wait(500);
await D.keyboard.press("Escape");
await wait(1000);
await shot(D, "d6");
await D.getByRole("button", { name: "Toggle filters" }).click();
await wait(600);
await D.getByText("Reset").click();
await wait(400);
await D.getByText("Also search definitions, examples and notes").click();
await D.keyboard.press("Escape");
await wait(400);
await srch(D, "Paragraph 12 of 57", (x) => /gloss 57\b/.test(x));
log(await cnt());
await shot(D, "d7");
