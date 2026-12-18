#!/usr/bin/env bash
set -e
cd "$(dirname "$0")"
npx --yes newman run postman-collection.json "$@"
