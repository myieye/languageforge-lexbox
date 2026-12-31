const a = performance.now();
await D.getByText("Possible duplicates", { exact: true }).first().click();
await wait(300);
while (
  performance.now() - a < 100000 &&
  (await D.getByText("Comparing all words").count())
)
  await wait(200);
log("duplicates ready", Math.round(performance.now() - a));
await shot(D, "dup1");
log(
  (await D.locator("body").innerText())
    .replace(/\s*\n\s*/g, "|")
    .slice(330, 900),
);
