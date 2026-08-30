using System.Collections.Generic;
using Colossal.Mathematics;
using Colossal.Serialization.Entities;
using Game;
using Game.Common;
using Game.Net;
using Game.Objects;
using Game.Pathfind;
using Game.Prefabs;
using Game.Routes;
using Game.Simulation;
using Game.Tools;
using TaxiStandOrganizer.Components;
using TaxiStandOrganizer.Policy;
using TaxiStandOrganizer.Settings;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace TaxiStandOrganizer.Systems;

/// <summary>
/// Removes the taxi-only backward pathfinding transition from parking lanes
/// inside a taxi stand catchment. A small serialized lane component keeps each
/// original non-zero availability value until vanilla refreshes it or the mod
/// restores it after a setting/topology change.
/// </summary>
[UpdateAfter(typeof(ResourceAvailabilitySystem))]
public partial class CurbsidePickupSuppressionSystem : GameSystemBase
{
    private const uint FullReconcileInterval = 1024;

    private EntityQuery _parkingLaneQuery;
    private EntityQuery _modifiedLaneQuery;
    private EntityQuery _taxiStopQuery;
    private ResourceAvailabilitySystem _resourceAvailabilitySystem = null!;
    private PathfindQueueSystem _pathfindQueueSystem = null!;
    private SimulationSystem _simulationSystem = null!;

    private readonly HashSet<Entity> _suppressedLanes = new();
    private bool _initialized;
    private bool _hasFullReconcileDeadline;
    private bool _hasLoggedQuarantinedBaseline;
    private bool _hasSeenNonTaxiInCurrentWorld;
    private bool _wasGameReady;
    private bool _previouslyEnabled;
    private bool _wasTaxiAvailabilityPass;
    private int _previousRadius;
    private int _previousLaneOrderVersion = -1;
    private uint _nextFullReconcileFrame;
    private uint _previousStandSignature;

    public override int GetUpdateInterval(SystemUpdatePhase phase)
    {
        // Rebuild serialized suppression membership on the first ready frame.
        // Afterwards the vanilla resource result remains visible long enough
        // for a 16-frame cadence to observe every Taxi transition cheaply.
        return _initialized ? 16 : 1;
    }

    protected override void OnCreate()
    {
        base.OnCreate();

        _resourceAvailabilitySystem = World.GetOrCreateSystemManaged<ResourceAvailabilitySystem>();
        _pathfindQueueSystem = World.GetOrCreateSystemManaged<PathfindQueueSystem>();
        _simulationSystem = World.GetOrCreateSystemManaged<SimulationSystem>();

        _parkingLaneQuery = GetEntityQuery(new EntityQueryDesc
        {
            All = new[]
            {
                ComponentType.ReadWrite<ParkingLane>(),
                ComponentType.ReadOnly<Lane>(),
                ComponentType.ReadOnly<Curve>(),
                ComponentType.ReadOnly<PrefabRef>(),
            },
            None = new[]
            {
                ComponentType.ReadOnly<Deleted>(),
                ComponentType.ReadOnly<Destroyed>(),
                ComponentType.ReadOnly<Temp>(),
            },
        });

        _modifiedLaneQuery = GetEntityQuery(new EntityQueryDesc
        {
            All = new[]
            {
                ComponentType.ReadWrite<TaxiLaneAvailabilityBaseline>(),
                ComponentType.ReadWrite<ParkingLane>(),
                ComponentType.ReadOnly<Lane>(),
                ComponentType.ReadOnly<PrefabRef>(),
            },
            None = new[]
            {
                ComponentType.ReadOnly<Deleted>(),
                ComponentType.ReadOnly<Destroyed>(),
                ComponentType.ReadOnly<Temp>(),
            },
        });

        _taxiStopQuery = GetEntityQuery(new EntityQueryDesc
        {
            All = new[]
            {
                ComponentType.ReadOnly<PrefabRef>(),
                ComponentType.ReadOnly<TransportStop>(),
                ComponentType.ReadOnly<Transform>(),
            },
            None = new[]
            {
                ComponentType.ReadOnly<Deleted>(),
                ComponentType.ReadOnly<Destroyed>(),
                ComponentType.ReadOnly<Game.Objects.OutsideConnection>(),
                ComponentType.ReadOnly<Temp>(),
            },
        });
    }

    protected override void OnGamePreload(Purpose purpose, GameMode mode)
    {
        base.OnGamePreload(purpose, mode);

        // GameSystemBase instances can survive a city change. Forget entity
        // handles before deserialization so an index reused by the next city
        // can never inherit an old lane's restoration value.
        ResetTrackingForWorldTransition();
        _wasGameReady = false;
    }

    protected override void OnUpdate()
    {
        Setting? setting = Mod.Settings;
        bool gameReady = SimulationGuard.IsGameReady();
        if (!gameReady)
        {
            if (_wasGameReady)
            {
                ResetTrackingForWorldTransition();
            }
            _wasGameReady = false;
            return;
        }

        if (!_wasGameReady)
        {
            // Managed systems can survive a city unload/load. Entity handles
            // from the previous simulation must never be restored into the
            // next city, where their indices may have been reused.
            ResetTrackingForWorldTransition();
            _wasGameReady = true;
        }

        if (setting is null)
        {
            return;
        }

        bool enabled = setting.Enabled
            && setting.PreferTaxiStands
            && TaxiStandPolicy.IsSupportedPickupRadius(setting.PickupRadiusMeters);
        bool taxiAvailabilityPass = _resourceAvailabilitySystem.appliedResource == AvailableResource.Taxi;
        if (!taxiAvailabilityPass)
        {
            _hasSeenNonTaxiInCurrentWorld = true;
        }

        // Do not interpret a Taxi value inherited across preload as a fresh,
        // authoritative pass. A real edge is trusted only after this loaded
        // world has first exposed a non-Taxi applied resource.
        bool newTaxiAvailabilityPass = taxiAvailabilityPass
            && !_wasTaxiAvailabilityPass
            && _hasSeenNonTaxiInCurrentWorld;
        uint frameIndex = _simulationSystem.frameIndex;
        bool periodicReconcile = !_hasFullReconcileDeadline
            || unchecked((int)(frameIndex - _nextFullReconcileFrame)) >= 0;

        Dependency.Complete();

        using NativeList<float3> stopPositions = TaxiStandPositionIndex.Collect(
            EntityManager,
            _taxiStopQuery,
            Allocator.Temp);

        uint standSignature = CalculateStandSignature(stopPositions);
        int laneOrderVersion = _parkingLaneQuery.GetCombinedComponentOrderVersion();
        bool settingsChanged = enabled != _previouslyEnabled || setting.PickupRadiusMeters != _previousRadius;
        bool topologyChanged = standSignature != _previousStandSignature
            || laneOrderVersion != _previousLaneOrderVersion;

        _previouslyEnabled = enabled;
        _previousRadius = setting.PickupRadiusMeters;
        _previousStandSignature = standSignature;
        _previousLaneOrderVersion = laneOrderVersion;
        _wasTaxiAvailabilityPass = taxiAvailabilityPass;

        if (!enabled)
        {
            RestoreModifiedLanes();
            _initialized = true;
            _hasFullReconcileDeadline = true;
            _nextFullReconcileFrame = frameIndex + FullReconcileInterval;
            return;
        }

        if (_initialized
            && !settingsChanged
            && !topologyChanged
            && !newTaxiAvailabilityPass
            && !periodicReconcile)
        {
            return;
        }

        _initialized = true;

        // A newly applied vanilla Taxi pass is authoritative for every lane.
        // Reading ParkingLane below synchronizes its writer; vanilla enqueued
        // its graph update before this ordered system, then we apply the
        // catchment last. This ordering is part of the in-game test matrix.
        ReconcileCatchments(
            stopPositions,
            setting.PickupRadiusMeters,
            setting.DiagnosticLogging,
            newTaxiAvailabilityPass);

        _hasFullReconcileDeadline = true;
        _nextFullReconcileFrame = frameIndex + FullReconcileInterval;
    }

    private void ResetTrackingForWorldTransition()
    {
        _suppressedLanes.Clear();
        _initialized = false;
        _hasFullReconcileDeadline = false;
        _hasLoggedQuarantinedBaseline = false;
        _hasSeenNonTaxiInCurrentWorld = false;
        _previouslyEnabled = false;
        _wasTaxiAvailabilityPass = false;
        _previousRadius = 0;
        _previousLaneOrderVersion = -1;
        _nextFullReconcileFrame = 0;
        _previousStandSignature = 0;
    }

    /// <summary>
    /// Restores every lane currently owned by the mod. Called on settings
    /// disable and explicitly from Mod.OnDispose before the systems go away.
    /// </summary>
    public void RestoreModifiedLanes()
    {
        Dependency.Complete();
        using NativeArray<Entity> entities = _modifiedLaneQuery.ToEntityArray(Allocator.Temp);
        using var actions = new NativeList<TimeActionData>(entities.Length, Allocator.Temp);

        for (int i = 0; i < entities.Length; i++)
        {
            Entity entity = entities[i];
            TaxiLaneAvailabilityBaseline baseline =
                EntityManager.GetComponentData<TaxiLaneAvailabilityBaseline>(entity);

            if (!PersistentStatePolicy.IsValidLaneBaseline(
                    baseline.SerializedVersion,
                    baseline.OriginalAvailability))
            {
                WarnQuarantinedBaseline(baseline.SerializedVersion);
                continue;
            }

            ParkingLane parkingLane = EntityManager.GetComponentData<ParkingLane>(entity);
            if (PersistentStatePolicy.ShouldRestoreLaneAvailability(
                    baseline.SerializedVersion,
                    baseline.OriginalAvailability,
                    parkingLane.m_TaxiAvailability))
            {
                RestoreLane(entity, baseline.OriginalAvailability, ref actions);
            }

            EntityManager.RemoveComponent<TaxiLaneAvailabilityBaseline>(entity);
        }

        _suppressedLanes.Clear();
        EnqueueActions(actions);
    }

    /// <summary>
    /// Reports whether this system currently owns the taxi-boarding override
    /// for a lane. The pending-ride safety net uses this exact state instead
    /// of a second geometric test, preventing disagreement at radius edges.
    /// </summary>
    public bool IsLaneSuppressed(Entity lane)
    {
        if (lane == Entity.Null
            || !EntityManager.Exists(lane)
            || !EntityManager.HasComponent<ParkingLane>(lane))
        {
            return false;
        }

        ParkingLane parkingLane = EntityManager.GetComponentData<ParkingLane>(lane);
        if (parkingLane.m_TaxiAvailability != 0)
        {
            return false;
        }

        if (!EntityManager.HasComponent<TaxiLaneAvailabilityBaseline>(lane))
        {
            return _suppressedLanes.Contains(lane);
        }

        TaxiLaneAvailabilityBaseline baseline =
            EntityManager.GetComponentData<TaxiLaneAvailabilityBaseline>(lane);
        return PersistentStatePolicy.IsValidLaneBaseline(
            baseline.SerializedVersion,
            baseline.OriginalAvailability);
    }

    private void ReconcileCatchments(
        NativeList<float3> stopPositions,
        float radiusMeters,
        bool diagnosticLogging,
        bool vanillaTaxiPassApplied)
    {
        using NativeArray<Entity> lanes = _parkingLaneQuery.ToEntityArray(Allocator.Temp);
        using var actions = new NativeList<TimeActionData>(Allocator.Temp);
        Dictionary<long, List<float3>> standGrid = BuildStandGrid(stopPositions, radiusMeters);
        int suppressed = 0;
        int restored = 0;

        // Membership is a live geometric fact, distinct from whether a
        // non-zero restoration baseline is currently needed.
        _suppressedLanes.Clear();

        for (int i = 0; i < lanes.Length; i++)
        {
            Entity entity = lanes[i];
            Curve curve = EntityManager.GetComponentData<Curve>(entity);
            bool insideCatchment = IsAnyCurvePointInsideCatchment(curve, standGrid, radiusMeters);
            bool hasBaseline = EntityManager.HasComponent<TaxiLaneAvailabilityBaseline>(entity);
            TaxiLaneAvailabilityBaseline baseline = hasBaseline
                ? EntityManager.GetComponentData<TaxiLaneAvailabilityBaseline>(entity)
                : default;

            if (hasBaseline
                && !PersistentStatePolicy.IsValidLaneBaseline(
                    baseline.SerializedVersion,
                    baseline.OriginalAvailability))
            {
                // Unknown/malformed state may belong to a newer mod. Do not
                // overwrite it, adopt it, or use it to cancel a citizen trip.
                WarnQuarantinedBaseline(baseline.SerializedVersion);
                continue;
            }

            if (!insideCatchment)
            {
                if (hasBaseline)
                {
                    ParkingLane parkingLane = EntityManager.GetComponentData<ParkingLane>(entity);
                    if (!vanillaTaxiPassApplied
                        && PersistentStatePolicy.ShouldRestoreLaneAvailability(
                            baseline.SerializedVersion,
                            baseline.OriginalAvailability,
                            parkingLane.m_TaxiAvailability))
                    {
                        RestoreLane(entity, baseline.OriginalAvailability, ref actions);
                        restored++;
                    }

                    // A fresh vanilla Taxi pass has already supplied the
                    // authoritative outside value and graph edge.
                    EntityManager.RemoveComponent<TaxiLaneAvailabilityBaseline>(entity);
                }
                continue;
            }

            _suppressedLanes.Add(entity);

            ParkingLane parkingLane = EntityManager.GetComponentData<ParkingLane>(entity);
            if (parkingLane.m_TaxiAvailability == 0)
            {
                if (vanillaTaxiPassApplied && hasBaseline)
                {
                    // Vanilla now says the correct availability is zero, so
                    // no mod-owned value remains to restore.
                    EntityManager.RemoveComponent<TaxiLaneAvailabilityBaseline>(entity);
                }
                continue;
            }

            // A later vanilla pass or another compatible writer may have
            // supplied a fresher value. Persist the most recent non-zero one
            // so save/load and immediate disable can restore it exactly.
            TaxiLaneAvailabilityBaseline baselineValue =
                TaxiLaneAvailabilityBaseline.Create(parkingLane.m_TaxiAvailability);
            if (hasBaseline)
            {
                EntityManager.SetComponentData(entity, baselineValue);
            }
            else
            {
                EntityManager.AddComponentData(entity, baselineValue);
            }

            parkingLane.m_TaxiAvailability = 0;
            parkingLane.m_Flags &= ~(ParkingLaneFlags.TaxiAvailabilityUpdated | ParkingLaneFlags.TaxiAvailabilityChanged);
            EntityManager.SetComponentData(entity, parkingLane);
            actions.Add(CreateTimeAction(entity, parkingLane, enableTaxiBoarding: false));
            suppressed++;
        }

        EnqueueActions(actions);

        if (diagnosticLogging && (suppressed > 0 || restored > 0))
        {
            Mod.Log.Info($"Taxi curb lanes: protected {suppressed}, restored {restored}, active {_suppressedLanes.Count}.");
        }
    }

    private void WarnQuarantinedBaseline(byte serializedVersion)
    {
        if (_hasLoggedQuarantinedBaseline)
        {
            return;
        }

        _hasLoggedQuarantinedBaseline = true;
        Mod.Log.Warn(
            $"Ignored an unsupported or malformed taxi-lane baseline (schema {serializedVersion}). "
            + "Its state was left untouched; reload the save with the mod version that created it.");
    }

    private void RestoreLane(
        Entity entity,
        ushort originalAvailability,
        ref NativeList<TimeActionData> actions)
    {
        ParkingLane parkingLane = EntityManager.GetComponentData<ParkingLane>(entity);
        parkingLane.m_TaxiAvailability = originalAvailability;
        parkingLane.m_Flags &= ~(ParkingLaneFlags.TaxiAvailabilityUpdated | ParkingLaneFlags.TaxiAvailabilityChanged);
        EntityManager.SetComponentData(entity, parkingLane);

        // Standard parking lanes always have this prefab chain, matching the
        // vanilla refresh job. A malformed custom lane should not make mod
        // disable/unload throw after the component value has been restored.
        if (originalAvailability == 0 || HasTaxiPathfindData(entity))
        {
            actions.Add(CreateTimeAction(entity, parkingLane, enableTaxiBoarding: originalAvailability != 0));
        }
    }

    private bool HasTaxiPathfindData(Entity laneEntity)
    {
        PrefabRef prefabRef = EntityManager.GetComponentData<PrefabRef>(laneEntity);
        if (prefabRef.m_Prefab == Entity.Null
            || !EntityManager.Exists(prefabRef.m_Prefab)
            || !EntityManager.HasComponent<NetLaneData>(prefabRef.m_Prefab))
        {
            return false;
        }

        NetLaneData laneData = EntityManager.GetComponentData<NetLaneData>(prefabRef.m_Prefab);
        return laneData.m_PathfindPrefab != Entity.Null
            && EntityManager.Exists(laneData.m_PathfindPrefab)
            && EntityManager.HasComponent<PathfindTransportData>(laneData.m_PathfindPrefab);
    }

    private TimeActionData CreateTimeAction(
        Entity entity,
        ParkingLane parkingLane,
        bool enableTaxiBoarding)
    {
        Lane lane = EntityManager.GetComponentData<Lane>(entity);
        var result = new TimeActionData
        {
            m_Owner = entity,
            m_StartNode = lane.m_StartNode,
            m_EndNode = lane.m_EndNode,
            m_SecondaryStartNode = (parkingLane.m_Flags & ParkingLaneFlags.AdditionalStart) != 0
                ? parkingLane.m_AdditionalStartNode
                : lane.m_StartNode,
            m_SecondaryEndNode = lane.m_EndNode,
            m_Flags = TimeActionFlags.SetSecondary | TimeActionFlags.EnableForward,
        };

        if (!enableTaxiBoarding)
        {
            return result;
        }

        PrefabRef prefabRef = EntityManager.GetComponentData<PrefabRef>(entity);
        NetLaneData laneData = EntityManager.GetComponentData<NetLaneData>(prefabRef.m_Prefab);
        PathfindTransportData transportData = EntityManager.GetComponentData<PathfindTransportData>(laneData.m_PathfindPrefab);
        result.m_Flags |= TimeActionFlags.EnableBackward;
        result.m_Time = transportData.m_OrderingCost.m_Value.x
            + transportData.m_StartingCost.m_Value.x
            + PathUtils.GetTaxiAvailabilityDelay(parkingLane);
        return result;
    }

    private void EnqueueActions(NativeList<TimeActionData> actions)
    {
        if (actions.Length == 0)
        {
            return;
        }

        var action = new TimeAction(Allocator.Persistent);
        for (int i = 0; i < actions.Length; i++)
        {
            action.m_TimeData.Enqueue(actions[i]);
        }
        _pathfindQueueSystem.Enqueue(action, Dependency);
    }

    private static bool IsAnyCurvePointInsideCatchment(
        Curve curve,
        Dictionary<long, List<float3>> standGrid,
        float radiusMeters)
    {
        // The graph stores taxi availability for the whole lane. Suppressing
        // every lane that touches the circle satisfies the strict "no curb
        // pickup inside the catchment" invariant, with documented overreach
        // on unusually long lanes that cross its edge.
        float3 controlMin = math.min(
            math.min(curve.m_Bezier.a, curve.m_Bezier.b),
            math.min(curve.m_Bezier.c, curve.m_Bezier.d));
        float3 controlMax = math.max(
            math.max(curve.m_Bezier.a, curve.m_Bezier.b),
            math.max(curve.m_Bezier.c, curve.m_Bezier.d));

        int minCellX = (int)math.floor((controlMin.x - radiusMeters) / radiusMeters);
        int maxCellX = (int)math.floor((controlMax.x + radiusMeters) / radiusMeters);
        int minCellZ = (int)math.floor((controlMin.z - radiusMeters) / radiusMeters);
        int maxCellZ = (int)math.floor((controlMax.z + radiusMeters) / radiusMeters);

        for (int x = minCellX; x <= maxCellX; x++)
        {
            for (int z = minCellZ; z <= maxCellZ; z++)
            {
                if (!standGrid.TryGetValue(PackCell(x, z), out List<float3>? candidates))
                {
                    continue;
                }

                for (int i = 0; i < candidates.Count; i++)
                {
                    float distance = MathUtils.Distance(
                        curve.m_Bezier,
                        candidates[i],
                        out float _);
                    if (TaxiStandPolicy.IsWithinRadiusSquared(
                            distance * distance,
                            radiusMeters))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static Dictionary<long, List<float3>> BuildStandGrid(
        NativeList<float3> stopPositions,
        float cellSize)
    {
        var result = new Dictionary<long, List<float3>>();
        for (int i = 0; i < stopPositions.Length; i++)
        {
            float3 position = stopPositions[i];
            int cellX = (int)math.floor(position.x / cellSize);
            int cellZ = (int)math.floor(position.z / cellSize);
            long key = PackCell(cellX, cellZ);

            if (!result.TryGetValue(key, out List<float3>? bucket))
            {
                bucket = new List<float3>();
                result.Add(key, bucket);
            }
            bucket.Add(position);
        }
        return result;
    }

    private static long PackCell(int x, int z)
    {
        return ((long)x << 32) ^ (uint)z;
    }

    private static uint CalculateStandSignature(NativeList<float3> stopPositions)
    {
        uint hash = 2166136261u;
        for (int i = 0; i < stopPositions.Length; i++)
        {
            hash = (hash ^ math.hash(stopPositions[i])) * 16777619u;
        }
        return (hash ^ (uint)stopPositions.Length) * 16777619u;
    }
}
