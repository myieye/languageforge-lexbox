#!/bin/bash
kill -${2:-9} $(cat /scratch/t23/$1.pid)
