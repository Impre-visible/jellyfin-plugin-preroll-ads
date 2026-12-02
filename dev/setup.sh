#!/usr/bin/env bash
# Prepares the dev stack: downloads File Transformation, builds this plugin into ./plugins,
# and generates an 11-minute test movie (ffmpeg) so the default "minimum duration" rule passes.
set -euo pipefail
cd "$(dirname "$0")"

FT_VERSION="3.0.3.0"
FT_URL="https://github.com/IAmParadox27/jellyfin-plugin-file-transformation/releases/download/${FT_VERSION}/Release-12.4.0.zip"
FT_MD5="6fb4ddc8dc5324ea4e587f8549618748"

mkdir -p plugins/FileTransformation plugins/PrerollAds config cache "media/movies/Test Movie (2024)"

if [ ! -f plugins/FileTransformation/Jellyfin.Plugin.FileTransformation.dll ]; then
  echo "Downloading File Transformation ${FT_VERSION}..."
  tmp="$(mktemp -d)"
  curl -fsSL "$FT_URL" -o "$tmp/ft.zip"
  echo "${FT_MD5}  $tmp/ft.zip" | md5sum -c --quiet
  unzip -oq "$tmp/ft.zip" -d plugins/FileTransformation
  rm -rf "$tmp"
fi

echo "Building Pre-roll Ads..."
dotnet build ../src/Jellyfin.Plugin.PrerollAds -c Debug --nologo -v quiet
cp ../src/Jellyfin.Plugin.PrerollAds/bin/Debug/net10.0/Jellyfin.Plugin.PrerollAds.dll plugins/PrerollAds/

movie="media/movies/Test Movie (2024)/Test Movie (2024).mkv"
if [ ! -f "$movie" ]; then
  echo "Generating test movie (11 min)..."
  ffmpeg -loglevel error -y -f lavfi -i "testsrc2=size=640x360:rate=24" -f lavfi -i "sine=frequency=220" \
    -t 660 -c:v libx264 -preset ultrafast -crf 35 -c:a aac -b:a 48k "$movie"
fi

echo "Done. Start with: docker compose up -d  (then http://localhost:8096)"
echo "After a code change: ./setup.sh && docker compose restart"
