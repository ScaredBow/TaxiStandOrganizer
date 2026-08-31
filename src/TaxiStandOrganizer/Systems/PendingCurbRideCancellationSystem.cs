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

        using NativeArray<Entity> citizens = _pendingRideQuery.ToEntityArray(Allocator.Temp);
        int replanRequestCount = 0;

        for (int i = 0; i < citizens.Length; i++)
        {
            Entity citizen = citizens[i];
            RideNeeder rideNeeder = EntityManager.GetComponentData<RideNeeder>(citizen);
            bool hasAssignedRequest = rideNeeder.m_RideRequest != Entity.Null;
            Resident resident = EntityManager.GetComponentData<Resident>(citizen);
            bool hasActiveTransportState =
                (resident.m_Flags & (ResidentFlags.InVehicle | ResidentFlags.WaitingTransport)) != 0;
            HumanCurrentLane currentLane = EntityManager.GetComponentData<HumanCurrentLane>(citizen);
            PathOwner pathOwner = EntityManager.GetComponentData<PathOwner>(citizen);
            const CreatureLaneFlags requiredPickupFlags = CreatureLaneFlags.ParkingSpace | CreatureLaneFlags.Taxi;
            if ((currentLane.m_Flags & requiredPickupFlags) != requiredPickupFlags)
            {
                continue;
            }

            bool laneIsSuppressed =
                _curbsidePickupSuppressionSystem.IsLaneSuppressed(currentLane.m_Lane);
            bool pathCanReplan =
                (pathOwner.m_State & (PathFlags.Pending | PathFlags.Stuck)) == 0;
            if (!hasAssignedRequest
                && laneIsSuppressed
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
