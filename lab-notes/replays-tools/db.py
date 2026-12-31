import sqlite3,sys,glob
db=sys.argv[1]; pat=sys.argv[2]
c=sqlite3.connect('file:'+db+'?mode=ro',uri=True)
if pat=='tables': print([r[0] for r in c.execute("select name from sqlite_master where type='table'")]); sys.exit()
for r in c.execute("""select cm.DateTime, substr(ch.EntityId,1,8), ch.Change, substr(cm.Metadata,1,120) from ChangeEntities ch join Commits cm on cm.Id=ch.CommitId where ch.Change like ? order by 1""",(pat,)): print(r[0][:23],r[1],r[2][:900])
