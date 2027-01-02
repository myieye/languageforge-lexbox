const p=A,k=p.keyboard;
const D=async l=>{await wait(2800);log('DB '+l+'\n'+sh('./base.sh A kamusi'))};
await step(p,'c3 confirm del',async()=>{await p.getByRole('alertdialog').or(p.getByRole('dialog')).getByRole('button',{name:/^\W*Delete sense$/}).click();await wait(1000);await shot(p,'c2');log(await toasts(p));}); await D('sense deleted');
