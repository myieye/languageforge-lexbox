#!/bin/bash
# seed.sh <dir>: makes <dir>/template.sqlite, a made-up project of ten words with custom fields, English and French,
# and <dir>/template-fw, a FieldWorks project of thirty.
set -eu
here=$(cd "$(dirname "$0")" && pwd); repo=$here/../..; dir=$(mkdir -p "$1" && cd "$1" && pwd); DN=${DN:-dotnet}
mkdir -p "$dir/seed/media"
python3 - "$dir/seed/media" <<'P'
import struct,sys,wave,zlib,math
d=sys.argv[1];w=h=60
raw=b''.join(b'\0'+bytes([200,90,40])*w for _ in range(h))
c=lambda t,b:struct.pack('>I',len(b))+t+b+struct.pack('>I',zlib.crc32(t+b))
open(d+'/photo.png','wb').write(b'\x89PNG\r\n\x1a\n'+c(b'IHDR',struct.pack('>IIBBBBB',w,h,8,2,0,0,0))+c(b'IDAT',zlib.compress(raw))+c(b'IEND',b''))
f=wave.open(d+'/tone.wav','wb');f.setnchannels(1);f.setsampwidth(2);f.setframerate(8000)
f.writeframes(b''.join(struct.pack('<h',int(9000*math.sin(i/3))) for i in range(4000)));f.close()
P
export TRYOUT_ROOT=$dir/seed
cd "$repo/backend/FwLite/Tryout"; $DN build Tryout.csproj -v q >"$dir/seed/build.log" 2>&1 || { tail -5 "$dir/seed/build.log"; exit 1; }
dll=$(find bin -name Tryout.dll | head -1)
mkdir -p "$TRYOUT_ROOT/templates"; cp "$(ls -td ~/.nuget/packages/sil.lcmodel/*/contentFiles/Templates | head -1)"/* "$TRYOUT_ROOT/templates/"
mkdir -p "$dir/seed/crdt"; $DN "$dll" seed lab; python3 "$here/subsenses.py" "$(find "$TRYOUT_ROOT" -name lab.fwdata | head -1)"; $DN "$dll" sync "$dir/seed/crdt" lab lab
cp "$dir/seed/crdt/lab.sqlite" "$dir/template.sqlite"
# and a FieldWorks project of thirty words with everything FieldWorks can hold on them, to be opened directly
if [ ! -d "$dir/template-fw" ]; then TRYOUT_VERN=seh,ar,seh-Zxxx-x-audio $DN "$dll" seed29 kamusi; cp -r "$(dirname "$(find "$TRYOUT_ROOT" -name kamusi.fwdata | head -1)")" "$dir/template-fw"; rm -f "$dir"/template-fw/*.{bak,lock}; fi
python3 - "$dir/template.sqlite" <<'P'
import sqlite3,sys
c=sqlite3.connect(sys.argv[1]);c.execute("update ProjectData set LastUserName='Robot', LastUserId='robot', Role=(select Role from ProjectData)")
c.commit();c.execute('pragma journal_mode=delete');print(c.execute('select * from ProjectData').fetchall())
P
