import sys
from PIL import Image
fs=sys.argv[2:]
ims=[Image.open(f'shots/{f}.png').convert('RGB') for f in fs]
w=sum(i.width for i in ims)+10*len(ims);h=max(i.height for i in ims)
o=Image.new('RGB',(w,h),'red');x=0
for i in ims:o.paste(i,(x,0));x+=i.width+10
o.save(f'shots/{sys.argv[1]}.png')
