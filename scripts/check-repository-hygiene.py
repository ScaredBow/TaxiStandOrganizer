#!/usr/bin/env python3
"""Check required source-release files and common prohibited artifacts."""

from __future__ import annotations

import json
import re
import subprocess
import sys
import xml.etree.ElementTree as ET
from pathlib import Path


REPOSITORY_ROOT = Path(__file__).resolve().parent.parent
REQUIRED_FILES = {
    ".editorconfig",
    ".gitattributes",
    ".github/ISSUE_TEMPLATE/bug_report.yml",
    ".github/ISSUE_TEMPLATE/compatibility_report.yml",
    ".github/ISSUE_TEMPLATE/config.yml",
    ".github/ISSUE_TEMPLATE/feature_request.yml",
    ".github/pull_request_template.md",
    ".github/workflows/policy-tests.yml",
    "CHANGELOG.md",
    "CONTRIBUTING.md",
    "LICENSE",
    "NOTICE.md",
    "README.md",
    "SECURITY.md",
    "SUPPORT.md",
    "docs/ARTWORK.md",
    "docs/API_EVIDENCE.md",
    "docs/BUILDING.md",
    "docs/COMPATIBILITY.md",
    "docs/DESIGN.md",
    "docs/PRODUCTION_READINESS.md",
    "docs/RELEASE_EVIDENCE.md",
    "docs/RELEASING.md",
    "docs/TESTING.md",
    "docs/TROUBLESHOOTING.md",
    "scripts/check-doc-links.py",
    "scripts/check-metadata.py",
    "scripts/check-metadata.sh",
    "scripts/check-repository-hygiene.py",
    "evidence/acceptance-matrix.definition.json",
    "evidence/acceptance-matrix.schema.json",
    "evidence/acceptance-matrix.template.json",
    "src/TaxiStandOrganizer/Properties/PublishConfiguration.xml",
    "tests/TaxiStandOrganizer.ReleaseEvidence.Tests/Program.cs",
    "tests/TaxiStandOrganizer.ReleaseEvidence.Tests/TaxiStandOrganizer.ReleaseEvidence.Tests.csproj",
    "tools/TaxiStandOrganizer.ReleaseEvidence/Program.cs",
    "tools/TaxiStandOrganizer.ReleaseEvidence/TaxiStandOrganizer.ReleaseEvidence.csproj",
}
FORBIDDEN_DIRECTORIES = {"bin", "obj", ".vs", "artifacts", "TestResults", "coverage"}
FORBIDDEN_SUFFIXES = {
    ".7z",
    ".bundle",
    ".cok",
    ".crash",
    ".crp",
    ".dll",
    ".dmp",
    ".exe",
    ".log",
    ".pdb",
    ".rar",
    ".sav",
    ".save",
    ".tar",
    ".tgz",
    ".zip",
}
SECRET_PATTERNS = {
    "GitHub token": re.compile(rb"(?:gh[pousr]_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{40,})"),
    "AWS access key": re.compile(rb"AKIA[0-9A-Z]{16}"),
    "private key": re.compile(rb"-----BEGIN (?:[A-Z ]+ )?PRIVATE KEY-----"),
}
LOCAL_PATH_PATTERNS = {
    "macOS home path": re.compile(b"/" + b"Users/" + rb"[^/\s]+/"),
    "Windows home path": re.compile(rb"[A-Za-z]:\\Users\\[^\\\s]+\\"),
}


def fail(messages: list[str]) -> None:
    for message in messages:
        print(f"ERROR: {message}", file=sys.stderr)
    raise SystemExit(1)


def repository_files() -> list[str]:
    tracked_result = subprocess.run(
        ["git", "ls-files", "--cached", "-z"],
        cwd=REPOSITORY_ROOT,
        check=True,
        stdout=subprocess.PIPE,
    )
    untracked_result = subprocess.run(
        ["git", "ls-files", "--others", "--exclude-standard", "-z"],
        cwd=REPOSITORY_ROOT,
        check=True,
        stdout=subprocess.PIPE,
    )

    tracked = [entry.decode("utf-8") for entry in tracked_result.stdout.split(b"\0") if entry]
    untracked = [
        entry.decode("utf-8")
        for entry in untracked_result.stdout.split(b"\0")
        if entry
        and b"__pycache__" not in entry.split(b"/")
        and not entry.endswith((b".pyc", b".pyo"))
    ]
    return tracked + untracked


def reject_duplicate_json_keys(pairs: list[tuple[str, object]]) -> dict[str, object]:
    result: dict[str, object] = {}
    for key, value in pairs:
        if key in result:
            raise ValueError(f"duplicate key {key!r}")
        result[key] = value
    return result


def validate_evidence_json(errors: list[str]) -> int:
    paths = sorted((REPOSITORY_ROOT / "evidence").rglob("*.json"))
    if not paths:
        errors.append("no structured evidence JSON files were found")
        return 0

    documents: dict[str, object] = {}
    for path in paths:
        relative = path.relative_to(REPOSITORY_ROOT / "evidence").as_posix()
        try:
            documents[relative] = json.loads(
                path.read_text(encoding="utf-8"),
                object_pairs_hook=reject_duplicate_json_keys,
            )
        except (OSError, UnicodeError, json.JSONDecodeError, ValueError) as exception:
            errors.append(f"invalid structured evidence JSON in {relative}: {exception}")

    definition = documents.get("acceptance-matrix.definition.json")
    template = documents.get("acceptance-matrix.template.json")
    if not isinstance(definition, dict) or not isinstance(template, dict):
        return len(paths)

    scenarios = definition.get("scenarios")
    results = template.get("results")
    if not isinstance(scenarios, list) or not isinstance(results, list):
        errors.append("acceptance matrix definition and template must contain list-valued scenarios/results")
        return len(paths)

    definition_ids = [entry.get("id") for entry in scenarios if isinstance(entry, dict)]
    result_ids = [entry.get("id") for entry in results if isinstance(entry, dict)]
    if len(definition_ids) != len(scenarios) or len(set(definition_ids)) != len(definition_ids):
        errors.append("acceptance matrix definition has a missing or duplicate stable scenario ID")
    if definition_ids != result_ids:
        errors.append("acceptance matrix template IDs/order do not exactly match the definition")
    if any(
        not isinstance(entry, dict) or entry.get("status") != "NotRun"
        for entry in results
    ):
        errors.append("source-controlled acceptance matrix template must keep every result at NotRun")

    return len(paths)


def main() -> None:
    files = repository_files()
    file_set = set(files)
    errors: list[str] = []
    evidence_json_count = validate_evidence_json(errors)

    missing = sorted(REQUIRED_FILES - file_set)
    if missing:
        errors.append(f"required source-release files are missing: {', '.join(missing)}")

    for relative in files:
        path = Path(relative)
        if any(part in FORBIDDEN_DIRECTORIES for part in path.parts):
            errors.append(f"generated directory is tracked: {relative}")
        if path.suffix.lower() in FORBIDDEN_SUFFIXES:
            errors.append(f"binary, save, log, or archive is tracked: {relative}")
        if path.name == ".env" or path.name.startswith(".env.") and path.name != ".env.example":
            errors.append(f"environment file is tracked: {relative}")

        absolute = REPOSITORY_ROOT / path
        try:
            content = absolute.read_bytes()
        except OSError as exception:
            errors.append(f"could not read tracked file {relative}: {exception}")
            continue

        for label, pattern in SECRET_PATTERNS.items():
            if pattern.search(content):
                errors.append(f"possible {label} in {relative}")
        for label, pattern in LOCAL_PATH_PATTERNS.items():
            if pattern.search(content):
                errors.append(f"personal {label} in {relative}")

    publish_path = REPOSITORY_ROOT / "src/TaxiStandOrganizer/Properties/PublishConfiguration.xml"
    testing_path = REPOSITORY_ROOT / "docs/TESTING.md"
    try:
        publish = ET.parse(publish_path).getroot()
        access_element = publish.find("AccessLevel")
        access_level = access_element.attrib.get("Value", "") if access_element is not None else ""
        testing_text = testing_path.read_text(encoding="utf-8")
    except (OSError, ET.ParseError) as exception:
        errors.append(f"could not inspect publication gate: {exception}")
    else:
        matrix_incomplete = bool(
            re.search(r"Execution status[^\n]*(?:not run|pending)", testing_text, re.IGNORECASE)
            or re.search(r"\|\s*(?:Not run|Pending)\s*\|", testing_text, re.IGNORECASE)
        )
        if matrix_incomplete and access_level.casefold() != "private":
            errors.append(
                "PublishConfiguration.xml must remain Private while the in-game matrix is incomplete"
            )

    if errors:
        fail(errors)

    print(
        f"Repository hygiene passed for {len(files)} source files; "
        f"validated {evidence_json_count} structured evidence JSON files; "
        "no prohibited artifact classes, recognized credential patterns, "
        "or personal home paths found."
    )


if __name__ == "__main__":
    main()
