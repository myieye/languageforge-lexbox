const F = S + "/D/fw/big30/big30.fwdata";
const mt = () => fs.statSync(F).mtimeMs;
await D.goto("http://localhost:5973/fwdata/big30/browse");
await till(D, full);
const f = D.locator("input.real-input").first();
g.oneEdit = async (q, t) => {
  await f.fill(q);
  await till(D, (l) => l.length > 0 && l[0].includes(q), 20000);
  let a = performance.now();
  await D.locator("[role=table] [role=row]").first().click();
  await D.locator("[data-field-id=gloss]").first().waitFor();
  const op = Math.round(performance.now() - a);
  const m0 = mt();
  await app(D, "gloss", 0, t);
  a = performance.now();
  await D.keyboard.press("Tab");
  let w = 0;
  for (; performance.now() - a < 30000;) {
    if (mt() !== m0 && fs.readFileSync(F, "utf8").includes(t.trim())) {
      w = Math.round(performance.now() - a);
      break;
    }
    await wait(100);
  }
  log(q, "word opens", op, "saved in file after", w, await toasts(D));
};
await oneEdit("gloss 20001", " EDITa1");
await oneEdit("gloss 20002", " EDITa2");
let a = performance.now();
// quick browsing by the arrow through 8 words with an edit in each
await f.fill("gloss 2100");
await wait(2500);
await D.locator("[role=table] [role=row]").first().click();
await wait(500);
for (let i = 0; i < 8; i++) {
  const l = inp(D, "gloss", 0);
  await l.click();
  await D.keyboard.press("End");
  await D.keyboard.type(" QUICK" + i);
  await D.getByRole("button", { name: "Next word" }).click();
  await wait(150);
}
await wait(6000);
const x = fs.readFileSync(F, "utf8");
log(
  "quick edits in the file",
  [0, 1, 2, 3, 4, 5, 6, 7].map((i) => x.includes("QUICK" + i)),
  await toasts(D),
);
// new word
await D.getByRole("button", { name: "New word" }).first().click();
await wait(800);
await dlg(D).locator("[data-field-id=lexemeForm] input").first().click();
a = performance.now();
await D.keyboard.type("جديدكلمة");
await dlg(D).locator("[data-field-id=gloss] input").first().click();
await D.keyboard.type("NEWW");
await wait(1500);
await shot(D, "n1");
a = performance.now();
await dlg(D)
  .getByRole("button", { name: /^\W*Add (word|entry)$/ })
  .last()
  .click();
await D.getByRole("dialog")
  .first()
  .waitFor({ state: "detached", timeout: 30000 });
log("new word closes", Math.round(performance.now() - a));
await wait(4000);
log("in file", fs.readFileSync(F, "utf8").includes("NEWW"));
await shot(D, "n2");
