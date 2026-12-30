#!/usr/bin/env bash
#
# Checks out every repository the solution needs beside this one. The project references are
# relative ('../../KleeneStar.Core/src/…'), so all of them have to lie in one folder.
#
# Usage:  .github/scripts/checkout.sh [branch]
#
# A repository that has a branch of the given name is checked out there, every other one on
# 'develop': a change that spans several repositories is tested as a whole when its branches are
# named alike. The list of repositories comes from the solution.

set -euo pipefail

wanted="${1:-develop}"
repository="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
workspace="$(dirname "$repository")"
organization="https://github.com/kleenestar-project"

mapfile -t siblings < <(grep -o 'Path="\.\./\.\./[^/"]*' "$repository/src/KleeneStar.slnx" | sed 's#.*/##' | sort -u)

if [ "${#siblings[@]}" -eq 0 ]; then
	echo "No sibling repository found in KleeneStar.slnx." >&2
	exit 1
fi

for name in "${siblings[@]}"; do
	if [ -e "$workspace/$name" ]; then
		echo "$workspace/$name exists already." >&2
		exit 1
	fi

	branch=develop

	if [ "$wanted" != develop ] && git ls-remote --exit-code --heads "$organization/$name.git" "refs/heads/$wanted" > /dev/null; then
		branch="$wanted"
	fi

	git clone --quiet --depth 1 --branch "$branch" "$organization/$name.git" "$workspace/$name"
	echo "$name: $branch $(git -C "$workspace/$name" log -1 --format='%h %s')"
done
