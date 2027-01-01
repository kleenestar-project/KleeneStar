#!/usr/bin/env bash
#
# Provides the WebExpress packages the projects ask for. A version that is on nuget.org is restored
# from there; one that is not published yet is built from the sources of the framework (branch
# 'develop') into the folder '.webexpress/feed' of the workspace, which a 'nuget.config' beside the
# repositories adds to the package sources.
#
# Usage:  .github/scripts/webexpress.sh

set -euo pipefail

repository="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
workspace="$(dirname "$repository")"
sources="https://github.com/ReneSchwarzer"
# in the order they depend on each other
packages=(WebExpress.WebCore WebExpress.WebIndex WebExpress.WebUI WebExpress.WebApp)

version="$(sed -n 's/.*"WebExpress\.WebApp" Version="\([^"]*\)".*/\1/p' "$repository/src/KleeneStar/KleeneStar.csproj" | head -n 1)"

if [ -z "$version" ]; then
	echo "KleeneStar.csproj names no version of WebExpress.WebApp." >&2
	exit 1
fi

published=1

for package in "${packages[@]}"; do
	index="https://api.nuget.org/v3-flatcontainer/$(tr '[:upper:]' '[:lower:]' <<< "$package")/index.json"
	curl -fsSL --retry 3 "$index" | grep -q "\"$version\"" || published=0
done

if [ "$published" = 1 ]; then
	echo "WebExpress $version comes from nuget.org."
	exit 0
fi

echo "WebExpress $version is not on nuget.org; building it from the sources."

folder="$workspace/.webexpress"
feed="$folder/feed"
mkdir -p "$feed"
# MSBuild wants a path of Windows there
output="$(cygpath -m "$feed" 2> /dev/null || echo "$feed")"

cat > "$workspace/nuget.config" <<CONFIG
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3" />
    <add key="WebExpress" value=".webexpress/feed" />
  </packageSources>
</configuration>
CONFIG

for package in "${packages[@]}"; do
	rm -rf "${folder:?}/$package"
	git clone --quiet --depth 1 --branch develop "$sources/$package.git" "$folder/$package"
	project="$folder/$package/src/$package/$package.csproj"

	if ! grep -q "<Version>$version</Version>" "$project"; then
		echo "The sources of $package carry another version than $version:" >&2
		grep '<Version>' "$project" >&2
		exit 1
	fi

	echo "$package: $(git -C "$folder/$package" log -1 --format='%h %s')"
	# The build itself writes the package (GeneratePackageOnBuild), which is why 'dotnet pack' finds
	# nothing built. Debug: the Release build of the framework also writes a bill of materials
	dotnet build "$project" --configuration Debug -p:PackageOutputPath="$output" -v quiet -nologo -clp:ErrorsOnly
done

ls "$feed"
