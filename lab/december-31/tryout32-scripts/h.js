g.L_find = g.find0;
g.find = async (p, t) => {
  const f = p.locator("input.real-input").first();
  if (!(await f.isVisible())) {
    await p.getByRole("button", { name: "Close", exact: true }).first().click();
    await wait(600);
  }
  return L_find(p, t);
};
