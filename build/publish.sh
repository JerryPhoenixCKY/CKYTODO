#!/usr/bin/env bash
set -euo pipefail
[[ "$GITHUB_REPOSITORY" == JerryPhoenixCKY/CKYTODO && "$GITHUB_REF" == refs/heads/main ]]
[[ "$GITHUB_EVENT_NAME" == push || "$GITHUB_EVENT_NAME" == workflow_dispatch ]]
[[ "$VERSION" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ && "$(git rev-parse HEAD)" == "$GITHUB_SHA" ]]
tag="v$VERSION"
api="repos/$GITHUB_REPOSITORY/releases"
files=(CKYTODO-Setup.msi CKYTODO.exe CKYTODO-macOS-universal.dmg)
out="$RUNNER_TEMP/packages"
(
  cd "$out"
  sha256sum --check CKYTODO-macOS-universal.dmg.sha256
  sha256sum "${files[@]}" > SHA256SUMS.txt
)
files+=(SHA256SUMS.txt)

node build/release.cjs prepare
git add -- README.md README.en.md Planner.cs build/app.manifest mac/Info.plist
git config user.name 'github-actions[bot]'
git config user.email '41898282+github-actions[bot]@users.noreply.github.com'
git fetch origin main --tags
tip=$(git rev-parse origin/main)
# Only resume a tag containing exactly the files prepared by this same run.
if git rev-parse -q --verify "refs/tags/$tag" >/dev/null; then
  [[ "$tip" == "$(git rev-parse "$tag^{commit}")" && "$(git rev-parse "$tip^")" == "$GITHUB_SHA" ]]
  git diff --cached --quiet "$tip" --
elif [[ "$tip" != "$GITHUB_SHA" ]]; then
  echo "A newer push to main will build the combined changes."
  exit 0
fi

# A retry may continue its own draft. Never replace assets in a public release.
prior=$(gh api "$api?per_page=100" | jq -c --arg tag "$tag" '.[] | select(.tag_name==$tag)')
if [[ -n "$prior" ]]; then
  if [[ "$(jq -r .draft <<<"$prior")" != true ]]; then
    [[ "$tip" == "$(git rev-parse "$tag^{commit}")" ]]
    echo "$tag has already been published."
    exit 0
  fi
  [[ "$(jq -r .target_commitish <<<"$prior")" == "$GITHUB_SHA" ]]
  id=$(jq -r .id <<<"$prior")
else
  id=$(gh api "$api" -f tag_name="$tag" -f target_commitish="$GITHUB_SHA" -F draft=true \
    -f name="$(cat "$RUNNER_TEMP/title.txt")" -F body="@$RUNNER_TEMP/notes.md" --jq .id)
fi
[[ "$id" =~ ^[0-9]+$ ]]
for file in "${files[@]}"; do
  hash=$(sha256sum "$out/$file" | cut -d' ' -f1)
  digest=$(jq -r --arg file "$file" '.assets[] | select(.name==$file) | .digest' <<<"$prior")
  if [[ -z "$digest" ]]; then
    digest=$(gh api -X POST "https://uploads.github.com/$api/$id/assets?name=$file" \
      --input "$out/$file" -H "Content-Type: application/octet-stream" --jq .digest)
  fi
  [[ "$digest" == "sha256:$hash" ]] || { echo "Uploaded digest mismatch for $file"; exit 1; }
done
gh api "$api/$id" | jq -e '.draft and (.assets | length==4 and all(.state=="uploaded"))'
if [[ "$tip" == "$GITHUB_SHA" ]]; then
  git commit -m "Release $tag with bilingual guides and verified downloads"
  git tag "$tag"
  git push --atomic origin HEAD:refs/heads/main "refs/tags/$tag"
fi
gh api -X PATCH "$api/$id" -F draft=false -f make_latest=true -f target_commitish="$(git rev-parse "$tag^{commit}")" --jq .html_url
[[ "$(gh api "$api/latest" --jq .tag_name)" == "$tag" ]]
