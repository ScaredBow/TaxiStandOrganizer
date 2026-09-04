using System.Collections.Generic;
using Colossal.Serialization.Entities;
using Game;
using Game.Common;
using Game.Pathfind;
using Game.Prefabs;
using Game.Routes;
using Game.Simulation;
using Game.Tools;
using Game.Vehicles;
using TaxiStandOrganizer.Policy;
using TaxiStandOrganizer.Settings;
using Unity.Collections;
using Unity.Entities;

namespace TaxiStandOrganizer.Systems;

/// <summary>
/// Defers only a pristine taxi-stand service request at the vanilla taxi
/// dispatcher's path-enqueue opportunity. This is logical admission control,
/// not physical berth reservation: no taxi, route, target, stand buffer, or
/// request ownership field is ever changed.
/// </summary>
public partial class TaxiStandDispatchAdmissionSystem : GameSystemBase
{
    private const uint DiagnosticIntervalFrames = 256u;

    private EntityQuery _standQuery;
    private SimulationSystem _simulationSystem = null!;

    private readonly Dictionary<Entity, AdmissionState> _admissionStates = new();
    private readonly HashSet<Entity> _seenStands = new();
    private readonly HashSet<Entity> _countedManagedTaxis = new();
    private readonly HashSet<Entity> _countedRequests = new();
    private readonly List<Entity> _staleStands = new();

    private int _heldSinceLog;
    private int _watchdogBypassesSinceLog;
    private int _warmupOpportunitiesRemaining =
        TaxiStandAdmissionPolicy.InitialWarmupDispatcherOpportunities;
    private bool _hasDiagnosticDeadline;
    private uint _nextDiagnosticFrame;

    public override int GetUpdateInterval(SystemUpdatePhase phase)
    {
        // This must match TaxiDispatchSystem. The imperative two-type
        // registration inherits that system's resolved offset; do not add a
        // GetUpdateOffset override here.
        return 16;
    }

    protected override void OnCreate()
    {
        base.OnCreate();

        _simulationSystem = World.GetOrCreateSystemManaged<SimulationSystem>();
        _standQuery = GetEntityQuery(new EntityQueryDesc
        {
            All = new[]
            {
                ComponentType.ReadOnly<TaxiStand>(),
                ComponentType.ReadOnly<Game.Routes.TransportStop>(),
                ComponentType.ReadOnly<PrefabRef>(),
                ComponentType.ReadOnly<RouteVehicle>(),
                ComponentType.ReadOnly<DispatchedRequest>(),
                ComponentType.ReadOnly<BoardingVehicle>(),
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
        ResetTransientState(armWarmup: true);
    }

    protected override void OnUpdate()
    {
        Setting? setting = Mod.Settings;
        if (setting is null || !SimulationGuard.IsGameReady())
        {
            ResetTransientState(armWarmup: true);
            return;
        }

        bool enabled = setting.Enabled
            && setting.StandAdmissionEnabled
            && TaxiStandAdmissionPolicy.IsSupportedLimit(
                setting.MaximumManagedTaxisPerStand);
        if (!enabled)
        {
            ResetTransientState(armWarmup: true);
            return;
        }

        if (_warmupOpportunitiesRemaining > 0)
        {
            // The system shares TaxiDispatchSystem's interval and resolved
            // offset. Sixteen aligned updates cover every request bucket once
            // without changing any request after load or feature enable.
            _warmupOpportunitiesRemaining =
                TaxiStandAdmissionPolicy.ConsumeWarmupOpportunity(
                    _warmupOpportunitiesRemaining);
            return;
        }

        Dependency.Complete();
        uint frameIndex = _simulationSystem.frameIndex;
        _seenStands.Clear();

        using NativeArray<Entity> stands = _standQuery.ToEntityArray(Allocator.Temp);
        for (int i = 0; i < stands.Length; i++)
        {
            Entity standEntity = stands[i];
            _seenStands.Add(standEntity);

            if (!IsSupportedActiveTaxiStand(standEntity))
            {
                _admissionStates.Remove(standEntity);
                continue;
            }

            TaxiStand stand = EntityManager.GetComponentData<TaxiStand>(standEntity);
            Entity requestEntity = stand.m_TaxiRequest;
            bool hasState = _admissionStates.TryGetValue(
                standEntity,
                out AdmissionState state);
            if (ShouldResetTrackedRequest(hasState, state, requestEntity))
            {
                _admissionStates.Remove(standEntity);
                hasState = false;
                state = default;
            }

            DynamicBuffer<RouteVehicle> routeVehicles =
                EntityManager.GetBuffer<RouteVehicle>(standEntity, isReadOnly: true);
            DynamicBuffer<DispatchedRequest> dispatchedRequests =
                EntityManager.GetBuffer<DispatchedRequest>(standEntity, isReadOnly: true);
            BoardingVehicle boardingVehicle =
                EntityManager.GetComponentData<BoardingVehicle>(standEntity);

            _countedManagedTaxis.Clear();
            int managedTaxiCount = CountLiveRouteVehicles(standEntity, routeVehicles);
            managedTaxiCount += CountLiveBoardingVehicle(
                standEntity,
                boardingVehicle);
            managedTaxiCount += CountLiveDispatchedRequests(
                standEntity,
                dispatchedRequests);

            if (managedTaxiCount < setting.MaximumManagedTaxisPerStand)
            {
                _admissionStates.Remove(standEntity);
                continue;
            }

            if (!TryGetPristineStandRequest(
                    standEntity,
                    requestEntity,
                    frameIndex,
                    out ServiceRequest serviceRequest))
            {
                continue;
            }

            TaxiStandAdmissionDecision decision = TaxiStandAdmissionPolicy.Evaluate(
                new TaxiStandAdmissionObservation(
                    FeatureEnabled: true,
                    setting.MaximumManagedTaxisPerStand,
                    managedTaxiCount,
                    IsDispatcherOpportunity: true,
                    IsPristineReciprocalStandRequest: true,
                    IsSameTrackedRequest: hasState && state.Request == requestEntity,
                    ConsecutiveDeferrals: hasState ? state.ConsecutiveDeferrals : 0));

            switch (decision.Action)
            {
                case TaxiStandAdmissionAction.Hold:
                    // Cooldown one is consumed and decremented by the
                    // immediately following TaxiDispatchSystem update. No
                    // fail count or ServiceRequest flag is changed.
                    serviceRequest.m_Cooldown =
                        TaxiStandAdmissionPolicy.SingleOpportunityCooldown;
                    EntityManager.SetComponentData(requestEntity, serviceRequest);
                    _admissionStates[standEntity] = new AdmissionState(
                        requestEntity,
                        decision.NextConsecutiveDeferrals);
                    _heldSinceLog = SaturatingAdd(_heldSinceLog, 1);
                    break;

                case TaxiStandAdmissionAction.WatchdogPermit:
                    // Reset the budget after every bypass. A continuously
                    // pristine request gets another vanilla retry only after
                    // eight more matching opportunities while saturated.
                    _admissionStates[standEntity] = new AdmissionState(
                        requestEntity,
                        decision.NextConsecutiveDeferrals);
                    _watchdogBypassesSinceLog = SaturatingAdd(
                        _watchdogBypassesSinceLog,
                        1);
                    break;

                case TaxiStandAdmissionAction.Reset:
                    _admissionStates.Remove(standEntity);
                    break;

                case TaxiStandAdmissionAction.Preserve:
                default:
                    break;
            }
        }

        PruneDeletedStands();
        LogDiagnostics(setting, frameIndex);
    }

    private bool IsSupportedActiveTaxiStand(Entity standEntity)
    {
        Game.Routes.TransportStop stop =
            EntityManager.GetComponentData<Game.Routes.TransportStop>(standEntity);
        bool isActive = (stop.m_Flags & StopFlags.Active) != 0;
        bool allowsEntry = (stop.m_Flags & StopFlags.AllowEnter) != 0;

        PrefabRef prefabRef = EntityManager.GetComponentData<PrefabRef>(standEntity);
        Entity prefab = prefabRef.m_Prefab;
        if (prefab == Entity.Null
            || !EntityManager.Exists(prefab)
            || !EntityManager.HasComponent<TransportStopData>(prefab))
        {
            return false;
        }

        TransportStopData stopData =
            EntityManager.GetComponentData<TransportStopData>(prefab);
        return TaxiStandAdmissionPolicy.IsSupportedActiveStand(
            isActive,
            allowsEntry,
            stopData.m_TransportType == TransportType.Taxi,
            stopData.m_PassengerTransport);
    }

    private bool ShouldResetTrackedRequest(
        bool hasState,
        in AdmissionState state,
        Entity currentRequest)
    {
        bool trackedIsLive = hasState && IsLiveEntity(state.Request);
        return TaxiStandAdmissionPolicy.ShouldResetTrackedRequest(
            hasState,
            currentRequest == state.Request,
            trackedIsLive,
            trackedIsLive && EntityManager.HasComponent<Dispatched>(state.Request),
            trackedIsLive && EntityManager.HasComponent<PathInformation>(state.Request),
            trackedIsLive && EntityManager.HasBuffer<PathElement>(state.Request));
    }

    private bool TryGetPristineStandRequest(
        Entity standEntity,
        Entity requestEntity,
        uint simulationFrameIndex,
        out ServiceRequest serviceRequest)
    {
        serviceRequest = default;
        if (!IsLiveEntity(requestEntity)
            || !EntityManager.HasComponent<TaxiRequest>(requestEntity)
            || !EntityManager.HasComponent<ServiceRequest>(requestEntity)
            || !EntityManager.HasComponent<UpdateFrame>(requestEntity)
            || EntityManager.HasComponent<Dispatched>(requestEntity)
            || EntityManager.HasComponent<PathInformation>(requestEntity)
            || EntityManager.HasBuffer<PathElement>(requestEntity))
        {
            return false;
        }

        TaxiRequest taxiRequest = EntityManager.GetComponentData<TaxiRequest>(requestEntity);
        if (taxiRequest.m_Type != TaxiRequestType.Stand
            || taxiRequest.m_Seeker != standEntity)
        {
            return false;
        }

        UpdateFrame updateFrame = EntityManager.GetSharedComponent<UpdateFrame>(requestEntity);
        if (!TaxiStandAdmissionPolicy.IsMatchingDispatcherOpportunity(
                simulationFrameIndex,
                updateFrame.m_Index))
        {
            return false;
        }

        serviceRequest = EntityManager.GetComponentData<ServiceRequest>(requestEntity);
        return serviceRequest.m_Cooldown == 0
            && (serviceRequest.m_Flags & ServiceRequestFlags.SkipCooldown) == 0;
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
                || EntityManager.GetComponentData<CurrentRoute>(vehicle).m_Route
                    != standEntity
                || !_countedManagedTaxis.Add(vehicle))
            {
                continue;
            }

            count++;
        }

        return count;
    }

    private int CountLiveBoardingVehicle(
        Entity standEntity,
        in BoardingVehicle boardingVehicle)
    {
        Entity vehicle = boardingVehicle.m_Vehicle;
        if (!IsLiveEntity(vehicle)
            || !EntityManager.HasComponent<Taxi>(vehicle)
            || !EntityManager.HasComponent<CurrentRoute>(vehicle)
            || EntityManager.GetComponentData<CurrentRoute>(vehicle).m_Route
                != standEntity
            || (EntityManager.GetComponentData<Taxi>(vehicle).m_State
                & TaxiFlags.Boarding) == 0
            || !_countedManagedTaxis.Add(vehicle))
        {
            return 0;
        }

        return 1;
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

    private void PruneDeletedStands()
    {
        _staleStands.Clear();
        foreach (Entity stand in _admissionStates.Keys)
        {
            if (!_seenStands.Contains(stand))
            {
                _staleStands.Add(stand);
            }
        }

        for (int i = 0; i < _staleStands.Count; i++)
        {
            _admissionStates.Remove(_staleStands[i]);
        }
    }

    private void LogDiagnostics(Setting setting, uint frameIndex)
    {
        if (!setting.DiagnosticLogging)
        {
            ResetDiagnosticCounters();
            return;
        }

        bool hasEvents = _heldSinceLog > 0 || _watchdogBypassesSinceLog > 0;
        bool deadlineReached = !_hasDiagnosticDeadline
            || unchecked((int)(frameIndex - _nextDiagnosticFrame)) >= 0;
        bool summaryDue = deadlineReached && hasEvents;
        if (!summaryDue)
        {
            return;
        }

        Mod.Log.Info(
            "taxi_stand_admission summary "
            + $"held_requests={_heldSinceLog} "
            + $"watchdog_bypasses={_watchdogBypassesSinceLog} "
            + $"tracked_requests={_admissionStates.Count} "
            + $"frame={frameIndex}");
        _heldSinceLog = 0;
        _watchdogBypassesSinceLog = 0;
        _nextDiagnosticFrame = frameIndex + DiagnosticIntervalFrames;
        _hasDiagnosticDeadline = true;
    }

    private void ResetTransientState(bool armWarmup)
    {
        _admissionStates.Clear();
        _seenStands.Clear();
        _countedManagedTaxis.Clear();
        _countedRequests.Clear();
        _staleStands.Clear();
        if (armWarmup)
        {
            _warmupOpportunitiesRemaining =
                TaxiStandAdmissionPolicy.InitialWarmupDispatcherOpportunities;
        }

        ResetDiagnosticCounters();
    }

    private void ResetDiagnosticCounters()
    {
        _heldSinceLog = 0;
        _watchdogBypassesSinceLog = 0;
        _hasDiagnosticDeadline = false;
        _nextDiagnosticFrame = 0;
    }

    private static int SaturatingAdd(int value, int increment)
    {
        return value >= int.MaxValue - increment
            ? int.MaxValue
            : value + increment;
    }

    private readonly record struct AdmissionState(
        Entity Request,
        int ConsecutiveDeferrals);
}
