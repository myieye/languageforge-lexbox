g.rowt = (p) =>
  p
    .locator("[role=table] [role=row]")
    .evaluateAll((l) => l.map((x) => x.innerText.replace(/\s+/g, " ").trim()));
g.till = async (p, f, max = 110000) => {
  const a = performance.now();
  while (performance.now() - a < max) {
    try {
      if (await f(await rowt(p))) return Math.round(performance.now() - a);
    } catch {}
    await wait(25);
  }
  return "TIMEOUT";
};
g.full = (l) => l.length > 4 && l.every((x) => x);
await D.goto("http://localhost:5973/fwdata/big30/browse");
log("cold open to words", await till(D, full));
await wait(1500);
await shot(D, "d2");
log((await rowt(D)).slice(0, 5));
log(
  await D.locator("input.real-input").first().getAttribute("placeholder"),
  (await D.locator("body").innerText()).match(/\d[\d,.]* (words|entries)/)?.[0],
);
await D.goto("about:blank");
await D.goto("http://localhost:5973/fwdata/big30/browse");
log("warm open", await till(D, full));
