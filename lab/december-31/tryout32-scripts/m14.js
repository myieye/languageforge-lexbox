fs.rmSync(S + "/offline-B");
await B.goto("http://localhost:5971/project/lab/add-words").catch(() => {});
await wait(4000);
await shot(B, "aw6");
log(B.url());
log(ex("B", "A", "B"));
await wait(1500);
await shot(B, "aw7");
