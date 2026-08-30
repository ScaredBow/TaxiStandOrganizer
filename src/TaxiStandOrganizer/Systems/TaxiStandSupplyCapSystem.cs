using Game;
using Game.Common;
using Game.Routes;
using Game.Simulation;
using Game.Tools;
using Game.Vehicles;
using TaxiStandOrganizer.Components;
using TaxiStandOrganizer.Policy;
using TaxiStandOrganizer.Settings;
using Unity.Collections;
using Unity.Entities;

namespace TaxiStandOrganizer.Systems;

/// <summary>
/// Clears a taxi stand's vanilla demand flag after its live vehicle and
/// dispatch buffers reach a configured logical limit. This is an opt-in
/// experiment, not physical berth admission. Taxi entities and routes are
/// never modified.
/// </summary>
[UpdateAfter(typeof(TaxiStandSystem))]
public partial class TaxiStandSupplyCapSystem : GameSystemBase
{
    private EntityQuery _standQuery;
    private EntityQuery _modifiedStandQuery;

    public override int GetUpdateInterval(SystemUpdatePhase phase)
    {
        return 16;
    }

    protected override void OnCreate()
    {
        base.OnCreate();

        _standQuery = GetEntityQuery(new EntityQueryDesc
        {
            All = new[]
            {
                ComponentType.ReadWrite<TaxiStand>(),
                ComponentType.ReadOnly<TransportStop>(),
                ComponentType.ReadOnly<RouteVehicle>(),
                ComponentType.ReadOnly<DispatchedRequest>(),
            },
            None = new[]
            {
                ComponentType.ReadOnly<Deleted>(),
                ComponentType.ReadOnly<Destroyed>(),
                ComponentType.ReadOnly<Temp>(),
            },
        });

        _modifiedStandQuery = GetEntityQuery(new EntityQueryDesc
        {
            All = new[]
            {
                ComponentType.ReadWrite<TaxiStand>(),
                ComponentType.ReadWrite<TaxiStandDemandBaseline>(),
            },
            None = new[]
            {
                ComponentType.ReadOnly<Deleted>(),
                ComponentType.ReadOnly<Destroyed>(),
                ComponentType.ReadOnly<Temp>(),
            },
        });
    }

    protected override void OnUpdate()
    {
        Setting? setting = Mod.Settings;
        if (setting is null || !SimulationGuard.IsGameReady())
        {
            return;
        }

        Dependency.Complete();
        bool enabled = setting.Enabled
            && setting.StandSupplyLimitEnabled
            && TaxiStandSupplyPolicy.IsSupportedLimit(setting.MaximumManagedTaxisPerStand);
        if (!enabled)
        {
            int released = ReleaseAllDemandOwnershipInternal();
            LogChanges(setting, gated: 0, released);
            return;
        }

        int releasedCount = ReleaseOrphanedDemandOwnership();
        int gatedCount = 0;
        using NativeArray<Entity> stands = _standQuery.ToEntityArray(Allocator.Temp);

        for (int i = 0; i < stands.Length; i++)
        {
            Entity entity = stands[i];
            if (!EntityManager.TryGetBuffer(
                    entity,
                    isReadOnly: true,
                    out DynamicBuffer<RouteVehicle> routeVehicles)
                || !EntityManager.TryGetBuffer(
                    entity,
                    isReadOnly: true,
                    out DynamicBuffer<DispatchedRequest> dispatchedRequests))
            {
                continue;
            }

            TaxiStand stand = EntityManager.GetComponentData<TaxiStand>(entity);
            bool currentlyRequiresVehicles = RequiresVehicles(stand);
            bool hasBaseline = EntityManager.HasComponent<TaxiStandDemandBaseline>(entity);
            TaxiStandDemandBaseline baseline = hasBaseline
                ? EntityManager.GetComponentData<TaxiStandDemandBaseline>(entity)
                : default;

            // A differing bit is a newer vanilla/third-party write. Record it
            // before this frame's decision; cleanup always leaves the current
            // value untouched and only releases the ownership marker.
            if (hasBaseline
                && currentlyRequiresVehicles != baseline.LastAppliedRequiresVehicles)
            {
                baseline.LastAppliedRequiresVehicles = currentlyRequiresVehicles;
            }

            bool modStillOwnsClear = hasBaseline
                && !currentlyRequiresVehicles
                && !baseline.LastAppliedRequiresVehicles;
            bool demandWasRequested = currentlyRequiresVehicles || modStillOwnsClear;
            TaxiStandSupplyDecision decision = TaxiStandSupplyPolicy.Evaluate(
                new TaxiStandSupplyObservation(
                    FeatureEnabled: true,
                    setting.MaximumManagedTaxisPerStand,
                    CountLiveRouteVehicles(entity, routeVehicles),
                    CountLiveDispatchedRequests(entity, dispatchedRequests),
                    RequiresVehicles: demandWasRequested));

            if (decision.ClearRequireVehicles)
            {
                if (!hasBaseline)
                {
                    baseline = new TaxiStandDemandBaseline
                    {
                        LastAppliedRequiresVehicles = currentlyRequiresVehicles,
                    };
                    EntityManager.AddComponentData(entity, baseline);
                    hasBaseline = true;
                }

                if (currentlyRequiresVehicles)
                {
                    ClearRequiresVehicles(ref stand);
                    EntityManager.SetComponentData(entity, stand);
                    gatedCount++;
                }

                baseline.LastAppliedRequiresVehicles = false;
                EntityManager.SetComponentData(entity, baseline);
            }
            else if (hasBaseline)
            {
                ReleaseDemandOwnership(entity);
                releasedCount++;
            }
        }

        LogChanges(setting, gatedCount, releasedCount);
    }

    public void ReleaseAllDemandOwnership()
    {
        Dependency.Complete();
        ReleaseAllDemandOwnershipInternal();
    }

    private int ReleaseAllDemandOwnershipInternal()
    {
        using NativeArray<Entity> stands = _modifiedStandQuery.ToEntityArray(Allocator.Temp);
        for (int i = 0; i < stands.Length; i++)
        {
            ReleaseDemandOwnership(stands[i]);
        }

        return stands.Length;
    }

    private int ReleaseOrphanedDemandOwnership()
    {
        using NativeArray<Entity> stands = _modifiedStandQuery.ToEntityArray(Allocator.Temp);
        int released = 0;

        for (int i = 0; i < stands.Length; i++)
        {
            Entity entity = stands[i];
            bool stillEligible = EntityManager.HasComponent<TransportStop>(entity)
                && EntityManager.TryGetBuffer(
                    entity,
                    isReadOnly: true,
                    out DynamicBuffer<RouteVehicle> _)
                && EntityManager.TryGetBuffer(
                    entity,
                    isReadOnly: true,
                    out DynamicBuffer<DispatchedRequest> _);
            if (!stillEligible)
            {
                ReleaseDemandOwnership(entity);
                released++;
            }
        }

        return released;
    }

    private void ReleaseDemandOwnership(Entity entity)
    {
        // Equality cannot distinguish our false write from a later vanilla or
        // third-party false write. Never synthesize true during cleanup; the
        // owning vanilla stand system will recompute demand on its next pass.
        EntityManager.RemoveComponent<TaxiStandDemandBaseline>(entity);
    }

    private int CountLiveRouteVehicles(
        Entity standEntity,
        in DynamicBuffer<RouteVehicle> vehicles)
    {
        int count = 0;
        for (int i = 0; i < vehicles.Length; i++)
        {
            Entity vehicle = vehicles[i].m_Vehicle;
            if (AlreadySeenRouteVehicle(vehicles, i, vehicle)
                || !IsLiveEntity(vehicle)
                || !EntityManager.HasComponent<Taxi>(vehicle)
                || !EntityManager.HasComponent<CurrentRoute>(vehicle)
                || EntityManager.GetComponentData<CurrentRoute>(vehicle).m_Route != standEntity)
            {
                continue;
            }

            count++;
        }

        return count;
    }

    private int CountLiveDispatchedRequests(
        Entity standEntity,
        in DynamicBuffer<DispatchedRequest> requests)
    {
        int count = 0;
        for (int i = 0; i < requests.Length; i++)
        {
            Entity request = requests[i].m_VehicleRequest;
            if (AlreadySeenDispatchedRequest(requests, i, request)
                || !IsLiveEntity(request)
                || !EntityManager.HasComponent<TaxiRequest>(request)
                || !EntityManager.HasComponent<Dispatched>(request))
            {
                continue;
            }

            TaxiRequest taxiRequest = EntityManager.GetComponentData<TaxiRequest>(request);
            if (taxiRequest.m_Type == TaxiRequestType.Stand
                && taxiRequest.m_Seeker == standEntity)
            {
                count++;
            }
        }

        return count;
    }

    private static bool AlreadySeenRouteVehicle(
        in DynamicBuffer<RouteVehicle> vehicles,
        int index,
        Entity vehicle)
    {
        for (int i = 0; i < index; i++)
        {
            if (vehicles[i].m_Vehicle == vehicle)
            {
                return true;
            }
        }

        return false;
    }

    private static bool AlreadySeenDispatchedRequest(
        in DynamicBuffer<DispatchedRequest> requests,
        int index,
        Entity request)
    {
        for (int i = 0; i < index; i++)
        {
            if (requests[i].m_VehicleRequest == request)
            {
                return true;
            }
        }

        return false;
    }

    private bool IsLiveEntity(Entity entity)
    {
        return entity != Entity.Null
            && EntityManager.Exists(entity)
            && !EntityManager.HasComponent<Deleted>(entity)
            && !EntityManager.HasComponent<Destroyed>(entity);
    }

    private static bool RequiresVehicles(in TaxiStand stand)
    {
        return (stand.m_Flags & TaxiStandFlags.RequireVehicles) != 0;
    }

    private static void ClearRequiresVehicles(ref TaxiStand stand)
    {
        stand.m_Flags &= ~TaxiStandFlags.RequireVehicles;
    }

    private static void LogChanges(Setting setting, int gated, int released)
    {
        if (setting.DiagnosticLogging && (gated > 0 || released > 0))
        {
            Mod.Log.Info(
                $"Stand demand flags: cleared {gated}, released {released} ownership markers; no taxi entities were modified.");
        }
    }
}
