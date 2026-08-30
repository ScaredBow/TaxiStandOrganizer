using System.Collections.Generic;
using Colossal.Serialization.Entities;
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
    private readonly HashSet<Entity> _countedManagedTaxis = new();
    private readonly HashSet<Entity> _countedRequests = new();
    private bool _hasLoggedQuarantinedBaseline;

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

    protected override void OnGamePreload(Purpose purpose, GameMode mode)
    {
        base.OnGamePreload(purpose, mode);
        _hasLoggedQuarantinedBaseline = false;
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
            DynamicBuffer<RouteVehicle> routeVehicles =
                EntityManager.GetBuffer<RouteVehicle>(entity, isReadOnly: true);
            DynamicBuffer<DispatchedRequest> dispatchedRequests =
                EntityManager.GetBuffer<DispatchedRequest>(entity, isReadOnly: true);

            TaxiStand stand = EntityManager.GetComponentData<TaxiStand>(entity);
            bool currentlyRequiresVehicles = RequiresVehicles(stand);
            bool hasBaseline = EntityManager.HasComponent<TaxiStandDemandBaseline>(entity);
            TaxiStandDemandBaseline baseline = hasBaseline
                ? EntityManager.GetComponentData<TaxiStandDemandBaseline>(entity)
                : default;

            if (hasBaseline
                && !PersistentStatePolicy.IsValidDemandMarker(
                    baseline.SerializedVersion,
                    baseline.LastAppliedRequiresVehicles))
            {
                // Preserve unknown/newer state verbatim. It cannot authorize
                // demand gating or cleanup in this version.
                WarnQuarantinedBaseline(baseline.SerializedVersion);
                continue;
            }

            bool modStillOwnsClear = hasBaseline
                && !currentlyRequiresVehicles
                && !baseline.LastAppliedRequiresVehicles;
            bool demandWasRequested = currentlyRequiresVehicles || modStillOwnsClear;
            _countedManagedTaxis.Clear();
            int routeVehicleCount = CountLiveRouteVehicles(entity, routeVehicles);
            int dispatchedTaxiCount = CountLiveDispatchedRequests(entity, dispatchedRequests);
            TaxiStandSupplyDecision decision = TaxiStandSupplyPolicy.Evaluate(
                new TaxiStandSupplyObservation(
                    FeatureEnabled: true,
                    setting.MaximumManagedTaxisPerStand,
                    routeVehicleCount,
                    dispatchedTaxiCount,
                    RequiresVehicles: demandWasRequested));

            if (decision.ClearRequireVehicles)
            {
                if (!hasBaseline)
                {
                    baseline = TaxiStandDemandBaseline.Create();
                    EntityManager.AddComponentData(entity, baseline);
                    hasBaseline = true;
                }

                if (currentlyRequiresVehicles)
                {
                    ClearRequiresVehicles(ref stand);
                    EntityManager.SetComponentData(entity, stand);
                    gatedCount++;
                }

                EntityManager.SetComponentData(entity, TaxiStandDemandBaseline.Create());
            }
            else if (hasBaseline)
            {
                if (TryReleaseDemandOwnership(entity))
                {
                    releasedCount++;
                }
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
        int released = 0;
        for (int i = 0; i < stands.Length; i++)
        {
            if (TryReleaseDemandOwnership(stands[i]))
            {
                released++;
            }
        }

        return released;
    }

    private int ReleaseOrphanedDemandOwnership()
    {
        using NativeArray<Entity> stands = _modifiedStandQuery.ToEntityArray(Allocator.Temp);
        int released = 0;

        for (int i = 0; i < stands.Length; i++)
        {
            Entity entity = stands[i];
            bool stillEligible = EntityManager.HasComponent<TransportStop>(entity)
                && EntityManager.HasBuffer<RouteVehicle>(entity)
                && EntityManager.HasBuffer<DispatchedRequest>(entity);
            if (!stillEligible)
            {
                if (TryReleaseDemandOwnership(entity))
                {
                    released++;
                }
            }
        }

        return released;
    }

    private bool TryReleaseDemandOwnership(Entity entity)
    {
        TaxiStandDemandBaseline baseline =
            EntityManager.GetComponentData<TaxiStandDemandBaseline>(entity);
        if (!PersistentStatePolicy.IsValidDemandMarker(
                baseline.SerializedVersion,
                baseline.LastAppliedRequiresVehicles))
        {
            WarnQuarantinedBaseline(baseline.SerializedVersion);
            return false;
        }

        // Equality cannot distinguish our false write from a later vanilla or
        // third-party false write. Never synthesize true during cleanup; the
        // owning vanilla stand system will recompute demand on its next pass.
        EntityManager.RemoveComponent<TaxiStandDemandBaseline>(entity);
        return true;
    }

    private void WarnQuarantinedBaseline(byte serializedVersion)
    {
        if (_hasLoggedQuarantinedBaseline)
        {
            return;
        }

        _hasLoggedQuarantinedBaseline = true;
        Mod.Log.Warn(
            $"Ignored an unsupported or malformed taxi-stand demand marker (schema {serializedVersion}). "
            + "Its state was left untouched; reload the save with the mod version that created it.");
    }

    private int CountLiveRouteVehicles(
        Entity standEntity,
        in DynamicBuffer<RouteVehicle> vehicles)
    {
        int count = 0;
        for (int i = 0; i < vehicles.Length; i++)
        {
            Entity vehicle = vehicles[i].m_Vehicle;
            if (!IsLiveEntity(vehicle)
                || !EntityManager.HasComponent<Taxi>(vehicle)
                || !EntityManager.HasComponent<CurrentRoute>(vehicle)
                || EntityManager.GetComponentData<CurrentRoute>(vehicle).m_Route != standEntity
                || !_countedManagedTaxis.Add(vehicle))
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
        _countedRequests.Clear();
        int count = 0;
        for (int i = 0; i < requests.Length; i++)
        {
            Entity request = requests[i].m_VehicleRequest;
            if (!IsLiveEntity(request)
                || !EntityManager.HasComponent<TaxiRequest>(request)
                || !EntityManager.HasComponent<ServiceRequest>(request)
                || !EntityManager.HasComponent<Dispatched>(request))
            {
                continue;
            }

            TaxiRequest taxiRequest = EntityManager.GetComponentData<TaxiRequest>(request);
            Dispatched dispatched = EntityManager.GetComponentData<Dispatched>(request);
            Entity handler = dispatched.m_Handler;
            if (taxiRequest.m_Type != TaxiRequestType.Stand
                || taxiRequest.m_Seeker != standEntity
                || !_countedRequests.Add(request)
                || !IsLiveEntity(handler)
                || !EntityManager.HasComponent<Taxi>(handler)
                || !EntityManager.HasBuffer<ServiceDispatch>(handler))
            {
                continue;
            }

            Taxi taxi = EntityManager.GetComponentData<Taxi>(handler);
            DynamicBuffer<ServiceDispatch> serviceDispatches =
                EntityManager.GetBuffer<ServiceDispatch>(handler, isReadOnly: true);
            if ((taxi.m_State & TaxiFlags.Dispatched) == 0
                || !HandlerOwnsRequest(serviceDispatches, request)
                || !_countedManagedTaxis.Add(handler))
            {
                continue;
            }

            // A taxi already present in RouteVehicle and a still-live
            // dispatched reservation describe the same managed vehicle. The
            // shared set above admits it only once across both buffers.
            count++;
        }

        return count;
    }

    private static bool HandlerOwnsRequest(
        in DynamicBuffer<ServiceDispatch> serviceDispatches,
        Entity request)
    {
        return serviceDispatches.Length > 0
            && serviceDispatches[0].m_Request == request;
    }

    private bool IsLiveEntity(Entity entity)
    {
        return entity != Entity.Null
            && EntityManager.Exists(entity)
            && !EntityManager.HasComponent<Deleted>(entity)
            && !EntityManager.HasComponent<Destroyed>(entity)
            && !EntityManager.HasComponent<Temp>(entity);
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
