#!/usr/bin/env bash
# Installs what Greek AI Flow needs on a fresh Ubuntu machine (as root) and sets the commit author.
# PyTorch comes from PyPI: its CPU index redirects to a host the cloud machine may not reach.
set -e
cd "$(dirname "$0")/.."
if ! command -v dotnet > /dev/null; then
    apt-get update -qq && apt-get install -y -qq dotnet-sdk-10.0
fi
pip install -q torch numpy matplotlib mwparserfromhell pytest
git config user.name Joji228
git config user.email Joji228@users.noreply.github.com
# GreekReFlow, for the head-to-head benchmark (tests/GreekReFlowBench expects it here).
[ -d ../joji228/greekreflow ] || git clone -q --depth 1 https://github.com/Joji228/GreekReFlow ../joji228/greekreflow
python3 -m pytest -q tests
echo "setup done"
