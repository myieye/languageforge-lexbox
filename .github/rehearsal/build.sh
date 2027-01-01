#!/usr/bin/env bash
# build.sh <develop|old|new> <source folder> <version>: the server images and FW Lite of one version, into ~/rehearsal/<develop|old|new>. Of develop only FW Lite.
set -euo pipefail
which=$1 source=$2 version=$3 out=~/rehearsal/$1
mkdir -p "$out"

image() { # name, context, file
  docker buildx build --quiet --provenance false --build-arg "APP_VERSION=$version" \
    --cache-from "type=registry,ref=ghcr.io/sillsdev/$1:buildcache" \
    --tag "ghcr.io/sillsdev/$1:$version" --output "type=docker,dest=$out/$1.tar" \
    --file "$source/$3" "$source/$2"
}
client() {
  (cd "$source/frontend" && pnpm install --frozen-lockfile)
  (cd "$source/frontend/viewer" && pnpm run build)
  (cd "$source/backend/FwLite/FwLiteWeb" && dotnet publish -r linux-x64 --artifacts-path ../artifacts -p:PublishSingleFile=true "-p:InformationalVersion=$version")
  cp -r "$source/backend/FwLite/artifacts/publish/FwLiteWeb/release_linux-x64" "$out/FwLiteWeb"
  chmod +x "$out/FwLiteWeb/FwLiteWeb"
}

client > "$out-client.log" 2>&1 & client=$!
if [ "$which" != develop ]; then
  image lexbox-fw-headless backend backend/FwHeadless/Dockerfile
  image lexbox-api backend backend/Dockerfile
fi
if [ "$which" = old ]; then
  # Release 2 changes nothing in hgweb, and in the web pages only the message after a sync, so both versions run the old ones
  image lexbox-ui frontend frontend/Dockerfile
  image lexbox-hgweb hgweb hgweb/Dockerfile
fi
wait "$client" || { tail -60 "$out-client.log"; exit 1; }
du -sh "$out"/*
