await find(A, "maji");
await sel(A, "partOfSpeechId").click();
await wait(500);
await A.getByText("Add or rename").click();
await wait(1200);
await shot(A, "q1");
await btns(A.getByRole("dialog").last());
log(A.url());
