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

        using NativeArray<Entity> stands = _taxiStandQuery.ToEntityArray(Allocator.Temp);
        for (int i = 0; i < stands.Length; i++)
        {
            Entity entity = stands[i];
            TaxiStand stand = EntityManager.GetComponentData<TaxiStand>(entity);
            int waiting = EntityManager.GetComponentData<WaitingPassengers>(entity).m_Count;
            bool pressureRequested = waiting > setting.SoftQueueLimit
                && setting.MaximumCrowdingMarkupPercent > 0;

            TaxiStandFeeBaseline baseline;
            if (EntityManager.HasComponent<TaxiStandFeeBaseline>(entity))
            {
                baseline = EntityManager.GetComponentData<TaxiStandFeeBaseline>(entity);
            }
            else
            {
                if (!pressureRequested || stand.m_StartingFee == 0)
                {
                    continue;
                }

                baseline = new TaxiStandFeeBaseline
                {
                    BaseFee = stand.m_StartingFee,
                    LastAppliedFee = stand.m_StartingFee,
                };
                EntityManager.AddComponentData(entity, baseline);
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

            baseline.LastAppliedFee = desired;

            if (pressureRequested && desired != baseline.BaseFee)
            {
                EntityManager.SetComponentData(entity, baseline);
            }
            else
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
        TaxiStand stand = EntityManager.GetComponentData<TaxiStand>(entity);
        // Restore only a value we can still identify as our own write. If the
        // current fee differs from LastAppliedFee, another system changed it
        // after our last pass and its value must win during cleanup.
        bool changed = TaxiStandPolicy.ShouldRestoreCrowdingFee(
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

    private static void LogChanges(Setting setting, int changed)
    {
        if (setting.DiagnosticLogging && changed > 0)
        {
            Mod.Log.Info($"Updated overload protection at {changed} taxi stands.");
        }
    }
}
