#!/usr/bin/env bash
# Used by .github/workflows/release.yml: prints the CHANGELOG.md section for one version (the text between
# "## <version>" and the next "## "), which becomes the release notes. Exit code 1 when there is none or it is
# empty, so no release goes out without notes.
set -euo pipefail
version="${1:?usage: release-notes.sh <version>}"
here="$(cd "$(dirname "$0")" && pwd)"
notes="$(awk -v v="$version" '
  /^## / { if (found) exit; split($0, h, " "); if (h[2] == v) { found = 1; next } }
  found { print }
' "$here/../CHANGELOG.md" | tr -d '\r')"
if [ -z "$(echo "$notes" | tr -d '[:space:]')" ]; then
  echo "CHANGELOG.md has no notes under '## $version'. Add them before tagging." >&2
  exit 1
fi
echo "$notes"
