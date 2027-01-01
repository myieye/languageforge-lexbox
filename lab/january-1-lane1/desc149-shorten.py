import re
L=open('/home/user/wt/notes/lab/january-1-lane1/desc149-full.md').read().split('\n')
U='https://github.com/myieye/languageforge-lexbox/blob/claude/lab-lane1-january-1/lab/january-1-lane1/desc149-full.md'
link=lambda i,t='details':f'[{t}]({U}?plain=1#L{i+1})'
idx=lambda p,a=0:next(i for i in range(a,len(L)) if L[i].startswith(p))
a=idx('**Added in the batch of December 24.**'); b=idx('**Added in the thirty-first batch**')
starts=[i for i in range(a,b) if re.match(r'\*\*Added (in|by|after) the ',L[i])]
extra={'**Custom texts in a merge, decided:**'}
out=[]
for i,e in zip(starts,starts[1:]+[b]):
    m=re.match(r'\*\*Added ((?:in|by|after) the .*?)[.:]?\*\*\s*(\([^)]*\))?',L[i]); n=m[1].rstrip(':.')
    p=m[2] or ''
    lim=' and known limits' if any(x.startswith('**Known limits') for x in L[i:e]) else ''
    n=n[0].upper()+n[1:]
    n=re.sub(r'^In the ','',n); n=n[0].upper()+n[1:]
    n=n.replace('By the second reader of the fourteenth batch','Second reader of the fourteenth batch')
    if re.search(r'\([^)]*\)$',n) and not p: q=n.index(' ('); n,p=n[:q],n[q+1:]
    out.append(f'- **{n}**{" "+p if p else ""}: {link(i,"what was added"+lim)}')
intro=f'The batches up to thirty have one line each here. The whole text, as it was with batch thirty-nine, is in {link(a-1,"desc149-full.md")}.'
c=idx('Before that: 8f2940bd3: batch thirty:')
hs=[i for i in range(c,len(L)) if re.match(r' ?Before that: [0-9a-f]{9}',L[i])]
hist=['Before that, newest first. What each brought, who read it and its CI is behind the link:','']
for i in hs:
    h,r=re.match(r' ?Before that: ([0-9a-f]{9}):? ?(.*)',L[i]).groups()
    m=re.search(r'\b(?:the (?:first|second) half of )?batch [a-z-]+',r[:330])
    t=m[0] if m else {'5f0d5495a':'batch twenty-five','3f596ea25':'fixes after batch seventeen','d825d8a65':'the reader of batch eighteen','17dbe92ef':'fixes after batch sixteen','e945393b3':'the second reader of batch fourteen','e5b7d1d2f':'tests after 5b0c736fe','5b0c736fe':'#224, #255 and #256'}[h]
    if h in('d825d8a65',): t='the reader of batch eighteen'
    hist.append(f'- {h}: {link(i,t)}')
new=L[:a]+[intro,'']+out+['']+L[b:c]+hist
foot=next(i for i in range(len(L)-1,0,-1) if L[i].startswith('https://claude.ai/code/'))
new+=['']+L[foot:]
s='\n'.join(new).rstrip('\n')+'\n'
open('/tmp/run/r2b-149-short.md','w').write(s); print(len(s.encode())); print('\n'.join(out)); print('\n'.join(hist))
