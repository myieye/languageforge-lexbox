// live: A types slowly in the gloss of jicho while B's change of the same gloss, and of the word itself, arrives
await find(A, "jicho");
await find(B, "jicho");
await app(B, "gloss", 0, " B1");
await B.keyboard.press("Tab");
await wait(300);
log(ex("B"));
const l = inp(A, "gloss", 0);
await l.click();
await A.keyboard.press("ControlOrMeta+End");
await A.keyboard.type(" AAA", { delay: 80 });
log(ex("A"));
await A.keyboard.type("BBB", { delay: 80 });
await wait(1500);
log("A sees while typing", await l.inputValue());
await shot(A, "live1");
await A.keyboard.type("CCC", { delay: 80 });
await A.keyboard.press("Tab");
await wait(1200);
log("A after", await l.inputValue(), await toasts(A));
await shot(A, "live2");
log(ex("A", "B"));
await wait(1200);
log("B sees", await inp(B, "gloss", 0).inputValue());
// same in rich text, B's change arrives while A has unsaved text
const d = inp(A, "definition", 0);
await app(B, "definition", 0, " Bdef");
await B.keyboard.press("Tab");
await wait(300);
log(ex("B"));
await d.click();
await A.keyboard.press("ControlOrMeta+End");
await A.keyboard.type(" Adef", { delay: 60 });
log(ex("A"));
await wait(1500);
log("A def while", await d.innerText());
await A.keyboard.type("ZZ", { delay: 60 });
await A.keyboard.press("Tab");
await wait(1000);
log("A def after", await d.innerText(), await toasts(A));
log(ex("A", "B"));
await wait(1200);
log("B def", await inp(B, "definition", 0).innerText());
// B deletes the word while A types in it
await inp(A, "note", 0).click();
await A.keyboard.type("typing note", { delay: 40 });
await B.getByRole("button", { name: "More options" }).click();
await wait(400);
await B.getByText(/^Delete (Word|word)/)
  .last()
  .click();
await wait(600);
await shot(B, "bdel");
await B.getByRole("button", { name: /^\W*Delete/ })
  .last()
  .click();
await wait(800);
log(ex("B", "A"));
await wait(1500);
await shot(A, "live3");
await A.keyboard.type(" more", { delay: 40 });
await A.keyboard.press("Tab").catch(() => {});
await wait(1000);
await shot(A, "live4");
log(await toasts(A));
