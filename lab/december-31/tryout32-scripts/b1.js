await open("A", 5970, "/project/lab/browse");
log("CRDT cold open", await till(A, full));
await wait(1000);
await A.reload();
log("warm open", await till(A, full));
await open("B", 5971, "/project/lab/browse", { phone: true });
log("phone cold open", await till(B, full));
await srch(A, "gloss 29999", (x) => x.includes("gloss 29999"));
await srch(A, "nya", (x) => /nya/.test(x));
await srch(A, "ب", (x) => /ب/.test(x));
await srch(A, "glose 777", (x) => /777/.test(x));
await A.locator("input.real-input").first().fill("");
await wait(2000);
g.jump = (p, q) =>
  p.evaluate((q) => {
    const e = [...document.querySelectorAll("*")].filter(
      (e) =>
        e.scrollHeight > e.clientHeight + 5000 &&
        getComputedStyle(e).overflowY !== "visible",
    )[0];
    e.scrollTop = e.scrollHeight * q;
  }, q);
for (const q of [0.5, 1, 0.25]) {
  await jump(A, q);
  await wait(60);
  log("jump", q, await till(A, full), (await rowt(A)).slice(0, 1));
}
for (const q of [0.5, 1]) {
  await jump(B, q);
  await wait(60);
  log("phone jump", q, await till(B, full), (await rowt(B)).slice(0, 1));
}
