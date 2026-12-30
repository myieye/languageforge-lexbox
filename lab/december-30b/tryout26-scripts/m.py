import sys
from PIL import Image
S='/tmp/claude-0/-home-user/cd34954e-63ab-58cf-8362-b1ec21d20617/scratchpad/t26/sh/'
ims=[Image.open(S+n+'.png').convert('RGB') for n in sys.argv[1:]];ims=[i.resize((390,int(i.height*390/i.width))) if i.width in(390,1072,1073) or i.height>i.width else i for i in ims]
o=Image.new('RGB',(sum(i.width+10 for i in ims),max(i.height for i in ims)),'white');x=0
for i in ims:o.paste(i,(x,0));x+=i.width+10
o.save(S+'x.png')
