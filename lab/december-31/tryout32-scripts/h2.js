log(ex("A", "B"));
await find(A, "nyota");
await A.getByRole("button", { name: "More options" }).click();
await wait(400);
await A.getByRole("menuitem", { name: /Delete/ }).click();
await wait(500);
await ok(A, /Delete/);
log(ex("A", "B"));
