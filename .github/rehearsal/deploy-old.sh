#!/usr/bin/env bash
# Loads both versions' images into the kind cluster and starts the old ones. From fork-setup-k8s.
set -euo pipefail
for node in $(kind get nodes --name lexbox); do
  docker exec "$node" mkdir -p /etc/containerd/certs.d/docker.io
  docker exec -i "$node" tee /etc/containerd/certs.d/docker.io/hosts.toml <<'TOML'
server = "https://registry-1.docker.io"

[host."https://mirror.gcr.io"]
  capabilities = ["pull", "resolve"]
TOML
done
for image in ~/rehearsal/*/*.tar; do kind load image-archive "$image" --name lexbox; done
OLD_VERSION="$OLD_VERSION" yq -i '.images[].newTag = strenv(OLD_VERSION)' deployment/gha/kustomization.yaml

kubectl config current-context | grep -x kind-lexbox
kubectl create namespace languagedepot
kubectl apply -f https://github.com/cert-manager/cert-manager/releases/download/v1.15.0/cert-manager.yaml
kubectl wait --for=condition=Available --timeout=180s -n cert-manager \
  deployment/cert-manager deployment/cert-manager-cainjector deployment/cert-manager-webhook
curl -fsSL -o /tmp/cmctl https://github.com/cert-manager/cmctl/releases/download/v2.5.0/cmctl_linux_amd64
chmod +x /tmp/cmctl
/tmp/cmctl check api --wait=2m
kubectl apply -k ./deployment/gha
kubectl wait --for=condition=Ready --timeout=180s pod -l 'app.kubernetes.io/component=controller' -n languagedepot
kubectl wait --for=condition=Ready --timeout=300s pod -l 'app in (lexbox, ui, hg, db, fw-headless)' -n languagedepot

# kubectl stops forwarding when a connection is cut badly, and this has to last through all of it
nohup bash -c 'while true; do kubectl port-forward service/ingress-nginx-controller 6580:443 -n languagedepot; sleep 0.2; done' \
  >/tmp/https-port-forward.log 2>&1 &
curl -skS --retry 30 --retry-delay 1 --retry-connrefused -o /dev/null https://localhost:6580
