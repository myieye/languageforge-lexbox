g.openWord=async(p,w,n)=>{const s=p.locator('input.real-input').first(); if(!await s.isVisible().catch(()=>false)){await p.getByRole('button',{name:/^(Close|Back)/}).first().click();await wait(600)} await s.fill(w); await wait(1700); const r=p.locator('[role=row]').filter({hasText:new RegExp(w+'|'+w.normalize('NFD'))}).first(); await time(n??(p===A?'A open a word':'B phone open a word'),()=>r.click(),()=>p.locator('[data-field-id="lexemeForm"]').first().waitFor()); await wait(700)};
g.pair=async n=>{await A.screenshot({path:S+'/sh/pa.png'});await B.screenshot({path:S+'/sh/pb.png'});sh(`python3 -c "
from PIL import Image
a=Image.open('sh/pa.png').convert('RGB');b=Image.open('sh/pb.png').convert('RGB');o=Image.new('RGB',(a.width+b.width+10,900));o.paste(a,(0,0));o.paste(b,(a.width+10,0));o.save('sh/${n}.png')"`)};
g.openWord=g.openWord;
