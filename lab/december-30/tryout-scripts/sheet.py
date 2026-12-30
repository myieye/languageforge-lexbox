import sys
from PIL import Image
o=sys.argv[1];ims=[Image.open(f'{n}.png').convert('RGB') for n in sys.argv[2:]]
w=sum(i.width for i in ims)+10*len(ims);h=max(i.height for i in ims);s=Image.new('RGB',(w,h),'red');x=0
for i in ims:s.paste(i,(x,0));x+=i.width+10
s.save(o+'.png')
