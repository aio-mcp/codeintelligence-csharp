#!/usr/bin/env bash
set -euo pipefail

if ! command -v aio-mcp >/dev/null 2>&1; then
  echo "aio-mcp was not found. Install the AIO MCP CLI first:" >&2
  echo "  dotnet tool install --global AIO.Core" >&2
  exit 1
fi

script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
repo_root="$(cd "$script_dir/.." && pwd)"
cd "$repo_root"

dotnet build AioMcp.Plugins.CodeIntelligence.CSharp.csproj --configuration Release --nologo
aio-mcp install "$repo_root/bin/Release/net10.0" --grant --trust "$@"
