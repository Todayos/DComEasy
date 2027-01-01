#!/usr/bin/env bash
set -euo pipefail

script="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)/scripts/publish-win-x86.sh"

expect_failure() {
    local expected="$1"
    shift
    local output
    if output="$(bash "$script" "$@" 2>&1)"; then
        echo "Expected publish to reject arguments: $*" >&2
        exit 1
    fi
    if [[ "$output" != *"$expected"* ]]; then
        echo "Expected '$expected', got: $output" >&2
        exit 1
    fi
}

expect_failure '用法' --unexpected

echo 'Publish shell argument tests passed'
