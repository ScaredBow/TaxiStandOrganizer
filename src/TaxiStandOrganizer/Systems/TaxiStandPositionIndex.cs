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
        // Every transport stop in the city passes through this scan, so the
        // three stop-side reads come from linear snapshots of the query rather
        // than a random entity lookup each. All three types are required by the
        // query, so index i names the same stop in every array. Only the prefab
        // lookup stays random, over the much smaller set of stop prefabs.
        using NativeArray<Game.Routes.TransportStop> stops =
            stopQuery.ToComponentDataArray<Game.Routes.TransportStop>(Allocator.Temp);
        using NativeArray<PrefabRef> prefabRefs =
            stopQuery.ToComponentDataArray<PrefabRef>(Allocator.Temp);
        using NativeArray<Transform> transforms =
            stopQuery.ToComponentDataArray<Transform>(Allocator.Temp);

        var positions = new NativeList<float3>(stops.Length, allocator);

        for (int i = 0; i < stops.Length; i++)
        {
            const StopFlags requiredFlags = StopFlags.Active | StopFlags.AllowEnter;
            if ((stops[i].m_Flags & requiredFlags) != requiredFlags)
            {
                continue;
            }

            Entity prefab = prefabRefs[i].m_Prefab;
            if (prefab == Entity.Null
                || !entityManager.Exists(prefab)
                || !entityManager.HasComponent<TransportStopData>(prefab))
            {
                continue;
            }

            TransportStopData stopData = entityManager.GetComponentData<TransportStopData>(prefab);
            if (stopData.m_TransportType != TransportType.Taxi || !stopData.m_PassengerTransport)
            {
                continue;
            }

            positions.Add(transforms[i].m_Position);
        }

        return positions;
    }
}
