await open("A", 5970, "/project/lab/browse");
await wait(3000);
await find(A, "jiwe");
const [fc] = await Promise.all([
  A.waitForEvent("filechooser"),
  A.getByRole("button", { name: "Add picture" }).first().click(),
]);
await fc.setFiles({
  name: "zé.png",
  mimeType: "image/png",
  buffer: fs.readFileSync(S + "/T/media/photo2.png"),
});
await wait(1500);
log(await A.getByRole("dialog").count());
await A.b.close();
