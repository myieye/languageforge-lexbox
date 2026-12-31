await A.setViewportSize({ width: 1280, height: 1400 });
await A.getByRole("button", { name: "Load picture" }).first().click();
await wait(2500);
await shot(A, "pic1");
await A.getByRole("button", { name: "Play audio (Display as: Sen)" }).click();
await wait(1500);
log("play", await toasts(A));
// A: record on the word "kisu"
await find(A, "kisu");
await A.getByRole("button", { name: "Add audio (Word: Sen)" }).click();
await wait(1000);
await shot(A, "rec1");
await btns(dlg(A));
log((await dlg(A).innerText()).slice(0, 500));
