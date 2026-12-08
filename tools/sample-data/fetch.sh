#!/usr/bin/env bash
# Downloads public MDF sample files (real measurement data) used by the RealData tests.
# The files are not part of this repository (third-party content); they are fetched from
# pinned commits and verified by SHA-256.
#
#   tools/sample-data/fetch.sh [target-dir]      (default: $MDF_SAMPLE_DATA or ./sample-data)
#
# Then run the tests with MDF_SAMPLE_DATA=<target-dir> dotnet test
set -euo pipefail

TARGET="${1:-${MDF_SAMPLE_DATA:-sample-data}}"
mkdir -p "$TARGET"

# CSS Electronics CANedge sample logs (MIT License): https://github.com/CSS-Electronics/api-examples
CSS="https://raw.githubusercontent.com/CSS-Electronics/api-examples/4fbd1198ef077dd84359497b69165f036dae7c1a/examples"
# mdfr test file (GPL-3.0): https://github.com/ratal/mdfr
MDFR="https://raw.githubusercontent.com/ratal/mdfr/138404734b27ebbf01a1b4ae2a978a7277bb6cf9/test_files"
# asammdf test resources (LGPL-3.0): https://github.com/danielhrisca/asammdf
ASAMMDF="https://raw.githubusercontent.com/danielhrisca/asammdf/8491873b5fe8128c2f752c3b7d1df6ec696e541f/test/asammdf/gui/resources"

# target name | url | sha256
FILES=(
  "canedge/fw-01-09_00000001.MF4|$CSS/other/sample-data/fw-01-09/00000001.MF4|9fa12b9f80356a7528f98329e4c9c07030b774086158380918f6fba96def87cf"
  "canedge/94C49784_00000002.MF4|$CSS/data-processing/LOG/94C49784/00000005/00000002.MF4|02c67ed7156e21339467c4ec43277c0854446e26bacba9e8e5945089f5665fea"
  "canedge/3BA199E2_00000005-60FEB5A8.MF4|$CSS/other/matlab-basics/LOG_datastore/3BA199E2/00000164/00000005-60FEB5A8.MF4|c2e0738d4f474bf25d77b9a74793cd8efaf22a872d87c4b8c2c07a538ef3d424"
  "canedge/17BD1DB7_00000170.MF4|$CSS/data-processing/LOG/17BD1DB7/00000006/00000170.MF4|01a5a7457d552f368b8326b6c1d236644a559614da0efb80a8ab7eb93a4a967a"
  "asammdf/ASAP2_Demo_V171.mf4|$ASAMMDF/ASAP2_Demo_V171.mf4|40bb473c464f4ec6eda5f6dfc503b7695f3440031553c89f135298e0b0192be9"
  "mdfr/test_mdf3.mdf.zip|$MDFR/test_mdf3.mdf.zip|2d393d21f71cfb1c82f58cad8756a0dc3d2c5269be86f2ba5b0bbba2a2740ad3"
)

sha256() { if command -v sha256sum >/dev/null; then sha256sum "$1" | cut -d' ' -f1; else shasum -a 256 "$1" | cut -d' ' -f1; fi; }

for entry in "${FILES[@]}"; do
  IFS='|' read -r name url hash <<<"$entry"
  file="$TARGET/$name"
  if [ -f "$file" ] && [ "$(sha256 "$file")" = "$hash" ]; then
    continue
  fi
  mkdir -p "$(dirname "$file")"
  echo "Downloading $name"
  curl -fsSL --retry 3 -o "$file.tmp" "$url"
  actual="$(sha256 "$file.tmp")"
  if [ "$actual" != "$hash" ]; then
    echo "Checksum mismatch for $name: $actual" >&2
    rm -f "$file.tmp"
    exit 1
  fi
  mv "$file.tmp" "$file"
done

if [ ! -f "$TARGET/mdfr/test_mdf3.mdf" ]; then
  unzip -q -o "$TARGET/mdfr/test_mdf3.mdf.zip" -d "$TARGET/mdfr"
fi

echo "Sample data ready in $TARGET"
