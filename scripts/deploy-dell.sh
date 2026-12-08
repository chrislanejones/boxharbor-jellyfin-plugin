#!/usr/bin/env bash
# From a computer on the home network: put BoxHarbor for Jellyfin on the Dell
# and the Roku TV.
#
#   scripts/deploy-dell.sh                 plugin on the Dell, then the Roku app
#   scripts/deploy-dell.sh plugin          only the Dell
#   scripts/deploy-dell.sh roku            only the TV
#
# Settings, from the environment:
#   DELL_HOST          ssh target (default dell-server@192.168.50.10)
#   JF_CONTAINER       Jellyfin's container on the Dell (default boxharbor-jellyfin)
#   BH_CONTAINER       BoxHarbor's container on the Dell (default boxharbor)
#   ROKU_IP            the TV's address (Roku: Settings → Network → About)
#   ROKU_DEV_PASSWORD  the password set when developer mode was turned on
#
# The plugin is built for the Jellyfin version the Dell runs, with the local
# .NET SDK or, without one, Docker's .NET 10 SDK image. Its TMDb key is copied
# from BoxHarbor's settings on the Dell, on the Dell: the key never passes
# through this computer. An existing plugin settings file is left alone.
set -euo pipefail

HOST=${DELL_HOST:-dell-server@192.168.50.10}
JF=${JF_CONTAINER:-boxharbor-jellyfin}
BH=${BH_CONTAINER:-boxharbor}
PLUGIN_DIR_NAME=BoxHarbor_0.1.0.0
what=${1:-all}

repo=$(cd "$(dirname "$0")/.." && pwd)
say() { printf '\n== %s\n' "$*"; }
die() { printf 'error: %s\n' "$*" >&2; exit 1; }
remote() { ssh -o BatchMode=yes "$HOST" "$@"; }

deploy_plugin() {
  say "Jellyfin on the Dell"
  remote "docker inspect -f '{{.State.Running}}' $JF" >/dev/null 2>&1 ||
    die "no container $JF on $HOST. Containers there: $(remote "docker ps --format '{{.Names}}'" | tr '\n' ' ')"
  info=$(remote "curl -s http://localhost:8096/System/Info/Public || docker exec $JF curl -s http://localhost:8096/System/Info/Public" || true)
  version=$(printf '%s' "$info" | python3 -c 'import sys,json;print(json.load(sys.stdin)["Version"])' 2>/dev/null) ||
    die "couldn't read Jellyfin's version from $JF"
  # NuGet versions have three parts: 12.4 → 12.4.0.
  nuget=$(printf '%s' "$version" | awk -F. '{printf "%s.%s.%s", $1, $2, ($3 == "" ? 0 : $3)}')
  echo "Jellyfin $version (building against $nuget)"

  say "Build the plugin"
  out="$repo/dist/plugin-$nuget"
  rm -rf "$out"
  if command -v dotnet >/dev/null && dotnet publish "$repo/server/Jellyfin.Plugin.BoxHarbor" -c Release \
      -p:JellyfinVersion="$nuget" -o "$out" >/tmp/boxharbor-build.log 2>&1; then
    echo "built with the local .NET SDK"
  elif command -v docker >/dev/null; then
    docker run --rm -v "$repo:/src" -w /src mcr.microsoft.com/dotnet/sdk:10.0 \
      dotnet publish server/Jellyfin.Plugin.BoxHarbor -c Release -p:JellyfinVersion="$nuget" -o "dist/plugin-$nuget" \
      >/tmp/boxharbor-build.log 2>&1 || { tail -20 /tmp/boxharbor-build.log; die "build failed"; }
    echo "built with Docker's .NET SDK"
  else
    tail -20 /tmp/boxharbor-build.log 2>/dev/null || true
    die "needs the .NET SDK or Docker to build the plugin"
  fi

  say "Install on the Dell"
  scp -q -o BatchMode=yes "$out/Jellyfin.Plugin.BoxHarbor.dll" "$HOST:/tmp/Jellyfin.Plugin.BoxHarbor.dll"
  remote bash -s -- "$JF" "$BH" "$PLUGIN_DIR_NAME" <<'REMOTE'
set -euo pipefail
JF=$1; BH=$2; NAME=$3
# Jellyfin's port is published on the Dell; inside the container is the fallback.
# Prints the HTTP status for a path, or 000 while Jellyfin isn't answering.
# Never fails, so set -e doesn't end the script while Jellyfin restarts.
jf_code() {
  local code
  code=$(curl -s -o /dev/null -w '%{http_code}' "http://localhost:8096$1" 2>/dev/null) ||
    code=$(docker exec "$JF" curl -s -o /dev/null -w '%{http_code}' "http://localhost:8096$1" 2>/dev/null) ||
    code=000
  printf '%s' "$code"
}

# linuxserver's image keeps data in /config/data; Jellyfin's own in /config.
plugins=$(docker exec "$JF" sh -c 'for d in /config/data/plugins /config/plugins; do [ -d "$d" ] && { echo "$d"; exit; }; done')
[ -n "$plugins" ] || { echo "no plugins folder in $JF" >&2; exit 1; }
docker exec "$JF" sh -c "rm -rf '$plugins'/BoxHarbor_* && mkdir -p '$plugins/$NAME' '$plugins/configurations'"
docker cp /tmp/Jellyfin.Plugin.BoxHarbor.dll "$JF:$plugins/$NAME/Jellyfin.Plugin.BoxHarbor.dll"
rm -f /tmp/Jellyfin.Plugin.BoxHarbor.dll
echo "plugin in $plugins/$NAME"

config="$plugins/configurations/Jellyfin.Plugin.BoxHarbor.xml"
if docker exec "$JF" test -f "$config"; then
  echo "settings already there; left as they are"
else
  # BoxHarbor's TMDb key: its settings database, else its TMDB_TOKEN. Stays on this machine.
  token=$(docker exec "$BH" node -e '
    const path = require("node:path");
    let t = "";
    try {
      const { DatabaseSync } = require("node:sqlite");
      const file = process.env.SETTINGS_DB
        ? path.join(path.dirname(process.env.SETTINGS_DB), "boxharbor.db")
        : path.join(process.cwd(), ".data", "boxharbor.db");
      const row = new DatabaseSync(file, { readOnly: true })
        .prepare("SELECT CAST(value AS TEXT) AS v FROM settings WHERE key = ?").get("tmdbToken");
      if (row) t = JSON.parse(row.v) || "";
    } catch {}
    process.stdout.write(String(t || process.env.TMDB_TOKEN || "").replace(/[<>&"]/g, ""));
  ' 2>/dev/null || true)
  region=$(docker exec "$BH" sh -c 'printf %s "${TMDB_REGION:-US}"' 2>/dev/null || echo US)
  [ -n "$token" ] && echo "TMDb key copied from BoxHarbor" || echo "no TMDb key in BoxHarbor: add one in Dashboard → Plugins → BoxHarbor"
  # The Dell's rules (anime hidden, films in cinemas left out), Asian titles off.
  docker exec -i "$JF" sh -c "cat > '$config'" <<XML
<?xml version="1.0" encoding="utf-8"?>
<PluginConfiguration xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema">
  <TmdbToken>$token</TmdbToken>
  <Region>$region</Region>
  <HorizonEnabled>true</HorizonEnabled>
  <HideInTheatres>true</HideInTheatres>
  <HiddenTags>
    <int>-1</int>
    <int>-2</int>
    <int>-3</int>
    <int>-4</int>
    <int>-5</int>
    <int>-6</int>
  </HiddenTags>
  <RowLength>40</RowLength>
  <RokuOnly>true</RokuOnly>
</PluginConfiguration>
XML
  echo "settings written"
fi

# linuxserver images run Jellyfin as abc.
docker exec "$JF" sh -c "id abc >/dev/null 2>&1 && chown -R abc:abc '$plugins/$NAME' '$config' || true"

echo "restarting $JF"
since=$(date -u +%Y-%m-%dT%H:%M:%SZ)
docker restart "$JF" >/dev/null
for _ in $(seq 1 60); do
  [ "$(jf_code /System/Info/Public)" = 200 ] && break
  sleep 2
done
# 401 means the route is there and wants a sign-in; 404 means the plugin didn't load.
code=$(jf_code /BoxHarbor/Panels)
docker logs --since "$since" "$JF" 2>&1 | grep -i boxharbor | tail -5 || true
[ "$code" = 401 ] && echo "plugin loaded: /BoxHarbor/Panels answers" || { echo "plugin not answering (HTTP $code)" >&2; exit 1; }
REMOTE
}

deploy_roku() {
  say "Build the Roku app"
  "$repo/roku/build.sh" >/tmp/boxharbor-roku.log 2>&1 || { tail -20 /tmp/boxharbor-roku.log; die "Roku build failed"; }
  zip="$repo/roku/dist/jellyfin-boxharbor.zip"
  echo "$zip"

  [ -n "${ROKU_IP:-}" ] || die "set ROKU_IP to the TV's address to install it (Settings → Network → About)"
  [ -n "${ROKU_DEV_PASSWORD:-}" ] || die "set ROKU_DEV_PASSWORD: turn on developer mode on the TV first (see roku/README.md)"

  say "Install on the TV at $ROKU_IP"
  answer=$(curl -s --digest -u "rokudev:$ROKU_DEV_PASSWORD" \
    -F "mysubmit=Install" -F "archive=@$zip" "http://$ROKU_IP/plugin_install")
  if printf '%s' "$answer" | grep -q -E "Install Success|Identical to previous version"; then
    echo "installed"
  else
    printf '%s' "$answer" | sed 's/<[^>]*>//g' | grep -v '^\s*$' | tail -5
    die "the TV didn't accept the app: is developer mode on, and is the password right?"
  fi
  # Open it on the screen.
  curl -s -X POST "http://$ROKU_IP:8060/launch/dev" >/dev/null && echo "opened on the TV"
}

case "$what" in
  all) deploy_plugin; deploy_roku ;;
  plugin) deploy_plugin ;;
  roku) deploy_roku ;;
  *) die "usage: $0 [all|plugin|roku]" ;;
esac
