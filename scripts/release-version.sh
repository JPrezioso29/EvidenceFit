#!/usr/bin/env bash
# Used by .github/workflows/release.yml: checks that a tag such as v0.2.0 (or v0.2.0-beta.1) names the version in
# src/EvidenceFit.Desktop/EvidenceFit.Desktop.csproj and the <ApplicationDisplayVersion> in
# src/EvidenceFit.Android/EvidenceFit.Android.csproj, so a download's name and the app's own version always agree.
# Prints "version=..." and "prerelease=true|false" (GitHub step outputs). Exit code 1 on a mismatch.
set -euo pipefail
tag="${1:?usage: release-version.sh <tag>}"
here="$(cd "$(dirname "$0")" && pwd)"
project="$here/../src/EvidenceFit.Desktop/EvidenceFit.Desktop.csproj"

if [[ ! "$tag" =~ ^v([0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.]+)?)$ ]]; then
  echo "Tag '$tag' is not a version tag like v1.2.3 or v1.2.3-beta.1." >&2
  exit 1
fi
version="${BASH_REMATCH[1]}"
project_version="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$project" | head -n 1 | tr -d '\r')"
if [ "$version" != "$project_version" ]; then
  echo "Tag $tag says $version, but EvidenceFit.Desktop.csproj says <Version>$project_version</Version>. Change one so they match." >&2
  exit 1
fi
android="$here/../src/EvidenceFit.Android/EvidenceFit.Android.csproj"
android_version="$(sed -n 's:.*<ApplicationDisplayVersion>\(.*\)</ApplicationDisplayVersion>.*:\1:p' "$android" | head -n 1 | tr -d '\r')"
if [ "$version" != "$android_version" ]; then
  echo "Tag $tag says $version, but EvidenceFit.Android.csproj says <ApplicationDisplayVersion>$android_version</ApplicationDisplayVersion>. Change it to match, and raise <ApplicationVersion> by one." >&2
  exit 1
fi
echo "version=$version"
if [[ "$version" == *-* ]]; then echo "prerelease=true"; else echo "prerelease=false"; fi
