#!/usr/bin/env bash
# Sign a release without storing a keystore or its credentials in the checkout.
set -euo pipefail
: "${HANUL_KEYSTORE:?Set the path to the Android release keystore}"
: "${HANUL_KEY_PASSWORD_FILE:?Set the path to its private password file}"
: "${HANUL_KEY_ALIAS:?Set the release key alias}"
if [[ $# != 2 || ! -f "$1" || "$1" == "$2" || -e "$2" ]]; then
    echo 'Usage: sign-android.sh unsigned-arm64.apk new-output.apk' >&2
    exit 2
fi
work=$(mktemp -d)
trap 'rm -f "$work"/{aligned,signed}.apk{,.idsig}; rmdir "$work"' EXIT
zipalign -P 16 -f 4 "$1" "$work/aligned.apk"
apksigner sign --ks "$HANUL_KEYSTORE" --ks-pass "file:$HANUL_KEY_PASSWORD_FILE" \
    --ks-key-alias "$HANUL_KEY_ALIAS" --v4-signing-enabled false \
    --out "$work/signed.apk" "$work/aligned.apk"
zipalign -c -P 16 4 "$work/signed.apk"
apksigner verify --verbose --print-certs "$work/signed.apk"
mv "$work/signed.apk" "$2"
