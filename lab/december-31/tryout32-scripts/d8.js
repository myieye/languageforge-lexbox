await open("D", 5973, "/fwdata/big30/browse");
await till(D, full);
for (const [n, re] of [
  ["Dashboard", /30,00\d|%/],
  ["Possible duplicates", /Compare|Merge|pair|No possible|same/i],
  ["Tasks", /words|left|start/i],
]) {
  const a = performance.now();
  await D.getByText(n, { exact: true }).first().click();
  let r = "TIMEOUT";
  while (performance.now() - a < 40000) {
    const t = await D.locator("body").innerText();
    if (re.test(t.slice(t.indexOf("Made with")))) {
      r = Math.round(performance.now() - a);
      break;
    }
    await wait(100);
  }
  await wait(1500);
  await shot(D, "pg_" + n.slice(0, 4));
  log(n, r);
}
