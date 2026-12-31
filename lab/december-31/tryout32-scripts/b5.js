g.x = 1;
await wait(1000);
await opn(A, "gloss 10002");
const l = inp(A, "gloss", 0);
await l.click();
await A.keyboard.press("End");
const pr = new Promise((r) => {
  const t = performance.now();
  const c = require_spawn();
  c.on("exit", () => r(Math.round(performance.now() - t)));
});
let longest = 0,
  last = performance.now();
for (let i = 0; i < 60; i++) {
  await A.keyboard.type("k");
  const n = performance.now();
  longest = Math.max(longest, n - last);
  last = n;
  await wait(150);
}
await A.keyboard.press("Tab");
log("sync of 3000 took", await pr, "longest key", Math.round(longest));
await wait(1500);
log(await inp(A, "gloss", 0).inputValue());
await opn(A, "فندالحج");
log(await inp(A, "note", 0).innerText());
