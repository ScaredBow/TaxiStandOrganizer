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
    obsolete_admission_fragments = {
        "TaxiStandSupplyCapSystem": "obsolete RequireVehicles supply-cap system",
        "TaxiStandDemandBaseline": "obsolete stand-demand persistence marker",
        "TaxiStandSupplyPolicy": "obsolete RequireVehicles supply policy",
        "StandSupplyLimitEnabled": "obsolete supply-limit setting",
    }
    for fragment, description in obsolete_admission_fragments.items():
        if fragment in combined:
            fail(f"Found {description}: {fragment}")

    pending_registrations = re.findall(
        r"Update(?:After|Before)<PendingCurbRideCancellationSystem\s*,\s*([^>]+)>",
        mod_text,
    )
    if pending_registrations != ["ResidentAISystem"]:
        fail("PendingCurbRideCancellationSystem must be registered exactly once after ResidentAISystem.")
    if "UpdateAfter<PendingCurbRideCancellationSystem, ResidentAISystem>" not in mod_text:
        fail("PendingCurbRideCancellationSystem must remain on the post-ResidentAI side of the handoff.")

    pending_text = (
        SOURCE_ROOT / "Systems" / "PendingCurbRideCancellationSystem.cs"
    ).read_text(encoding="utf-8")
    pending_safety_fragments = {
        "ComponentType.ReadOnly<Resident>()": "read-only Resident ownership guard",
        "ResidentFlags.InVehicle | ResidentFlags.WaitingTransport":
            "active vanilla transport-state guard",
        "rideNeeder.m_RideRequest != Entity.Null": "strict null-request boundary",
    }
    for fragment, description in pending_safety_fragments.items():
        if fragment not in pending_text:
            fail(f"Pending curb interception lost its {description}: {fragment}")

    curb_registrations = re.findall(
        r"Update(?:After|Before)<CurbsidePickupSuppressionSystem\s*,\s*([^>]+)>",
        mod_text,
    )
    if curb_registrations != ["ResidentAISystem"]:
        fail("CurbsidePickupSuppressionSystem must be registered exactly once before ResidentAISystem.")
    if "UpdateBefore<CurbsidePickupSuppressionSystem, ResidentAISystem>" not in mod_text:
        fail("CurbsidePickupSuppressionSystem must remain on the pre-ResidentAI side of the handoff.")

    curb_text = (
        SOURCE_ROOT / "Systems" / "CurbsidePickupSuppressionSystem.cs"
    ).read_text(encoding="utf-8")
    curb_policy_text = (SOURCE_ROOT / "Policy" / "TaxiStandPolicy.cs").read_text(
        encoding="utf-8"
    )
    curb_change_contracts = {
        "_parkingLaneQuery.SetOrderVersionFilter();":
            "query-scoped structural change filter",
        "private bool RestoreLane(":
            "acknowledged lane restoration",
        "_hasPendingRestoration":
            "retryable restoration state",
        "SetChangedVersionFilter(ComponentType.ReadOnly<Curve>())":
            "Curve changed-version filter",
        "AddChangedVersionFilter(ComponentType.ReadOnly<Lane>())":
            "Lane changed-version filter",
        "return _parkingLaneQuery.CalculateEntityCount() > 0;":
            "filtered geometry-change observation",
        "finally\n        {\n            _parkingLaneQuery.ResetFilter();":
            "unconditional full-query filter reset",
        "TaxiStandPolicy.ShouldReconcileCatchments(":
            "pure catchment reconciliation decision",
        "return TaxiStandPolicy.PackGridCell(x, z);":
            "signed non-overlapping grid-key helper",
        "TaxiStandPolicy.AccumulateStandPositionSignature(":
            "order-independent stand-signature accumulation",
        "TaxiStandPolicy.FinalizeStandPositionSignature(aggregate, stopPositions.Length)":
            "stand-signature multiplicity finalization",
        "if (!TryGetTaxiPathfindData(entity, out PathfindTransportData transportData))":
            "point-of-use pathfinding-data guard",
    }
    for fragment, description in curb_change_contracts.items():
        if fragment not in curb_text:
            fail(f"Curb suppression lost its {description}: {fragment}")
    if "_parkingLaneQuery.GetCombinedComponentOrderVersion(" in curb_text:
        fail("Global component order counters must not trigger full parking-lane scans.")
    if "public static bool ShouldReconcileCatchments(" not in curb_policy_text:
        fail("Curb suppression lost its pure reconciliation policy contract.")
    curb_policy_contracts = {
        "return ((long)x << 32) | (uint)z;":
            "OR-composed signed grid key",
        "public static ulong AccumulateStandPositionSignature(":
            "64-bit stand-signature accumulator",
        "return aggregate + Mix64(positionHash);":
            "commutative stand-signature combine",
    }
    for fragment, description in curb_policy_contracts.items():
        if fragment not in curb_policy_text:
            fail(f"Curb policy lost its {description}: {fragment}")
    if curb_text.count("ResetTrackingForWorldTransition();") < 3:
        fail("Curb suppression must reset managed entity handles on preload and world-ready transitions.")

    admission_registrations = re.findall(
        r"Update(?:After|Before)<TaxiStandDispatchAdmissionSystem\s*,\s*([^>]+)>",
        mod_text,
    )
    if admission_registrations != ["TaxiDispatchSystem"]:
        fail("TaxiStandDispatchAdmissionSystem must be registered exactly once before TaxiDispatchSystem.")
    if "UpdateBefore<TaxiStandDispatchAdmissionSystem, TaxiDispatchSystem>" not in mod_text:
        fail("Taxi stand admission must use imperative pre-TaxiDispatchSystem registration.")

    admission_text = (
        SOURCE_ROOT / "Systems" / "TaxiStandDispatchAdmissionSystem.cs"
    ).read_text(encoding="utf-8")
    admission_policy_text = (
        SOURCE_ROOT / "Policy" / "TaxiStandAdmissionPolicy.cs"
    ).read_text(encoding="utf-8")
    if re.search(r"\boverride\s+(?:int|System\.Int32)\s+GetUpdateOffset\s*\(", admission_text):
        fail("TaxiStandDispatchAdmissionSystem must inherit TaxiDispatchSystem's resolved offset.")
    if re.search(r"\[(?:UpdateBefore|UpdateAfter)", admission_text):
        fail("Taxi stand admission ordering attributes are inert; retain imperative registration only.")
    admission_contracts = {
        "public override int GetUpdateInterval(SystemUpdatePhase phase)":
            "explicit dispatcher interval override",
        "return 16;": "TaxiDispatchSystem interval",
        "TaxiStandAdmissionPolicy.InitialWarmupDispatcherOpportunities":
            "full dispatcher-cycle warm-up",
        "TaxiStandAdmissionPolicy.ConsumeWarmupOpportunity(":
            "warm-up opportunity consumption",
        "ComponentType.ReadOnly<Game.Routes.TransportStop>()":
            "route-stop stand qualification",
        "StopFlags.Active": "active-stop guard",
        "StopFlags.AllowEnter": "allow-entry stop guard",
        "ComponentType.ReadOnly<PrefabRef>()": "stand prefab qualification",
        "EntityManager.HasComponent<TransportStopData>(prefab)":
            "transport-stop prefab-data guard",
        "stopData.m_TransportType == TransportType.Taxi":
            "taxi transport-type guard",
        "stopData.m_PassengerTransport": "passenger-transport guard",
        "ComponentType.ReadOnly<BoardingVehicle>()":
            "source-supported boarding-vehicle view",
        "CountLiveBoardingVehicle(": "deduplicated boarding-vehicle count",
        "TaxiFlags.Boarding": "boarding taxi state guard",
        "stand.m_TaxiRequest": "exact stand request pointer",
        "taxiRequest.m_Type != TaxiRequestType.Stand": "stand-request type guard",
        "taxiRequest.m_Seeker != standEntity": "reciprocal stand seeker guard",
        "EntityManager.HasComponent<Dispatched>(requestEntity)":
            "dispatched-request exclusion",
        "EntityManager.HasComponent<PathInformation>(requestEntity)":
            "in-flight path exclusion",
        "EntityManager.HasBuffer<PathElement>(requestEntity)":
            "owned path-buffer exclusion",
        "TaxiStandAdmissionPolicy.IsMatchingDispatcherOpportunity(":
            "next dispatcher-bucket guard",
        "serviceRequest.m_Cooldown == 0": "zero-cooldown prerequisite",
        "ServiceRequestFlags.SkipCooldown": "vanilla skip-cooldown exclusion",
        "TaxiStandAdmissionPolicy.ShouldResetTrackedRequest(":
            "per-request lifecycle reset",
        "serviceDispatches[0].m_Request == request":
            "reciprocal dispatched handler ownership",
        "serviceRequest.m_Cooldown =": "single authorized request mutation",
        "EntityManager.SetComponentData(requestEntity, serviceRequest);":
            "request-only write target",
        "watchdog_bypasses=": "structured watchdog bypass diagnostic",
        "unchecked((int)(frameIndex - _nextDiagnosticFrame)) >= 0":
            "uint-wrap-safe diagnostic deadline",
    }
    for fragment, description in admission_contracts.items():
        if fragment not in admission_text:
            fail(f"Taxi stand admission lost its {description}: {fragment}")

    if admission_text.count("EntityManager.SetComponentData(") != 1:
        fail("Taxi stand admission must perform exactly one request-only SetComponentData call.")
    forbidden_admission_writes = (
        "EntityManager.AddComponent",
        "EntityManager.RemoveComponent",
        "EntityManager.SetBuffer",
        "EntityManager.GetBuffer<Target>",
        "EntityManager.GetBuffer<PathElement>",
        "EntityManager.SetComponentData(standEntity",
        "EntityManager.SetComponentData(vehicle",
        "EntityManager.SetComponentData(handler",
    )
    for fragment in forbidden_admission_writes:
        if fragment in admission_text:
            fail(f"Taxi stand admission contains a forbidden vehicle/route/stand write: {fragment}")

    member_assignments = re.findall(
        r"\b[A-Za-z_]\w*\.m_[A-Za-z_]\w*\s*=(?!=)",
        admission_text,
    )
    if member_assignments != ["serviceRequest.m_Cooldown ="]:
        fail(
            "Taxi stand admission may assign only ServiceRequest.m_Cooldown; "
            f"found {member_assignments}."
        )

    policy_contracts = {
        "public const int MaximumConsecutiveDeferrals = 8;":
            "named eight-opportunity watchdog bound",
        "public const int DispatcherGroupCount = 16;":
            "dispatcher group count",
        "TaxiStandAdmissionAction.WatchdogPermit,\n                NextConsecutiveDeferrals: 0":
            "periodic watchdog budget reset",
        "public static bool ShouldResetTrackedRequest(":
            "pure tracked-request lifecycle policy",
        "public static bool IsSupportedActiveStand(":
            "pure supported-stand guard",
    }
    for fragment, description in policy_contracts.items():
        if fragment not in admission_policy_text:
            fail(f"Taxi stand admission policy lost its {description}: {fragment}")
    if "WatchdogPermitLatched" in admission_text or "WatchdogPermitLatched" in admission_policy_text:
        fail("One-shot watchdog latches can starve a surviving failed-dispatch request.")

    setting_text = (SOURCE_ROOT / "Settings" / "Setting.cs").read_text(encoding="utf-8")
    for safe_default in ("QueuePressureEnabled = false;", "StandAdmissionEnabled = false;"):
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

    print("Game source contracts passed: official import/language order, net48 shim, request ownership, and audited API patterns are intact.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
