#!/bin/bash
# run.sh <rel|mid|new> <folder> <phases...>
export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet TZ=Europe/Vienna TEMPLATES=/tmp/run/obn/templates
b=$1; shift; cd /tmp/run/speed29/lab-$b && exec dotnet SpeedLab.dll "$@"
