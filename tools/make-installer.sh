#!/bin/sh
# Makes the installer and the files of one release: tools/make-installer.sh <output folder>
# With the release before in that folder, a small update is made as well.
set -eu
out=$(mkdir -p "$1" && cd "$1" && pwd)
cd "$(dirname "$0")/.."
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' src/PriceHelper.App/PriceHelper.App.csproj)
built=$(mktemp -d)
dotnet publish src/PriceHelper.App -c Release -r win-x64 -o "$built"
echo 'https://github.com/VascoCar/poe2-price-helper' > "$built/updates.txt"
"${VPK:-vpk}" "[win]" pack --channel win --runtime win-x64 --packId PoE2PriceHelperApp --packTitle "PoE2 price helper" --packAuthors "PoE2 price helper" \
  --packVersion "$version" --packDir "$built" --mainExe PriceHelper.exe --icon src/PriceHelper.App/app.ico --noPortable --outputDir "$out"
rm -r "$built"
