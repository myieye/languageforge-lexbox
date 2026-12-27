# grab.sh name dir : copies the largest (mutated) dll as soon as Stryker writes it
b=0; while sleep 0.3; do s=$(stat -c %s $2/$1 2>/dev/null || echo 0); [ $s -gt $b ] && cp $2/$1 $3/$1 && b=$s; done
