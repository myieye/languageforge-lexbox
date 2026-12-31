g.opts = async (p, loc) => {
  await loc.click();
  await wait(500);
  return p.getByRole("option");
};
// 1 maji: both set part of speech, both add domains, both add examples
await find(A, "maji");
await find(B, "maji");
await wait(400);
const sel = (p, id, n = 0) =>
  p
    .locator(`[data-field-id="${id}"]`)
    .nth(n)
    .locator("button,[role=combobox]")
    .first();
let o = await opts(A, sel(A, "partOfSpeechId"));
log("posA", (await o.allInnerTexts()).join("|"));
await o.filter({ hasText: "Noun" }).first().click();
await wait(300);
o = await opts(B, sel(B, "partOfSpeechId"));
await shot(B, "posB");
await o.filter({ hasText: "Verb" }).first().click();
await wait(300);
o = await opts(A, sel(A, "semanticDomains"));
log(
  "dom",
  (await o.allInnerTexts()).slice(0, 12).join("|").replace(/\n/g, " "),
);
await o.nth(1).click();
await wait(200);
await shot(A, "domA");
await A.keyboard.press("Escape");
await wait(400);
o = await opts(B, sel(B, "semanticDomains"));
await o.nth(1).click();
await wait(200);
await o.nth(2).click();
await wait(200);
await shot(B, "domB");
await btns(B.getByRole("dialog").last());
