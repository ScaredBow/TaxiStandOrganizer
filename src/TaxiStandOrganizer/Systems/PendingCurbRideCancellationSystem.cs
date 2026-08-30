using Game;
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
            },
            None = new[]
            {
                ComponentType.ReadOnly<Deleted>(),
                ComponentType.ReadOnly<Destroyed>(),
                ComponentType.ReadOnly<Temp>(),
            },
        });

        RequireForUpdate(_pendingRideQuery);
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
        int replanCount = 0;

        for (int i = 0; i < citizens.Length; i++)
        {
            Entity citizen = citizens[i];
            RideNeeder rideNeeder = EntityManager.GetComponentData<RideNeeder>(citizen);
            bool hasAssignedRequest = rideNeeder.m_RideRequest != Entity.Null;
            HumanCurrentLane currentLane = EntityManager.GetComponentData<HumanCurrentLane>(citizen);
            const CreatureLaneFlags requiredPickupFlags = CreatureLaneFlags.ParkingSpace | CreatureLaneFlags.Taxi;
            if ((currentLane.m_Flags & requiredPickupFlags) != requiredPickupFlags)
            {
                continue;
            }

            bool laneIsSuppressed =
                _curbsidePickupSuppressionSystem.IsLaneSuppressed(currentLane.m_Lane);
            if (!TaxiStandPolicy.ShouldCancelPendingCurbRide(
                    enabled,
                    hasAssignedRequest,
                    laneIsSuppressed))
            {
                continue;
            }

            currentLane.m_Flags &= ~(CreatureLaneFlags.ParkingSpace | CreatureLaneFlags.Taxi);
            EntityManager.SetComponentData(citizen, currentLane);

            PathOwner pathOwner = EntityManager.GetComponentData<PathOwner>(citizen);
            pathOwner.m_State &= ~PathFlags.Failed;
            pathOwner.m_State |= PathFlags.Obsolete;
            EntityManager.SetComponentData(citizen, pathOwner);

            EntityManager.RemoveComponent<RideNeeder>(citizen);
            replanCount++;
        }

        if (setting.DiagnosticLogging && replanCount > 0)
        {
            Mod.Log.Info($"Re-planned {replanCount} unassigned curb taxi calls toward stand-aware paths.");
        }
    }
}
