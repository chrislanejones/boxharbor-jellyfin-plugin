#!/usr/bin/env bash
# Builds the BoxHarbor Roku app: the official Jellyfin Roku app at a pinned
# release, with roku/apply.mjs on top. Output: roku/dist/jellyfin-boxharbor.zip,
# ready to sideload (see roku/README.md).
#
#   roku/build.sh                 # BoxHarbor colours
#   roku/build.sh --no-recolor    # Jellyfin's own colours
#
# Needs git, Node 20+ and npm.
set -euo pipefail

UPSTREAM_REPO=https://github.com/jellyfin/jellyfin-roku
# The tag apply.mjs's anchors were written against. Moving it means running
# the build and fixing any anchor apply.mjs reports.
UPSTREAM_TAG=3.2.5

here=$(cd "$(dirname "$0")" && pwd)
work="$here/.work"
src="$work/jellyfin-roku-$UPSTREAM_TAG"

mkdir -p "$work" "$here/dist"
rm -rf "$src"
git -c advice.detachedHead=false clone --quiet --depth 1 --branch "$UPSTREAM_TAG" "$UPSTREAM_REPO" "$src"

node "$here/apply.mjs" "$src" "$@"

cd "$src"
npm ci --no-audit --no-fund --loglevel=error
npm run build --silent
cp out/*.zip "$here/dist/jellyfin-boxharbor.zip"
echo "built $here/dist/jellyfin-boxharbor.zip"
