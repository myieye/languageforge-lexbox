from obnlib import *
B = ROOT + '/base'; V = {n: Version(n) for n in ('rel', 'mid', 'new')}
server_load('new3', B + '/server-new.copy')
for d, v in {'rel': 'rel', 'rel2': 'rel', 'mid': 'mid', 'mid2': 'mid', 'new1': 'new', 'new2': 'new'}.items(): V[v]('download', dev=f'{B}/dev/{d}', project=PROJECT, server='new3'); V[v]('close', dev=f'{B}/dev/{d}')
for d in os.listdir(B + '/dev'): print(d, sqlite3.connect(f'{B}/dev/{d}/shared.sqlite').execute('select ClientId from ProjectData').fetchall())
