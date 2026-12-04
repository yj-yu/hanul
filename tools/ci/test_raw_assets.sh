#!/usr/bin/env bash
set -eu

checker=$(dirname "$0")/check_raw_assets.sh
root=$(mktemp -d)
trap 'rm -rf "$root"' EXIT
mkdir "$root/travel vistas"

# Empty tree and valid raw assets must pass.
bash "$checker" "$root"
for ext in png jpg jpeg JPG ogg ttf; do
    asset="$root/travel vistas/fixture.$ext"
    touch "$asset"
    printf '[remap]\n\nimporter="keep"\n' > "$asset.import"
done
bash "$checker" "$root"

expect_failure() {
    if output=$(bash "$checker" "$root"); then
        echo "Expected a failure for $1" >&2
        exit 1
    fi
    grep -F -- "$1" <<< "$output" >/dev/null
}

# Missing sidecars, including both JPEG spellings, must fail with the path.
for ext in png jpg jpeg JPG ogg ttf; do
    asset="$root/travel vistas/fixture.$ext"
    rm "$asset.import"
    expect_failure "$asset"
    printf '[remap]\n\nimporter="keep"\n' > "$asset.import"
done

asset="$root/travel vistas/fixture.jpg"
printf '[remap]\n\nimporter="texture"\n' > "$asset.import"
expect_failure "$asset.import"
printf '[remap]\n\nimporter="keep"\n' > "$asset.import"
bash "$checker" "$root"
echo 'Raw asset checks passed (10 cases).'
