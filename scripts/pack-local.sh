#!/usr/bin/env bash
# Packs EasyDotnet.IDE as a dotnet tool into a local NuGet feed, for testing unreleased
# changes from Neovim. The client spawns `dotnet-easydotnet` from PATH (Roslyn start,
# extension-info, the RPC server), so the local build must be installed as the global tool.
#
# Mirrors .github/actions/build-release-assets for the EasyDotnet Roslyn extension only.
# Not bundled: Roslynator analyzers (the client still starts Roslyn, just without them) and
# debugger payloads (netcoredbg, dncdbg, sharpdbg; set `debugger.bin_path` in the client).
#
# Usage: scripts/pack-local.sh [--install] [--feed <dir>]
#   --install      also install/update the global EasyDotnet tool from the local feed
#   --feed <dir>   local feed directory (default: $EASYDOTNET_LOCAL_FEED or ~/.nuget/local-feed)
#
# Each run gets a unique version (<csproj version>-local.<timestamp>), so NuGet's package
# cache never serves a stale build.
#
# Back to the released tool: dotnet tool uninstall -g EasyDotnet && dotnet tool install -g EasyDotnet

set -euo pipefail

feed="${EASYDOTNET_LOCAL_FEED:-$HOME/.nuget/local-feed}"
install=false

while [[ $# -gt 0 ]]; do
  case "$1" in
    --install) install=true; shift ;;
    --feed) feed="$2"; shift 2 ;;
    -h|--help) sed -n '2,18p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) echo "Unknown argument: $1" >&2; exit 1 ;;
  esac
done

repo_root="$(git -C "$(dirname "${BASH_SOURCE[0]}")" rev-parse --show-toplevel)"
cd "$repo_root"

base_version="$(dotnet msbuild EasyDotnet.IDE -getProperty:Version)"
version="${base_version}-local.$(date +%Y%m%d%H%M%S)"
tools_dir="EasyDotnet.IDE/bin/Release/net8.0/Tools/Roslyn"

echo "==> Building Release"
dotnet build -c Release EasyDotnet.RoslynLanguageServices
dotnet build -c Release EasyDotnet.IDE

echo "==> Staging EasyDotnet Roslyn extension"
mkdir -p "$tools_dir/Extensions/EasyDotnet"
cp EasyDotnet.RoslynLanguageServices/bin/Release/net8.0/EasyDotnet.RoslynLanguageServices.dll "$tools_dir/Extensions/EasyDotnet/"

echo "==> Staging empty analyzers folder"
# `roslyn start` fails when this folder is missing (roslynator_enabled and
# easy_dotnet_analyzer_enabled both read it), and NuGet does not pack empty folders.
mkdir -p "$tools_dir/Analyzers"
echo "Roslynator analyzers are not bundled in local builds (scripts/pack-local.sh)." > "$tools_dir/Analyzers/placeholder.txt"

echo "==> Packing EasyDotnet $version into $feed"
mkdir -p "$feed"
dotnet pack ./EasyDotnet.IDE -c Release --no-build -o "$feed" -p:PackageVersion="$version"

install_cmd="dotnet tool update -g EasyDotnet --add-source \"$feed\" --version $version"

if [[ "$install" == true ]]; then
  echo "==> Installing EasyDotnet $version as global tool"
  eval "$install_cmd"
  # `dotnet-easydotnet -v` prints the assembly version, which has no -local suffix
  dotnet tool list -g | grep -i "^easydotnet "
else
  echo
  echo "Packed EasyDotnet $version. Install with:"
  echo "  $install_cmd"
fi
