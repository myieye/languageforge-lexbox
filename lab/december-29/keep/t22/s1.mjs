import {log,words,find,brief,exchange,cli,T} from './lib.mjs'; import fs from 'fs';
cli('fw','all',T+'/ops1.txt');
await exchange('B'); fs.copyFileSync(T+'/worlds/ui/fw/lab/lab.fwdata',T+'/s1a.fwdata'); cli('sync'); await exchange('A','B','A');
fs.copyFileSync(T+'/worlds/ui/fw/lab/lab.fwdata',T+'/s1b.fwdata'); cli('sync'); await exchange('A','B');fs.copyFileSync(T+'/worlds/ui/fw/lab/lab.fwdata',T+'/s1c.fwdata');
for(const d of ['A','B'])for(const w of ['khoma','moto','dzuwa','mbuzi','njira'])for(const e of await find(d,w))log(d,brief(e)); cli('check');
