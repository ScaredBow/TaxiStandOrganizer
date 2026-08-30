#!/usr/bin/env bash
set -euo pipefail

repository_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
project_file="$repository_root/src/TaxiStandOrganizer/TaxiStandOrganizer.csproj"
mod_file="$repository_root/src/TaxiStandOrganizer/Mod.cs"
publish_file="$repository_root/src/TaxiStandOrganizer/Properties/PublishConfiguration.xml"

project_version="$(sed -n 's:.*<Version>\([^<]*\)</Version>.*:\1:p' "$project_file" | head -n 1)"
game_version="$(sed -n 's:.*<CitiesSkylinesGameVersion>\([^<]*\)</CitiesSkylinesGameVersion>.*:\1:p' "$project_file" | head -n 1)"

if [[ -z "$project_version" || -z "$game_version" ]]; then
  echo "Version metadata is missing from TaxiStandOrganizer.csproj." >&2
  exit 1
fi

grep -Fq "public const string Version = \"$project_version\";" "$mod_file" || {
  echo "Mod.cs version does not match project version $project_version." >&2
  exit 1
}

grep -Fq "<ModVersion Value=\"$project_version\" />" "$publish_file" || {
  echo "PublishConfiguration.xml mod version does not match $project_version." >&2
  exit 1
}

grep -Fq "<GameVersion Value=\"$game_version\" />" "$publish_file" || {
  echo "PublishConfiguration.xml game version does not match $game_version." >&2
  exit 1
}

echo "Version metadata is consistent: mod $project_version, game target $game_version."
