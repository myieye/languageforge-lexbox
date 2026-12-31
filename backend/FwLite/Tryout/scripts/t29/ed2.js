const p=A,k=p.keyboard;
const D=async l=>{await wait(2800);log('DB '+l+'\n'+sh('./base.sh A kamusi'))};
await step(p,'c move1to3',async()=>{await p.getByRole('button',{name:/^Move Sense 1$/}).click();await p.getByRole('menuitem').nth(2).click();});await D('move 1 to 3');
await step(p,'c del 1.1 (text sense)',async()=>{log(await p.getByRole('button',{name:/^Delete Sense/}).evaluateAll(x=>x.map(e=>e.getAttribute('aria-label')||e.innerText)));await p.getByRole('button',{name:/^Delete Sense 1$/}).click();await wait(700);await shot(p,'c1');log(await p.getByRole('alertdialog').or(p.getByRole('dialog')).allInnerTexts());});
