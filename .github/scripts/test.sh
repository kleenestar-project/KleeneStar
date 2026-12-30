#!/usr/bin/env bash
#
# Runs every test project of KleeneStar.slnx and fails when one test fails.
#
# The projects are executed directly instead of through 'dotnet test', whose VSTest host does not
# start them. The list comes from the solution, so a new test project is run without a change here;
# one that was not built counts as a failure rather than being left out in silence.
#
# Usage:  .github/scripts/test.sh [configuration] [results folder]
#
#   TEST_JOBS     test projects running beside each other (default: 3)
#   TEST_TIMEOUT  seconds one project may take before it is stopped (default: 1500)

set -uo pipefail

configuration="${1:-Debug}"
source_folder="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../src" && pwd)"
solution="$source_folder/KleeneStar.slnx"
results="${2:-$source_folder/TestResults/ci}"
jobs="${TEST_JOBS:-3}"
limit="${TEST_TIMEOUT:-1500}"

mkdir -p "$results"
results="$(cd "$results" && pwd)"
rm -f "$results"/*.trx "$results"/*.log "$results"/*.exit

mapfile -t projects < <(sed -n 's/.*Path="\([^"]*\.Test\.csproj\)".*/\1/p' "$solution" | tr -d '\r')

if [ "${#projects[@]}" -eq 0 ]; then
	echo "No test project found in $solution." >&2
	exit 1
fi

# Runs one project; its output and its exit code end up beside the report.
run() {
	local project="$1" name folder assembly code
	name="$(basename "$project" .csproj)"
	folder="$source_folder/$(dirname "$project")/bin/$configuration/net11.0"
	assembly="$folder/$name.dll"

	if [ ! -f "$assembly" ]; then
		echo "$assembly is missing: the project was not built." > "$results/$name.log"
		code=127
	else
		(cd "$folder" && timeout "$limit" dotnet "$name.dll" -noLogo -noColor -noAutoReporters \
			-trx "$results/$name.trx") > "$results/$name.log" 2>&1 < /dev/null
		code=$?
	fi

	echo "$code" > "$results/$name.exit"
	echo "$([ "$code" -eq 0 ] && echo passed || echo "FAILED ($code)")  $name"
}

for project in "${projects[@]}"; do
	while [ "$(jobs -rp | wc -l)" -ge "$jobs" ]; do
		wait -n
	done
	run "$project" &
done
wait

# --- report -------------------------------------------------------------------

summary="$results/summary.md"
failed=0
total=0

{
	echo "## Tests ($configuration)"
	echo
	echo "|Project|Result|Total|Failed|Skipped|Seconds"
	echo "|-------|------|----:|-----:|------:|------:"
} > "$summary"

for project in "${projects[@]}"; do
	name="$(basename "$project" .csproj)"
	code="$(cat "$results/$name.exit" 2>/dev/null || echo 1)"
	line="$(grep -E 'Total: [0-9]+, Errors: ' "$results/$name.log" | tail -n 1)"
	number() { sed -n "s/.*$1: \([0-9.,]*[0-9]\).*/\1/p" <<< "$line"; }
	count="$(number Total)"

	# a run that found no test proves nothing
	if [ "$code" -ne 0 ] || [ "${count:-0}" -eq 0 ]; then
		result="failed"
		failed=$((failed + 1))
	else
		result="passed"
	fi

	total=$((total + ${count:-0}))
	echo "|$name|$result|${count:-0}|$(number Failed)|$(number Skipped)|$(number Time)" >> "$summary"

	if [ "$result" = failed ]; then
		echo
		echo "=== $name (exit code $code) ==="
		if grep -q '\[FAIL\]' "$results/$name.log"; then
			grep -A 25 '\[FAIL\]' "$results/$name.log" | head -n 400
		else
			tail -n 60 "$results/$name.log"
		fi
	fi
done

echo >> "$summary"
echo "$total tests in ${#projects[@]} projects, $failed projects failed." >> "$summary"

echo
cat "$summary"

if [ -n "${GITHUB_STEP_SUMMARY:-}" ]; then
	cat "$summary" >> "$GITHUB_STEP_SUMMARY"
fi

[ "$failed" -eq 0 ]
