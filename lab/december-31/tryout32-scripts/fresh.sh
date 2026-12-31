#!/bin/bash
cd $(dirname $0); . ./env.sh; ./new.sh $1 | tail -3; ./app.sh A new T/worlds/$1/A; ./app.sh B new T/worlds/$1/B; rm -f offline-*
echo "await open('A',5970,'/project/lab/browse');await open('B',5971,'/project/lab/browse',{phone:true});await wait(5000);await A.setViewportSize({width:1280,height:1400})" | ./p.sh
