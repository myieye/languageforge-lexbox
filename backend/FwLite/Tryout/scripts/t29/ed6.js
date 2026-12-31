const p=A,k=p.keyboard;await k.press('Escape');await k.press('Escape');
const D=async l=>{await wait(2800);log('DB '+l+'\n'+sh('./base.sh A kamusi'))};
const mt=async t=>{const m=p.locator('[data-field-id=morphType]').first();await m.getByRole('combobox').or(m.locator('button')).first().click();await wait(500);const o=p.getByRole('option').filter({hasText:new RegExp('^\\W*'+t+'\\W*$')});log(await o.count(),(await p.getByRole('option').allInnerTexts()).join(',').slice(0,300));await o.first().click({timeout:3000});await wait(900)};
await find(p,'kisu');
await step(p,'e1 enclitic',()=>mt('enclitic'));await D('enclitic');
await step(p,'e2 back to stem',()=>mt('stem'));await D('stem');
await step(p,'e3 pics',async()=>{const f=p.locator('[data-field-id=pictures]').first();await f.scrollIntoViewIfNeeded();const [fc]=await Promise.all([p.waitForEvent('filechooser',{timeout:5000}).catch(e=>null),f.getByRole('button',{name:'Add picture'}).click()]);await wait(700);await shot(p,'e3');log(!!fc,await p.getByRole('menuitem').allInnerTexts(),await p.getByRole('dialog').allInnerTexts());if(fc)await fc.setFiles(S+'/T/media/blue photo é.png');await wait(1500);await shot(p,'e3b');log(await p.getByRole('dialog').allInnerTexts())});await D('picture');
