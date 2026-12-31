const p=A,k=p.keyboard;
const D=async l=>{await wait(2800);log('DB '+l+'\n'+sh('./base.sh A kamusi'))};
await find(p,'jiwe');const al=p.locator('[data-field-id=allomorphs]').first();await al.scrollIntoViewIfNeeded();
await step(p,'d add allo',async()=>{await al.getByRole('button',{name:'Add allomorph'}).click();await wait(900);await shot(p,'d1');log(await p.getByRole('dialog').allInnerTexts());await btns(p.getByRole('dialog').last())});
