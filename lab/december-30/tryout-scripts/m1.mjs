import {go,step,wait,shot,toasts,find,field,S} from './lib.mjs';
const p=await go(5901,'/');await wait(9000);await shot(p,'m1_home');
console.log(await p.locator('body').innerText());
await step(p,'m1 open',async()=>{await p.getByText('sena-3',{exact:true}).first().click();await wait(7000);return p.url()});
await step(p,'m1 picker',async()=>{await p.locator('button:has(.i-mdi-layers)').first().click();await wait(800)});
await step(p,'m1 manage',async()=>{await p.getByText(/Manage views/i).click();await wait(1500);return (await p.getByRole('dialog').last().innerText()).slice(0,900)});
await step(p,'m1 new',async()=>{await p.getByRole('button',{name:/New Custom View/i}).click();await wait(1500);return (await p.getByRole('dialog').last().innerText()).slice(0,1500)});
await p.b.close();
