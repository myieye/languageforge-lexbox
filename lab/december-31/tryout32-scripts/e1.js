await open("A", 5970, "/project/lab/browse");
await wait(3000);
await find(A, "jiwe");
for (const f of ["photo", "picha é", "IMG_1"]) {
  const p = S + "/T/media/gen/" + f + ".png";
  if (!fs.existsSync(p)) {
    log("no", f);
    continue;
  }
  await file(
    A,
    A.getByRole("button", { name: "Add picture" }).first(),
    "gen/" + f + ".png",
  );
  await shot(A, "e_" + f.slice(0, 3));
  log(
    f,
    (
      await dlg(A)
        .innerText()
        .catch(() => "nodialog")
    )
      .replace(/\n/g, "|")
      .slice(0, 200),
    await toasts(A),
  );
  await dlg(A)
    .getByRole("button", { name: "Cancel" })
    .click()
    .catch((e) => log("nocancel"));
  await wait(800);
  const m = A.getByRole("alertdialog");
  if (await m.count()) {
    log(await m.innerText());
    await m.getByRole("button").last().click();
  }
}
await A.b.close();
