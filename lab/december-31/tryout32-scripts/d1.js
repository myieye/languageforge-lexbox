g.t0 = () => performance.now();
const t = t0();
await open("D", 5973, "/");
await D.waitForTimeout(3000);
await shot(D, "home");
log(
  (await D.locator("body").innerText())
    .replace(/\s*\n+\s*/g, "|")
    .slice(0, 400),
);
const a = t0();
await D.goto("http://localhost:5973/fwdata/big30/browse");
await D.locator("[role=table] [role=row]").first().waitFor({ timeout: 110000 });
log(
  "first open of the FieldWorks project to first rows",
  Math.round(t0() - a),
  "ms",
);
await wait(1500);
await shot(D, "d1");
