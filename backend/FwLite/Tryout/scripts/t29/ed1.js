const p=A,k=p.keyboard; const f=(id,n)=>inp(p,id,n);
await step(p,'def middle',async()=>{const d=f('definition',0);await d.click();await k.press('ControlOrMeta+Home');for(let i=0;i<10;i++)await k.press('ArrowRight');await k.type(' of a big');await d.blur()});
await step(p,'note end',async()=>{const d=f('note',0);await d.click();await k.press('ControlOrMeta+End');await k.type(' typed at the end.');await d.blur()});
await step(p,'note fr new',async()=>{const d=f('note',1);await d.click();await k.type('une note');await d.blur()});
await step(p,'lexeme ar',async()=>{const d=f('lexemeForm',1);await d.click();await k.press('End');await k.type(' كبير');await d.blur()});
await step(p,'spoken ar',async()=>{const l=p.locator('[data-field-id^=custom-fa6]').first().locator('input:not([type=checkbox]),[contenteditable=true]');log(await l.count());await l.nth(1).click();await k.press('End');await k.type(' نعم.');await l.nth(1).blur()});
await step(p,'tip',async()=>{const l=p.locator('[data-field-id^=custom-379]').first().locator('[contenteditable=true],input').first();await l.click();await k.press('ControlOrMeta+a');await k.press('Delete');await l.blur();await wait(600);await l.click();await k.type('tip again');await l.blur()});
await step(p,'pos',async()=>{await p.locator('[data-field-id=partOfSpeechId]').first().getByRole('combobox').or(p.locator('[data-field-id=partOfSpeechId] button')).first().click();await wait(600);await p.getByRole('option',{name:'Place word'}).click();});
await wait(3000); log(await toasts(p));
