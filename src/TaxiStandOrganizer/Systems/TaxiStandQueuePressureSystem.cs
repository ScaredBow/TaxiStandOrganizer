using Colossal.Serialization.Entities;
using Game;
using Game.Common;
using Game.Routes;
using Game.Simulation;
using Game.Tools;
using TaxiStandOrganizer.Components;
using TaxiStandOrganizer.Policy;
using TaxiStandOrganizer.Settings;
using Unity.Collections;
using Unity.Entities;

namespace TaxiStandOrganizer.Systems;

/// <summary>
/// Adds a bounded crowding surcharge while a stand is crowded. The starting
/// fare influences route choice and may also affect the fare paid by riders.
/// The original value is retained and restored as soon as pressure clears or
/// the feature is disabled.
/// </summary>
[UpdateAfter(typeof(TaxiStandSystem))]
public partial class TaxiStandQueuePressureSystem : GameSystemBase
{
    private EntityQuery _taxiStandQuery;
    private EntityQuery _modifiedStandQuery;
    private bool _hasLoggedQuarantinedBaseline;

    public override int GetUpdateInterval(SystemUpdatePhase phase)
    {
        return 16;
    }

    protected override void OnCreate()
    {
        base.OnCreate();

        _taxiStandQuery = GetEntityQuery(new EntityQueryDesc
        {
            All = new[]
            {
                ComponentType.ReadWrite<TaxiStand>(),
                ComponentType.ReadOnly<WaitingPassengers>(),
            },
            None = new[]
            {
                ComponentType.ReadOnly<Deleted>(),
                ComponentType.ReadOnly<Destroyed>(),
                ComponentType.ReadOnly<Temp>(),
            },
        });

        // Restoration must not depend on WaitingPassengers still existing.
        // A custom asset or topology edit can remove that component while the
        // mod-owned baseline and writable TaxiStand fee remain on the entity.
        _modifiedStandQuery = GetEntityQuery(new EntityQueryDesc
        {
            All = new[]
            {
                ComponentType.ReadWrite<TaxiStand>(),
                ComponentType.ReadWrite<TaxiStandFeeBaseline>(),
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
        if (setting is null)
        {
            return;
        }

        if (!SimulationGuard.IsGameReady())
        {
            return;
        }

        Dependency.Complete();
        bool enabled = setting.Enabled && setting.QueuePressureEnabled;
        int changed;

        if (!enabled)
        {
            changed = RestoreAllFeesInternal();
            LogChanges(setting, changed);
            return;
        }

        // A baseline without WaitingPassengers can no longer be updated by
        // the pressure policy. Restore it immediately rather than leaving a
        // surcharge stranded on a changed/custom stand.
        changed = RestoreOrphanedFees();

        // Snapshots of the two components every stand is measured against.
        // They come from the same query with no structural change in between,
        // so index i names the same stand in each, and stands that need no
        // adjustment cost no random entity lookup. Nothing else writes
        // TaxiStand between these reads and the writes below: TaxiStandSystem
        // has already run, and each index is visited once.
        using NativeArray<Entity> stands = _taxiStandQuery.ToEntityArray(Allocator.Temp);
        using NativeArray<TaxiStand> standData =
            _taxiStandQuery.ToComponentDataArray<TaxiStand>(Allocator.Temp);
        using NativeArray<WaitingPassengers> waitingPassengers =
            _taxiStandQuery.ToComponentDataArray<WaitingPassengers>(Allocator.Temp);
        for (int i = 0; i < stands.Length; i++)
        {
            Entity entity = stands[i];
            TaxiStand stand = standData[i];
            int waiting = waitingPassengers[i].m_Count;
            bool pressureRequested = waiting > setting.SoftQueueLimit
                && setting.MaximumCrowdingMarkupPercent > 0;

            TaxiStandFeeBaseline baseline;
            if (EntityManager.HasComponent<TaxiStandFeeBaseline>(entity))
            {
                baseline = EntityManager.GetComponentData<TaxiStandFeeBaseline>(entity);
                if (!PersistentStatePolicy.IsValidFeeBaseline(
                        baseline.SerializedVersion,
                        baseline.BaseFee,
                        baseline.LastAppliedFee))
                {
                    WarnQuarantinedBaseline(baseline.SerializedVersion);
                    continue;
                }
            }
            else
            {
                if (!pressureRequested || stand.m_StartingFee == 0)
                {
                    continue;
                }

                baseline = default;
                baseline.SerializedVersion = PersistentStatePolicy.FrozenWireVersion;
                baseline.BaseFee = stand.m_StartingFee;
                baseline.LastAppliedFee = stand.m_StartingFee;
            }

            // Respect another mod or a game update that deliberately changes
            // the fee. Values equal to LastAppliedFee are our own writes.
            if (stand.m_StartingFee != baseline.LastAppliedFee)
            {
                baseline.BaseFee = stand.m_StartingFee;
                baseline.LastAppliedFee = stand.m_StartingFee;
            }

            ushort desired = TaxiStandPolicy.ComputeCrowdingFee(
                baseline.BaseFee,
                waiting,
                setting.SoftQueueLimit,
                setting.HardQueueLimit,
                setting.MaximumCrowdingMarkupPercent);

            if (stand.m_StartingFee != desired)
            {
                stand.m_StartingFee = desired;
                EntityManager.SetComponentData(entity, stand);
                if (!EntityManager.HasComponent<PathfindUpdated>(entity))
                {
                    EntityManager.AddComponent<PathfindUpdated>(entity);
                }
                changed++;
            }

            if (pressureRequested && desired != baseline.BaseFee)
            {
                TaxiStandFeeBaseline ownedBaseline = TaxiStandFeeBaseline.Create(
                    baseline.BaseFee,
                    desired);
                if (EntityManager.HasComponent<TaxiStandFeeBaseline>(entity))
                {
                    EntityManager.SetComponentData(entity, ownedBaseline);
                }
                else
                {
                    EntityManager.AddComponentData(entity, ownedBaseline);
                }
            }
            else if (EntityManager.HasComponent<TaxiStandFeeBaseline>(entity))
            {
                EntityManager.RemoveComponent<TaxiStandFeeBaseline>(entity);
            }
        }

        LogChanges(setting, changed);
    }

    /// <summary>
    /// Restores every fee still carrying this mod's baseline. This is safe to
    /// call even when the feature is already disabled or the query is empty.
    /// </summary>
    public void RestoreAllFees()
    {
        Dependency.Complete();
        RestoreAllFeesInternal();
    }

    private int RestoreAllFeesInternal()
    {
        using NativeArray<Entity> stands = _modifiedStandQuery.ToEntityArray(Allocator.Temp);
        int changed = 0;

        for (int i = 0; i < stands.Length; i++)
        {
            if (RestoreFeeAndRemoveBaseline(stands[i]))
            {
                changed++;
            }
        }

        return changed;
    }

    private int RestoreOrphanedFees()
    {
        using NativeArray<Entity> stands = _modifiedStandQuery.ToEntityArray(Allocator.Temp);
        int changed = 0;

        for (int i = 0; i < stands.Length; i++)
        {
            Entity entity = stands[i];
            if (!EntityManager.HasComponent<WaitingPassengers>(entity)
                && RestoreFeeAndRemoveBaseline(entity))
            {
                changed++;
            }
        }

        return changed;
    }

    private bool RestoreFeeAndRemoveBaseline(Entity entity)
    {
        TaxiStandFeeBaseline baseline = EntityManager.GetComponentData<TaxiStandFeeBaseline>(entity);
        if (!PersistentStatePolicy.IsValidFeeBaseline(
                baseline.SerializedVersion,
                baseline.BaseFee,
                baseline.LastAppliedFee))
        {
            WarnQuarantinedBaseline(baseline.SerializedVersion);
            return false;
        }

        TaxiStand stand = EntityManager.GetComponentData<TaxiStand>(entity);
        // Restore only a value we can still identify as our own write. If the
        // current fee differs from LastAppliedFee, another system changed it
        // after our last pass and its value must win during cleanup.
        bool changed = PersistentStatePolicy.ShouldRestoreStandFee(
            baseline.SerializedVersion,
            stand.m_StartingFee,
            baseline.BaseFee,
            baseline.LastAppliedFee);
        if (changed)
        {
            stand.m_StartingFee = baseline.BaseFee;
            EntityManager.SetComponentData(entity, stand);
            if (!EntityManager.HasComponent<PathfindUpdated>(entity))
            {
                EntityManager.AddComponent<PathfindUpdated>(entity);
            }
        }

        EntityManager.RemoveComponent<TaxiStandFeeBaseline>(entity);
        return changed;
    }

    private void WarnQuarantinedBaseline(byte serializedVersion)
    {
        if (_hasLoggedQuarantinedBaseline)
        {
            return;
        }

        _hasLoggedQuarantinedBaseline = true;
        Mod.Log.Warn(
            $"Ignored an unsupported or malformed taxi-stand fee baseline (schema {serializedVersion}). "
            + "Its state was left untouched; reload the save with the mod version that created it.");
    }

    private static void LogChanges(Setting setting, int changed)
    {
        if (setting.DiagnosticLogging && changed > 0)
        {
            Mod.Log.Info($"Updated overload protection at {changed} taxi stands.");
        }
    }
}
