#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT="$ROOT_DIR/src/CineDex.Cli/CineDex.Cli.csproj"
OUT_ROOT="$ROOT_DIR/artifacts"
PUBLISH_ROOT="$OUT_ROOT/publish"
PACKAGE_ROOT="$OUT_ROOT/packages"

RIDS=(
  "linux-x64"
  "win-x64"
)

if ! command -v dotnet >/dev/null 2>&1; then
  echo "dotnet SDK is required but was not found in PATH." >&2
  exit 1
fi

# Required example files (no fallback to non-example files).
required_examples=(
  "$ROOT_DIR/settings.example.json"
  "$ROOT_DIR/assets/templates/movie-template.example.md"
  "$ROOT_DIR/assets/templates/top-movies-template.example.md"
  "$ROOT_DIR/config/scrapers/imdb-xpaths.json"
  "$ROOT_DIR/src/CineDex.Cli/README.md"
)

for file in "${required_examples[@]}"; do
  if [[ ! -f "$file" ]]; then
    echo "Missing required example file: $file" >&2
    exit 1
  fi
done

mkdir -p "$PUBLISH_ROOT" "$PACKAGE_ROOT"

for rid in "${RIDS[@]}"; do
  echo "==> Publishing for $rid"

  publish_dir="$PUBLISH_ROOT/$rid"
  package_dir="$PACKAGE_ROOT/CineDex-$rid"

  rm -rf "$publish_dir" "$package_dir"

  dotnet publish "$PROJECT" \
    -c Release \
    -r "$rid" \
    --self-contained true \
    -p:PublishSingleFile=true \
    -p:PublishTrimmed=false \
    -o "$publish_dir"

  mkdir -p "$package_dir"
  cp -a "$publish_dir/." "$package_dir/"

  # Include config and only required template examples for first-run.
  cp -a "$ROOT_DIR/config" "$package_dir/"
  cp "$ROOT_DIR/src/CineDex.Cli/README.md" "$package_dir/README.md"

  cp "$ROOT_DIR/settings.example.json" "$package_dir/settings.example.json"

  mkdir -p "$package_dir/assets/templates"
  cp "$ROOT_DIR/assets/templates/movie-template.example.md" "$package_dir/assets/templates/movie-template.example.md"
  cp "$ROOT_DIR/assets/templates/top-movies-template.example.md" "$package_dir/assets/templates/top-movies-template.example.md"

  # Validate package content before archiving.
  package_required=(
    "$package_dir/README.md"
    "$package_dir/settings.example.json"
    "$package_dir/assets/templates/movie-template.example.md"
    "$package_dir/assets/templates/top-movies-template.example.md"
  )
  for file in "${package_required[@]}"; do
    if [[ ! -f "$file" ]]; then
      echo "Packaging error: expected file missing: $file" >&2
      exit 1
    fi
  done

done

echo "==> Creating archives"
(
  cd "$PACKAGE_ROOT"
  for rid in "${RIDS[@]}"; do
    dir="CineDex-$rid"
    tar -czf "$dir.tar.gz" "$dir"
    if command -v zip >/dev/null 2>&1; then
      rm -f "$dir.zip"
      zip -qr "$dir.zip" "$dir"
    fi
  done
)

echo "Release artifacts are ready under: $PACKAGE_ROOT"
