const F = S + "/D/fw/big30/big30.fwdata";
const mt = () => fs.statSync(F).mtimeMs;
const f = D.locator("input.real-input").first();
g.full = (l) => l.length > 2 && l.every((x) => x);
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
await f.fill("");
await wait(2000);
await oneEdit("gloss 20007", " EDITa7");
await oneEdit("gloss 20008", " EDITa8");
