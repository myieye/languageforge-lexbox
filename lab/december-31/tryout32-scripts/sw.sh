#!/bin/bash
# sw.sh <world>: apps, stand-in (its commits come from srv) and pages on another world
cd $(dirname $0); . ./env.sh; psql -h 127.0.0.1 -p 5979 -U postgres -qc 'DROP TABLE IF EXISTS crdt'; ./srv.sh $1; nt http T/worlds/$1/srv lab $URL; ./app.sh A new T/worlds/$1/A; ./app.sh B new T/worlds/$1/B
echo "await open('A',5970,'/project/lab/browse');await open('B',5971,'/project/lab/browse',{phone:true});await wait(5000);await A.setViewportSize({width:1280,height:1400})" | ./p.sh
