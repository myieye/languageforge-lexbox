. /tmp/run/h41/env.sh
D=$H/pg; [ -d $D ] || { mkdir -p $D; chown postgres $D; su postgres -c "/usr/lib/postgresql/16/bin/initdb -D $D -A trust" >/dev/null; }
su postgres -c "/usr/lib/postgresql/16/bin/pg_ctl -D $D -o '-p 6149 -k /tmp -c listen_addresses=127.0.0.1' -l $D/log start"
