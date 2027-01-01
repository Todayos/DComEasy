#!/usr/bin/env bash
set -euo pipefail

repo_root=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd -P)
temp_root="$repo_root/artifacts"
mkdir -p -- "$temp_root"
test_root=$(mktemp -d "$temp_root/DComEasy.InstallerArgumentsTests.XXXXXXXX")
cleanup() {
    rm -r -- "$test_root"
}
trap cleanup EXIT

script="$repo_root/scripts/build-installer.sh"
expect_failure() {
    local expected=$1
    shift
    if "$@" >"$test_root/stdout.txt" 2>"$test_root/stderr.txt"; then
        printf 'Expected installer build to reject: %s\n' "$expected" >&2
        exit 1
    fi
    if [[ $(<"$test_root/stderr.txt") != *"$expected"* ]]; then
        printf 'Unexpected installer build error for %s: %s\n' "$expected" "$(<"$test_root/stderr.txt")" >&2
        exit 1
    fi
}

expect_failure 用法 bash "$script" --unexpected
expect_failure makensis env DCOMEASY_MAKENSIS="$test_root/missing-makensis" \
    bash "$script"
printf 'Installer build argument tests passed\n'
