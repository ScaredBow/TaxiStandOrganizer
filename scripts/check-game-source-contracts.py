#!/usr/bin/env python3
"""Check source-level CS2/net48 contracts that portable projects cannot compile."""

from __future__ import annotations

import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path


ROOT = Path(__file__).resolve().parent.parent
PROJECT = ROOT / "src" / "TaxiStandOrganizer" / "TaxiStandOrganizer.csproj"
SOURCE_ROOT = ROOT / "src" / "TaxiStandOrganizer"
USING_DECLARATION = re.compile(
    r"\busing\s+([^;=\r\n]+?)\s+([A-Za-z_]\w*)\s*="
)


def fail(message: str) -> None:
    raise RuntimeError(message)


def check_project_order() -> None:
    project_root = ET.parse(PROJECT).getroot()
    children = list(project_root)
    import_indexes = [index for index, child in enumerate(children) if child.tag == "Import"]
    if len(import_indexes) != 2:
        fail("The game project must retain exactly the official Mod.props and Mod.targets imports.")

    import_names = [children[index].attrib.get("Project", "") for index in import_indexes]
    if not import_names[0].endswith("\\Mod.props") or not import_names[1].endswith("\\Mod.targets"):
        fail("Official imports must remain ordered as Mod.props followed by Mod.targets.")

    language_overrides: list[tuple[int, str]] = []
    for index, child in enumerate(children):
        if child.tag != "PropertyGroup":
            continue
        language = child.find("LangVersion")
        if language is not None and language.text:
            language_overrides.append((index, language.text.strip()))

    if language_overrides != [(import_indexes[-1] + 1, "10.0")]:
        fail("LangVersion 10.0 must appear once, immediately after both official imports.")

    reference_names = {
        element.attrib.get("Include", "")
        for element in project_root.findall(".//Reference")
    }
    forbidden_references = {"Game.UI", "Game.UI.Widgets"}
    unexpected = sorted(reference_names & forbidden_references)
    if unexpected:
        fail(f"Namespace-only assembly references are forbidden: {', '.join(unexpected)}")


def check_framework_shim() -> None:
    shim = SOURCE_ROOT / "Compatibility" / "IsExternalInit.cs"
    if not shim.is_file():
        fail("The net48 IsExternalInit compiler marker is missing.")
    text = shim.read_text(encoding="utf-8")
    if "namespace System.Runtime.CompilerServices" not in text:
        fail("IsExternalInit must use the System.Runtime.CompilerServices namespace.")
    if "internal static class IsExternalInit" not in text:
        fail("IsExternalInit must remain an internal static class.")


def check_csharp_sources() -> None:
    sources = sorted(SOURCE_ROOT.rglob("*.cs"))
    combined = "\n".join(path.read_text(encoding="utf-8") for path in sources)

    forbidden_fragments = {
        "ParkingLaneFlags.AdditionalStart": "stale ParkingLaneFlags member",
        "m_AdditionalStartNode": "stale ParkingLane member",
        "EntityManager.TryGetBuffer": "unsupported EntityManager extension usage",
        "ReadOnlySpan<": "avoidable System.Memory dependency in the net48 game project",
    }
    for fragment, description in forbidden_fragments.items():
        if fragment in combined:
            fail(f"Found {description}: {fragment}")

    ambiguous_stop_uses = {
        SOURCE_ROOT / "Systems" / "CurbsidePickupSuppressionSystem.cs":
            "ComponentType.ReadOnly<TransportStop>",
        SOURCE_ROOT / "Systems" / "TaxiStandPositionIndex.cs":
            "GetComponentData<TransportStop>",
    }
    for path, fragment in ambiguous_stop_uses.items():
        if fragment in path.read_text(encoding="utf-8"):
            fail(
                "Ambiguous TransportStop use in "
                f"{path.relative_to(ROOT)}; qualify the Game.Routes component."
            )

    curb_text = (
        SOURCE_ROOT / "Systems" / "CurbsidePickupSuppressionSystem.cs"
    ).read_text(encoding="utf-8")
    ambiguous_parking_patterns = (
        "ComponentType.ReadWrite<ParkingLane>",
        "GetComponentData<ParkingLane>",
        "HasComponent<ParkingLane>",
    )
    if any(fragment in curb_text for fragment in ambiguous_parking_patterns):
        fail(
            "Ambiguous ParkingLane use in CurbsidePickupSuppressionSystem.cs; "
            "retain the Game.Net.ParkingLane alias."
        )

    for path in sources:
        text = path.read_text(encoding="utf-8")
        for _, variable in USING_DECLARATION.findall(text):
            if re.search(rf"\bref\s+{re.escape(variable)}\b", text):
                fail(f"Disposable local '{variable}' is passed by ref in {path.relative_to(ROOT)}.")

    mod_text = (SOURCE_ROOT / "Mod.cs").read_text(encoding="utf-8")
    pending_registrations = re.findall(
        r"Update(?:After|Before)<PendingCurbRideCancellationSystem\s*,\s*([^>]+)>",
        mod_text,
    )
    if pending_registrations != ["ResidentAISystem"]:
        fail("PendingCurbRideCancellationSystem must be registered exactly once after ResidentAISystem.")
    if "UpdateAfter<PendingCurbRideCancellationSystem, ResidentAISystem>" not in mod_text:
        fail("PendingCurbRideCancellationSystem must remain on the post-ResidentAI side of the handoff.")

    curb_registrations = re.findall(
        r"Update(?:After|Before)<CurbsidePickupSuppressionSystem\s*,\s*([^>]+)>",
        mod_text,
    )
    if curb_registrations != ["ResidentAISystem"]:
        fail("CurbsidePickupSuppressionSystem must be registered exactly once before ResidentAISystem.")
    if "UpdateBefore<CurbsidePickupSuppressionSystem, ResidentAISystem>" not in mod_text:
        fail("CurbsidePickupSuppressionSystem must remain on the pre-ResidentAI side of the handoff.")

    setting_text = (SOURCE_ROOT / "Settings" / "Setting.cs").read_text(encoding="utf-8")
    for safe_default in ("QueuePressureEnabled = false;", "StandSupplyLimitEnabled = false;"):
        if safe_default not in setting_text:
            fail(f"Unproven hotspot control must remain opt-in: {safe_default}")

    generator_trigger = re.compile(r"\bSystemAPI\b|\bIJobEntity\b|\.Schedule(?:Parallel)?\s*\(")
    file_namespace = re.compile(r"^namespace\s+[A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*;", re.MULTILINE)
    for path in sorted((SOURCE_ROOT / "Systems").glob("*.cs")):
        text = path.read_text(encoding="utf-8")
        is_system = "partial class" in text and ": GameSystemBase" in text
        if is_system and file_namespace.search(text) and generator_trigger.search(text):
            fail(
                "Unity Entities source-generation trigger under a file-scoped namespace in "
                f"{path.relative_to(ROOT)}; convert that file to a block namespace first."
            )


def check_checker_assumptions() -> None:
    sample = "using var inferred = Make();\nusing NativeList<int> typed = Make();"
    variables = [variable for _, variable in USING_DECLARATION.findall(sample)]
    if variables != ["inferred", "typed"]:
        fail("Disposable-declaration checker no longer covers inferred and typed using declarations.")


def main() -> int:
    try:
        check_project_order()
        check_framework_shim()
        check_checker_assumptions()
        check_csharp_sources()
    except (ET.ParseError, OSError, RuntimeError) as error:
        print(f"Game source contract check failed: {error}", file=sys.stderr)
        return 1

    print("Game source contracts passed: official import/language order, net48 shim, and audited API patterns are intact.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
