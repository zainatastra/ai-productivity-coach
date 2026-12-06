#!/usr/bin/env bash
# Builds midrange-ui-polish-<version>.zip. The bundled CSS is a copy of
# midrange-ui-css/polish.css (the offline fallback).
set -euo pipefail
cd "$(dirname "$0")"

version=$(grep -m1 "Version:" midrange-ui-polish/midrange-ui-polish.php | sed 's/.*Version: *//')
mkdir -p midrange-ui-polish/assets
cp midrange-ui-css/polish.css midrange-ui-polish/assets/polish.css

zip="midrange-ui-polish-${version}.zip"
rm -f midrange-ui-polish-*.zip
zip -qr "$zip" midrange-ui-polish -x "*.DS_Store"
echo "Built $zip"
