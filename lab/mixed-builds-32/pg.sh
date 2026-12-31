#!/bin/bash
B=/usr/lib/postgresql/16/bin; D=/tmp/m32pg; mkdir -p $D; chown postgres $D
[ -d $D/data ] || su postgres -c "$B/initdb -D $D/data -A trust -U postgres" >/dev/null
su postgres -c "$B/pg_ctl -D $D/data -o '-p 5491 -k $D -c fsync=off' -l $D/log -w start"
for d in rel new new2 new3; do psql -h localhost -p 5491 -U postgres -c "create database lexbox_$d" ; done
