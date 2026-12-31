from obnlib import *
shutil.rmtree(ROOT, ignore_errors=True); os.makedirs(ROOT + '/base')
rel, new = Version('rel'), Version('new')
b = ROOT + '/base'
psql('lexbox_rel', 'delete from "CrdtCommits"'); psql('lexbox_new', 'delete from "CrdtCommits"')
rel('seedfw', dev=b + '/fwh-rel')
print('import by the released FwHeadless', rel('headless', dev=b + '/fwh-rel', project=PROJECT, server='rel')); rel('close', dev=b + '/fwh-rel')
for i in (1, 2): print('sync', rel('headless', dev=b + '/fwh-rel', project=PROJECT, server='rel'))
rel('close', dev=b + '/fwh-rel'); server_save('rel', b + '/server-rel.copy')
# the documented order: the server is updated first
copy(b + '/fwh-rel', b + '/fwh-new'); psql('lexbox_new', f"\\copy \"CrdtCommits\" from '{b}/server-rel.copy'")
for i in (1, 2): print('sync by the new FwHeadless', new('headless', dev=b + '/fwh-new', project=PROJECT, server='new'), new.logs[:3])
new('close', dev=b + '/fwh-new'); server_save('new', b + '/server-new.copy')
new('download', dev=b + '/new', project=PROJECT, server='new'); ids = new('map', dev=b + '/new'); json.dump(ids, open(b + '/ids.json', 'w'), indent=1)
new('close', dev=b + '/new'); print(len(ids), 'ids', [k for k in ids if ':' in k or '>' in k])
