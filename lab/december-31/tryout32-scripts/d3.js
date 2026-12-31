g.srch = async (p, q, ok) => {
  const f = p.locator("input.real-input").first();
  await f.fill("");
  await wait(1500);
  await f.click();
  const a = performance.now();
  await p.keyboard.type(q, { delay: 60 });
  const ty = performance.now() - a;
  const r = await till(
    p,
    (l) => l.length > 0 && l.every((x) => x) && l.slice(0, 3).some(ok),
    40000,
  );
  log(
    "search",
    q,
    "typed",
    Math.round(ty),
    "then",
    r,
    (await rowt(p)).slice(0, 3),
  );
};
g.D_ = D;
await srch(D, "gloss 29999", (x) => x.includes("gloss 29999"));
await srch(D, "gloss 12", (x) => x.includes("gloss 12"));
await srch(D, "glose 777", (x) => /777/.test(x));
await srch(D, "nya", (x) => /nya/.test(x));
await srch(D, "ب", (x) => /ب/.test(x));
await srch(D, "zzzz", (x) => /No words|Add to/i.test(x)).catch(() => {});
await shot(D, "d3");
await D.locator("input.real-input").first().fill("");
await wait(2500);
// scroll by wheel and by drag to the end
const box = await D.locator("[role=table]").first().boundingBox();
await D.mouse.move(box.x + 100, box.y + 300);
let a = performance.now();
for (let i = 0; i < 60; i++) {
  await D.mouse.wheel(0, 3000);
}
await wait(50);
log("wheel 180000px then", await till(D, full), (await rowt(D)).slice(0, 2));
const ends = await D.evaluate(() => {
  const l = [...document.querySelectorAll("*")].filter(
    (e) =>
      e.scrollHeight > e.clientHeight + 5000 &&
      getComputedStyle(e).overflowY !== "visible",
  );
  const e = l[0];
  e.scrollTop = e.scrollHeight;
  return [l.length, e.scrollHeight];
});
await wait(60);
log("jump to the end", ends, await till(D, full), (await rowt(D)).slice(-2));
await shot(D, "d4");
await D.evaluate(() => {
  const e = [...document.querySelectorAll("*")].filter(
    (e) =>
      e.scrollHeight > e.clientHeight + 5000 &&
      getComputedStyle(e).overflowY !== "visible",
  )[0];
  e.scrollTop = e.scrollHeight / 2;
});
await wait(60);
log("jump to the middle", await till(D, full), (await rowt(D)).slice(0, 2));
await D.getByRole("button", { name: "Toggle filters" }).click();
await wait(800);
await shot(D, "d5");
