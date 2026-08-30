#!/usr/bin/env python3
"""Verify that local Markdown links stay inside the repository and resolve."""

from __future__ import annotations

import re
import sys
from pathlib import Path
from urllib.parse import unquote, urlparse


REPOSITORY_ROOT = Path(__file__).resolve().parent.parent
LINK_PATTERN = re.compile(r"!?\[[^\]]*\]\(([^)]+)\)")


def main() -> None:
    failures: list[str] = []
    checked = 0

    for document in sorted(REPOSITORY_ROOT.rglob("*.md")):
        if any(part in {".git", "bin", "obj", "sources"} for part in document.parts):
            continue
        if document.name == "AGENTS.md":
            continue

        text = document.read_text(encoding="utf-8")
        for match in LINK_PATTERN.finditer(text):
            raw_target = match.group(1).strip()
            if not raw_target or raw_target.startswith("#"):
                continue

            # Angle brackets are allowed around paths containing spaces.
            if raw_target.startswith("<") and raw_target.endswith(">"):
                raw_target = raw_target[1:-1]

            parsed = urlparse(raw_target)
            if parsed.scheme in {"http", "https", "mailto"}:
                continue
            if parsed.scheme or raw_target.startswith("//"):
                failures.append(
                    f"{document.relative_to(REPOSITORY_ROOT)}: unsupported link target {raw_target!r}"
                )
                continue

            relative_target = unquote(parsed.path)
            if not relative_target:
                continue

            candidate = (document.parent / relative_target).resolve()
            try:
                candidate.relative_to(REPOSITORY_ROOT)
            except ValueError:
                failures.append(
                    f"{document.relative_to(REPOSITORY_ROOT)}: link escapes repository: {raw_target!r}"
                )
                continue

            checked += 1
            if not candidate.exists():
                failures.append(
                    f"{document.relative_to(REPOSITORY_ROOT)}: missing target {raw_target!r}"
                )

    if failures:
        for failure in failures:
            print(f"ERROR: {failure}", file=sys.stderr)
        raise SystemExit(1)

    print(f"Documentation links passed for {checked} local targets.")


if __name__ == "__main__":
    main()
