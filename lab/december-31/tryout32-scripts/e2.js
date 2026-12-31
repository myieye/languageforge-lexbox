for (const f of ["zé.png", "z e.png", "gen/picha é.png", "zé.png"]) {
  await open("A", 5970, "/project/lab/browse");
  await wait(3000);
  await find(A, "jiwe");
  await file(A, A.getByRole("button", { name: "Add picture" }).first(), f);
  await wait(1500);
  await shot(A, "e_x");
  log(f, await A.getByRole("dialog").count(), await toasts(A));
}
await A.b.close();
