#!/usr/bin/env bash
# ---------------------------------------------------------------------------------------------------------------------
# File:        pack.sh
# Project:     Plugin.Maui.AdvancedPdf
# Created:     2026-12-19
# Author:      Michele Nucci
#
# Copyright (c) 2026 Michele Nucci
# SPDX-License-Identifier: Apache-2.0
#
# Licensed under the Apache License, Version 2.0 (the "License"); you may not use this file except in compliance
# with the License. You may obtain a copy of the License at
#
#     http://www.apache.org/licenses/LICENSE-2.0
#
# Unless required by applicable law or agreed to in writing, software distributed under the License is distributed
# on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the License for
# the specific language governing permissions and limitations under the License.
# ---------------------------------------------------------------------------------------------------------------------

# Builds, tests and packs the library into ./artifacts, as the release workflow does.
#
#   scripts/pack.sh            version of the project file (Plugin.Maui.AdvancedPdf.csproj)
#   scripts/pack.sh 0.1.0      a given version (the release uses the tag: v0.1.0 -> 0.1.0)
#
# On macOS with the .NET SDK of global.json, the MAUI workload and Xcode (for the iOS and Mac Catalyst targets). The
# Windows targets are built too (EnableWindowsTargeting), without the PRI file that only Windows makes.
set -euo pipefail

cd "$(dirname "$0")/.."
VERSION_ARG=()
if [[ $# -gt 0 ]]; then
  VERSION_ARG=("-p:Version=$1")
fi

rm -rf artifacts
dotnet restore src/Plugin.Maui.AdvancedPdf
dotnet restore tests/Plugin.Maui.AdvancedPdf.Tests
dotnet test tests/Plugin.Maui.AdvancedPdf.Tests -c Release --no-restore
dotnet pack src/Plugin.Maui.AdvancedPdf -c Release --no-restore -o artifacts ${VERSION_ARG[@]+"${VERSION_ARG[@]}"}

echo
echo "Packages:"
ls -1 artifacts
echo
echo "Try it in an app before publishing:"
echo "  dotnet nuget add source $(pwd)/artifacts --name pdf-local"
