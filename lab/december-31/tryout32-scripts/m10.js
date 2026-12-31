await A.getByText("Media manager").first().click();
await wait(2500);
await shot(A, "mm");
log(
  (await A.locator("main,body").last().innerText())
    .replace(/\s*\n+\s*/g, " | ")
    .slice(300, 1800),
);
