#!/usr/bin/env bash
set -eu

# FileAccess needs the original asset in exported Godot builds.
root=${1:-client/assets}
bad=$(find "$root" -name '*.import' -exec grep -L 'importer="keep"' {} +)
missing=$(find "$root" -type f \( -name '*.png' -o -iname '*.jpg' -o -iname '*.jpeg' -o -name '*.ogg' -o -name '*.ttf' \) ! -exec test -e '{}.import' \; -print)
if [ -n "$bad$missing" ]; then
    echo '::error::these assets would be missing from exported builds (set importer="keep" / add a keep .import):'
    printf '%s\n%s\n' "$bad" "$missing"
    exit 1
fi
