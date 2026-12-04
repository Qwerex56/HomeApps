#!/usr/bin/env bash
# Builds HomeApps' core images one after another instead of all at once: a small server (4 slow cores, little RAM)
# chokes on eight parallel builds and spends most of the time in swap. Docker's build cache keeps NuGet and npm
# downloads between builds and services (see the Dockerfiles' cache mounts), so the first service is the slow one.
#
#   scripts/build.sh                 build every core service
#   scripts/build.sh --up            ... then start the stack (docker compose up -d)
#   scripts/build.sh jarvis web      only these services
#   scripts/build.sh -f compose.prod.yaml -f compose.tunnel.yaml --up
#
# Compose files: the -f options given here, else COMPOSE_FILE (from the environment or .env), else compose.prod.yaml.
# Plugins are optional and live in their own repositories: build them there (docker compose build).
set -euo pipefail
cd "$(dirname "$0")/.."

core=(auth accounts households notifications devices jarvis homemix web)
files=()
services=()
up=false
while [[ $# -gt 0 ]]; do
    case "$1" in
        -f) files+=(-f "$2"); shift 2 ;;
        --up) up=true; shift ;;
        -h|--help) sed -n '2,13p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
        *) services+=("$1"); shift ;;
    esac
done
if [[ ${#files[@]} -eq 0 && -z "${COMPOSE_FILE:-}" ]] && ! grep -qs '^COMPOSE_FILE=' .env; then
    files=(-f compose.prod.yaml)
fi
[[ ${#services[@]} -gt 0 ]] || services=("${core[@]}")

echo "HomeApps $(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props): building ${services[*]}"
started=$SECONDS
for i in "${!services[@]}"; do
    service=${services[$i]}
    echo "==> [$((i + 1))/${#services[@]}] $service"
    from=$SECONDS
    docker compose "${files[@]}" build "$service"
    echo "    $service built in $((SECONDS - from)) s"
done
echo "All built in $((SECONDS - started)) s."

if $up; then
    docker compose "${files[@]}" up -d
fi
