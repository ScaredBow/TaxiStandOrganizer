using Game.Objects;
using Game.Prefabs;
using Game.Routes;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace TaxiStandOrganizer.Systems;

/// <summary>
/// Resolves taxi stops through their prefab transport type. This includes
/// roadside stands and stands embedded inside larger transport hubs.
/// </summary>
internal static class TaxiStandPositionIndex
{
    public static NativeList<float3> Collect(
        EntityManager entityManager,
        EntityQuery stopQuery,
        Allocator allocator)
    {
        using NativeArray<Entity> entities = stopQuery.ToEntityArray(Allocator.Temp);
        var positions = new NativeList<float3>(entities.Length, allocator);

        for (int i = 0; i < entities.Length; i++)
        {
            Entity stop = entities[i];
            TransportStop transportStop = entityManager.GetComponentData<TransportStop>(stop);
            const StopFlags requiredFlags = StopFlags.Active | StopFlags.AllowEnter;
            if ((transportStop.m_Flags & requiredFlags) != requiredFlags)
            {
                continue;
            }

            PrefabRef prefabRef = entityManager.GetComponentData<PrefabRef>(stop);

            if (!entityManager.HasComponent<TransportStopData>(prefabRef.m_Prefab))
            {
                continue;
            }

            TransportStopData stopData = entityManager.GetComponentData<TransportStopData>(prefabRef.m_Prefab);
            if (stopData.m_TransportType != TransportType.Taxi || !stopData.m_PassengerTransport)
            {
                continue;
            }

            positions.Add(entityManager.GetComponentData<Transform>(stop).m_Position);
        }

        return positions;
    }
}
