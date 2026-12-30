import {go,step,wait,shot,toasts,find,field,S,dlg,api} from './lib.mjs';
const p=await go(5911,'/project/sena-3/browse');await p.locator('[role=table] [role=row]').first().waitFor({timeout:60000});await wait(2000);
await p.keyboard.press('?');await wait(800);await step(p,'a1 help',async()=>await p.getByRole('dialog').allInnerTexts());await p.b.close();
