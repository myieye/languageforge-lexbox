g.opn = async (p, q) => {
  await g.find0(p, q).catch(async () => {
    await p.getByRole("button", { name: "Close", exact: true }).first().click();
    await wait(600);
    await g.find0(p, q);
  });
};
g.saved = async (p, t) => {
  const a = performance.now();
  while (performance.now() - a < 20000) {
    const r = await api(
      p === A ? 5970 : 5971,
      "Harmony",
      "lab",
      "entries/" + encodeURIComponent(t) + "?count=5",
    );
    if (JSON.stringify(r).includes(t)) return Math.round(performance.now() - a);
    await wait(50);
  }
  return "NO";
};
for (const [p, n] of [
  [A, "A"],
  [B, "B"],
]) {
  for (const q of ["gloss 10001", "gloss 10002", "gloss 10003"]) {
    await opn(p, q);
    await app(p, "gloss", n === "A" ? 0 : 1, " ed" + n + q.slice(-1));
    await app(p, "definition", n === "A" ? 0 : 1, " def" + n + q.slice(-1));
    await p.keyboard.press("Tab");
    log(n, q, "saved", await saved(p, "ed" + n + q.slice(-1)), await toasts(p));
  }
}
// both add a word, A deletes 10005, B edits it
await A.getByRole("button", { name: "New word" }).first().click();
await wait(800);
await dlg(A).locator("[data-field-id=lexemeForm] input").first().click();
await A.keyboard.type("كلمةا");
await dlg(A).locator("[data-field-id=gloss] input").first().click();
await A.keyboard.type("newA");
await wait(1200);
let a = performance.now();
await dlg(A)
  .getByRole("button", { name: /^\W*Add (word|entry)$/ })
  .last()
  .click();
await A.getByRole("dialog").first().waitFor({ state: "detached" });
log("add closes", Math.round(performance.now() - a));
await wait(1000);
await shot(A, "bn");
await opn(B, "gloss 10005");
await app(B, "gloss", 0, " edB5");
await B.keyboard.press("Tab");
a = performance.now();
log(ex("A", "B", "A"), "exchange", Math.round(performance.now() - a));
