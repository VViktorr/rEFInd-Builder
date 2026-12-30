#!/usr/bin/env bash
set -euo pipefail

repo_root="$(cd "$(dirname "$0")/../.." && pwd)"
temp_dir="$(mktemp -d)"
trap 'rm -rf "$temp_dir"' EXIT

cc \
  -std=c11 \
  -O2 \
  -Wall -Wextra -Werror -Wpedantic \
  -fsanitize=address,undefined \
  -fno-omit-frame-pointer \
  -fno-pie -no-pie \
  -pthread \
  -I"$repo_root/firmware/patriot63" \
  "$repo_root/firmware/patriot63/patriot63_runtime.c" \
  "$repo_root/tests/patriot63/patriot63_runtime_tests.c" \
  -o "$temp_dir/patriot63-runtime-tests"

ASAN_OPTIONS=detect_leaks=0 "$temp_dir/patriot63-runtime-tests"
