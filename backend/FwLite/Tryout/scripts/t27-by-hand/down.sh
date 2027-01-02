#!/bin/bash
kill -${2:-9} $(cat $(dirname $0)/$1.pid)
