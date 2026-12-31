#!/usr/bin/env bash
# Fetches Meta's Touch Plus controller models into a git-ignored folder, so the headset app can
# show the real controllers (labels, moving buttons). Without them the app shows a generic model.
#
# The files belong to Meta and are used under the Oculus SDK License Agreement. They are copied
# out of Meta XR Core SDK unchanged and must never be committed: this repository is MIT-licensed
# and Meta's licence does not allow its materials under open-source terms.
#
# Usage: tools/fetch-meta-controllers.sh [--accept-licence] [--from <core-sdk.tgz>]
set -euo pipefail

VERSION="210.0.0"
URL="https://npm.developer.oculus.com/com.meta.xr.sdk.core/-/com.meta.xr.sdk.core-$VERSION.tgz"
SHA256="5ec7cf53b44fe797109d1d4aa24d496872facd243886ac45fe19fc534ac35ea6"
LICENCE="https://developers.meta.com/horizon/licenses/oculussdk/"
DEST="Assets/ThirdParty/MetaTouchPlus"
OUT="$DEST/Resources/MetaTouchPlus"

# Paths inside the archive. Each is copied with its .meta, which keeps the ids the animator
# controllers use to find the clips inside the models.
FILES=(
  "Meshes/MetaQuestTouchPlus/MetaQuestTouchPlus_Left.fbx"
  "Meshes/MetaQuestTouchPlus/MetaQuestTouchPlus_Right.fbx"
  "Meshes/MetaQuestTouchPlus/Animation/MetaQuestTouchPlusLeftAnimation.controller"
  "Meshes/MetaQuestTouchPlus/Animation/MetaQuestTouchPlusRightAnimation.controller"
  "Textures/MetaQuestTouchPlus/MetaQuestTouchPlus_Left_BaseColor_AO_AlphaRoughness.png"
  "Textures/MetaQuestTouchPlus/MetaQuestTouchPlus_Right_BaseColor_AO_AlphaRoughness.png"
)

accept=0
from=""
while [ $# -gt 0 ]; do
  case "$1" in
    --accept-licence|--accept-license) accept=1 ;;
    --from)
      [ -f "${2:-}" ] || { echo "--from needs an existing file: ${2:-}" >&2; exit 2; }
      from="$(realpath "$2")"; shift ;;
    *) echo "Unknown option: $1" >&2; exit 2 ;;
  esac
  shift
done

cd "$(dirname "$0")/.."

echo "This copies Meta's Touch Plus controller models out of Meta XR Core SDK $VERSION"
echo "(a 184 MB download) into $DEST, which git ignores."
echo "They are Meta's files, used under the Oculus SDK License Agreement:"
echo "  $LICENCE"
if [ "$accept" -ne 1 ]; then
  read -r -p "Type yes to accept that licence and continue: " answer
  [ "$answer" = "yes" ] || { echo "Nothing was downloaded."; exit 1; }
fi

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

archive="$from"
if [ -z "$archive" ]; then
  archive="$work/core.tgz"
  curl -fL --proto '=https' --tlsv1.2 -o "$archive" "$URL"
fi
echo "$SHA256  $archive" | sha256sum -c - >/dev/null \
  || { echo "The archive does not match the expected checksum; nothing was copied." >&2; exit 1; }

members=("package/LICENSE.md" "package/NOTICE.txt")
for f in "${FILES[@]}"; do members+=("package/$f" "package/$f.meta"); done
tar -xzf "$archive" -C "$work" --no-same-owner "${members[@]}"

rm -rf "$DEST"
mkdir -p "$OUT"
for f in "${FILES[@]}"; do
  cp "$work/package/$f" "$work/package/$f.meta" "$OUT/"
done
cp "$work/package/LICENSE.md" "$work/package/NOTICE.txt" "$DEST/"

echo "Copied ${#FILES[@]} files to $OUT."
echo "Unity imports them on its next run. Rebuild with tools/build.sh to see them on the headset."
