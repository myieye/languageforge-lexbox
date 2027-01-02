import sqlite3,sys,time
c=sqlite3.connect(sys.argv[1],timeout=20,isolation_level=None);c.execute('BEGIN IMMEDIATE');print('locked',flush=True);time.sleep(float(sys.argv[2]));c.execute('ROLLBACK')
