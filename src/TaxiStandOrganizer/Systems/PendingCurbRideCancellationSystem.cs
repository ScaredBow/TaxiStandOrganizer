using Colossal.Serialization.Entities;
using Game;
using Game.Citizens;
using Game.Common;
using Game.Creatures;
using Game.Pathfind;
using Game.Tools;
using TaxiStandOrganizer.Policy;
using TaxiStandOrganizer.Settings;
using Unity.Collections;
using Unity.Entities;

namespace TaxiStandOrganizer.Systems;

/// <summary>
/// Catches only the short window between a citizen reaching a curb pickup and
/// RideNeederSystem creating the service request. Non-null requests are left
/// alone, preventing orphaned taxis or passengers.
/// </summary>
[UpdateAfter(typeof(ResidentAISystem))]
[UpdateBefore(typeof(RideNeederSystem))]
public partial class PendingCurbRideCancellationSystem : GameSystemBase
{
    private EntityQuery _pendingRideQuery;
    private CurbsidePickupSuppressionSystem _curbsidePickupSuppressionSystem = null!;
    private bool _hasLoggedBlockedRepath;

    protected override void OnCreate()
    {
        base.OnCreate();

        _curbsidePickupSuppressionSystem =
            World.GetOrCreateSystemManaged<CurbsidePickupSuppressionSystem>();

        _pendingRideQuery = GetEntityQuery(new EntityQueryDesc
        {
            All = new[]
            {
                ComponentType.ReadWrite<RideNeeder>(),
                ComponentType.ReadWrite<HumanCurrentLane>(),
                ComponentType.ReadWrite<PathOwner>(),
                ComponentType.ReadOnly<Resident>(),
            },
            None = new[]
            {
                ComponentType.ReadOnly<Deleted>(),
                ComponentType.ReadOnly<Destroyed>(),
                ComponentType.ReadOnly<CurrentVehicle>(),
                ComponentType.ReadOnly<Temp>(),
            },
        });

        RequireForUpdate(_pendingRideQuery);
    }

    protected override void OnGamePreload(Purpose purpose, GameMode mode)
    {
        base.OnGamePreload(purpose, mode);
        _hasLoggedBlockedRepath = false;
    }

    protected override void OnUpdate()
    {
        Setting? setting = Mod.Settings;
        bool enabled = setting is not null
            && setting.Enabled
            && setting.PreferTaxiStands
            && setting.CancelPendingCurbCalls
            && TaxiStandPolicy.IsSupportedPickupRadius(setting.PickupRadiusMeters);

        if (!enabled || setting is null)
        {
            return;
        }

        if (!SimulationGuard.IsGameReady())
        {
            return;
        }

        Dependency.Complete();

        // This system runs every frame to stay inside the RideNeeder handoff
        // window, and almost every candidate is rejected. Snapshot the four
        // components the filter reads as linear arrays from the same query, so
        // the common reject path costs no random entity lookup; every type is
        // required by the query, so index i names the same citizen in each.
        // The entity itself is only touched once a citizen passes the filter.
        using NativeArray<Entity> citizens = _pendingRideQuery.ToEntityArray(Allocator.Temp);
        using NativeArray<RideNeeder> rideNeeders =
            _pendingRideQuery.ToComponentDataArray<RideNeeder>(Allocator.Temp);
        using NativeArray<Resident> residents =
            _pendingRideQuery.ToComponentDataArray<Resident>(Allocator.Temp);
        using NativeArray<HumanCurrentLane> currentLanes =
            _pendingRideQuery.ToComponentDataArray<HumanCurrentLane>(Allocator.Temp);
        using NativeArray<PathOwner> pathOwners =
            _pendingRideQuery.ToComponentDataArray<PathOwner>(Allocator.Temp);
        int replanRequestCount = 0;

        for (int i = 0; i < citizens.Length; i++)
        {
            HumanCurrentLane currentLane = currentLanes[i];
            const CreatureLaneFlags requiredPickupFlags = CreatureLaneFlags.ParkingSpace | CreatureLaneFlags.Taxi;
            if ((currentLane.m_Flags & requiredPickupFlags) != requiredPickupFlags)
            {
                continue;
            }

            RideNeeder rideNeeder = rideNeeders[i];
            bool hasAssignedRequest = rideNeeder.m_RideRequest != Entity.Null;
            if (hasAssignedRequest)
            {
                // A taxi, service request, dispatch record and vehicle path may
                // already refer to one another, so this citizen is vanilla's.
                // Both ShouldCancelPendingCurbRide and the diagnostic below
                // require !hasAssignedRequest, so nothing is skipped by leaving
                // early -- including the IsLaneSuppressed lookup, which can
                // reach the EntityManager.
                continue;
            }

            Entity citizen = citizens[i];
            bool hasActiveTransportState =
                (residents[i].m_Flags & (ResidentFlags.InVehicle | ResidentFlags.WaitingTransport)) != 0;
            PathOwner pathOwner = pathOwners[i];
            bool laneIsSuppressed =
                _curbsidePickupSuppressionSystem.IsLaneSuppressed(currentLane.m_Lane);
            bool pathCanReplan =
                (pathOwner.m_State & (PathFlags.Pending | PathFlags.Stuck)) == 0;
            if (laneIsSuppressed
                && !pathCanReplan
                && !hasActiveTransportState
                && setting.DiagnosticLogging
                && !_hasLoggedBlockedRepath)
            {
                _hasLoggedBlockedRepath = true;
                Mod.Log.Warn(
                    "Left an empty curb call unchanged because its path was pending or stuck; "
                    + "forcing Obsolete would not trigger a safe vanilla re-plan.");
            }

            if (!TaxiStandPolicy.ShouldCancelPendingCurbRide(
                    enabled,
                    hasAssignedRequest,
                    hasActiveTransportState,
                    laneIsSuppressed,
                    pathCanReplan))
            {
                continue;
            }

            currentLane.m_Flags &= ~(CreatureLaneFlags.ParkingSpace | CreatureLaneFlags.Taxi);
            EntityManager.SetComponentData(citizen, currentLane);

            pathOwner.m_State &= ~PathFlags.Failed;
            pathOwner.m_State |= PathFlags.Obsolete;
            EntityManager.SetComponentData(citizen, pathOwner);

            EntityManager.RemoveComponent<RideNeeder>(citizen);
            replanRequestCount++;
        }

        if (setting.DiagnosticLogging && replanRequestCount > 0)
        {
            Mod.Log.Info(
                $"Requested vanilla re-planning for {replanRequestCount} unassigned curb taxi calls "
                + "after removing their empty markers.");
        }
    }
}
