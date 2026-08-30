#!/usr/bin/env python3
"""Validate release metadata without loading any Cities: Skylines II assemblies."""

from __future__ import annotations

import re
import struct
import sys
import xml.etree.ElementTree as ET
import zlib
from pathlib import Path


REPOSITORY_ROOT = Path(__file__).resolve().parent.parent
PROJECT_FILE = REPOSITORY_ROOT / "src/TaxiStandOrganizer/TaxiStandOrganizer.csproj"
MOD_FILE = REPOSITORY_ROOT / "src/TaxiStandOrganizer/Mod.cs"
PUBLISH_FILE = REPOSITORY_ROOT / "src/TaxiStandOrganizer/Properties/PublishConfiguration.xml"


def fail(message: str) -> None:
    print(message, file=sys.stderr)
    raise SystemExit(1)


def required_text(parent: ET.Element, name: str) -> str:
    element = parent.find(f".//{name}")
    if element is None or not element.text or not element.text.strip():
        fail(f"{name} is missing from {PROJECT_FILE.name}.")
    return element.text.strip()


def required_value(parent: ET.Element, name: str, *, allow_empty: bool = False) -> str:
    element = parent.find(name)
    if element is None or "Value" not in element.attrib:
        fail(f"{name} Value is missing from {PUBLISH_FILE.name}.")
    value = element.attrib["Value"].strip()
    if not allow_empty and not value:
        fail(f"{name} Value is empty in {PUBLISH_FILE.name}.")
    return value


def validate_png(path: Path) -> tuple[int, int]:
    try:
        content = path.read_bytes()
    except OSError as exception:
        fail(f"Could not read thumbnail {path}: {exception}")

    signature = b"\x89PNG\r\n\x1a\n"
    if not content.startswith(signature):
        fail(f"Thumbnail is not a valid PNG: {path}")

    forbidden_metadata = {b"eXIf", b"iTXt", b"tEXt", b"zTXt"}
    position = len(signature)
    width = height = 0
    saw_header = saw_image_data = saw_end = False

    while position < len(content):
        if len(content) - position < 12:
            fail(f"Thumbnail has a truncated PNG chunk at byte {position}: {path}")

        length = struct.unpack(">I", content[position : position + 4])[0]
        chunk_type = content[position + 4 : position + 8]
        chunk_end = position + 12 + length
        if chunk_end > len(content):
            fail(f"Thumbnail has an invalid PNG chunk length at byte {position}: {path}")

        chunk_data = content[position + 8 : position + 8 + length]
        stored_crc = struct.unpack(">I", content[position + 8 + length : chunk_end])[0]
        calculated_crc = zlib.crc32(chunk_type + chunk_data) & 0xFFFFFFFF
        if stored_crc != calculated_crc:
            fail(f"Thumbnail PNG chunk {chunk_type!r} has an invalid CRC: {path}")

        if chunk_type in forbidden_metadata:
            fail(
                f"Thumbnail contains embedded {chunk_type.decode('ascii')} metadata; "
                "strip metadata before publication."
            )

        if chunk_type == b"IHDR":
            if saw_header or position != len(signature) or length != 13:
                fail(f"Thumbnail has an invalid IHDR chunk: {path}")
            width, height = struct.unpack(">II", chunk_data[:8])
            saw_header = True
        elif chunk_type == b"IDAT":
            if not saw_header or saw_end:
                fail(f"Thumbnail has IDAT chunks in an invalid order: {path}")
            saw_image_data = True
        elif chunk_type == b"IEND":
            if length != 0 or not saw_image_data:
                fail(f"Thumbnail has an invalid IEND chunk: {path}")
            saw_end = True
            if chunk_end != len(content):
                fail(f"Thumbnail contains data after IEND: {path}")

        position = chunk_end

    if not (saw_header and saw_image_data and saw_end):
        fail(f"Thumbnail is missing required PNG chunks: {path}")

    return width, height


def main() -> None:
    try:
        project = ET.parse(PROJECT_FILE).getroot()
        publish = ET.parse(PUBLISH_FILE).getroot()
    except (OSError, ET.ParseError) as exception:
        fail(f"Could not parse release metadata: {exception}")

    project_version = required_text(project, "Version")
    assembly_version = required_text(project, "AssemblyVersion")
    file_version = required_text(project, "FileVersion")
    game_version = required_text(project, "CitiesSkylinesGameVersion")
    repository_url = required_text(project, "RepositoryUrl")

    if not re.fullmatch(
        r"(?:0|[1-9]\d*)\.(?:0|[1-9]\d*)\.(?:0|[1-9]\d*)",
        project_version,
    ):
        fail(f"Project version is not a three-part semantic version: {project_version}")
    if assembly_version != f"{project_version}.0" or file_version != assembly_version:
        fail("AssemblyVersion and FileVersion must equal the project version plus .0.")
    if not re.fullmatch(r"\d+\.\d+\.\d+f\d+", game_version):
        fail(f"CitiesSkylinesGameVersion has an unexpected format: {game_version}")
    if repository_url != "https://github.com/ScaredBow/TaxiStandOrganizer":
        fail(f"Unexpected RepositoryUrl: {repository_url}")

    mod_source = MOD_FILE.read_text(encoding="utf-8")
    version_match = re.search(r'public const string Version\s*=\s*"([^"]+)";', mod_source)
    if version_match is None or version_match.group(1) != project_version:
        fail(f"Mod.cs version does not match project version {project_version}.")

    if required_value(publish, "ModVersion") != project_version:
        fail(f"PublishConfiguration.xml mod version does not match {project_version}.")
    if required_value(publish, "GameVersion") != game_version:
        fail(f"PublishConfiguration.xml game version does not match {game_version}.")

    for field in (
        "DisplayName",
        "ShortDescription",
        "Thumbnail",
        "Tag",
        "ChangeLog",
        "AccessLevel",
    ):
        required_value(publish, field)
    required_value(publish, "ModId", allow_empty=True)

    long_description = publish.find("LongDescription")
    if long_description is None or not "".join(long_description.itertext()).strip():
        fail("LongDescription is empty in PublishConfiguration.xml.")

    thumbnail_relative = required_value(publish, "Thumbnail").replace("\\", "/")
    thumbnail = PROJECT_FILE.parent / thumbnail_relative
    try:
        thumbnail.resolve().relative_to(PROJECT_FILE.parent.resolve())
    except ValueError:
        fail("Thumbnail must stay inside the mod project directory.")
    if not thumbnail.is_file():
        fail(f"Configured thumbnail does not exist: {thumbnail}")

    width, height = validate_png(thumbnail)
    if width != height or width < 256 or width > 4096:
        fail(f"Thumbnail must be a square PNG between 256 and 4096 pixels; got {width}x{height}.")

    print(
        "Release metadata is consistent: "
        f"mod {project_version}, game target {game_version}, thumbnail {width}x{height}, "
        f"access {required_value(publish, 'AccessLevel')}."
    )


if __name__ == "__main__":
    main()
