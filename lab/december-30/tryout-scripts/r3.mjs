import {go,step,wait,shot,toasts,find,field,S,dlg,api,openViews,sync} from './lib.mjs';
const p=await go(5902,'/project/sena-3/browse?entryId=8d55e377-05d0-425a-941b-60881e640fa5&entryOpen=true');await wait(6000);
await step(p,'r3 restore',async()=>{await p.getByRole('button',{name:'Restore'}).first().click();await wait(2500);return [await toasts(p),await p.getByRole('dialog').allInnerTexts()]});
await p.b.close();
