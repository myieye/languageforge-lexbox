#!/bin/bash
# a throwaway Postgres of our own on port 5488
B=/usr/lib/postgresql/16/bin; D=/tmp/obnpg; mkdir -p $D; chown postgres $D
[ -d $D/data ] || su postgres -c "$B/initdb -D $D/data -A trust -U postgres" >/dev/null
su postgres -c "$B/pg_ctl -D $D/data -o '-p 5488 -k $D -c fsync=off' -l $D/log -w start"
for d in rel new new2 new3; do psql -h localhost -p 5488 -U postgres -c "create database lexbox_$d" ; done
