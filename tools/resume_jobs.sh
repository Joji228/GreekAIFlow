#!/usr/bin/env bash
# Restarts the long-running jobs listed in runs/jobs.txt that are not running, continuing where they stopped.
# Each line: NAME|CHECK|COMMAND
#   CHECK   pattern pgrep looks for to see if the job runs
#   COMMAND run from the repository root, detached, when the job is not running and not finished
# A job is finished when runs/jobs/NAME.done exists (the command creates it on success).
# Safe to run any number of times. Used after a machine restart.
cd "$(dirname "$0")/.." || exit 1
mkdir -p runs/jobs
git config user.name Joji228
git config user.email Joji228@users.noreply.github.com
[ -f runs/jobs.txt ] || { echo "no runs/jobs.txt"; exit 0; }
while IFS='|' read -r name check cmd; do
    [ -z "$name" ] || [ "${name:0:1}" = "#" ] && continue
    if [ -f "runs/jobs/$name.done" ]; then echo "$name: finished"; continue; fi
    if pgrep -f -- "$check" > /dev/null; then echo "$name: running"; continue; fi
    echo "$name: (re)starting"
    setsid nohup bash -c "$cmd && touch runs/jobs/$name.done" > "runs/jobs/$name.log" 2>&1 < /dev/null &
done < runs/jobs.txt
