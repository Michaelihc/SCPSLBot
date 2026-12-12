using System;
using System.Linq;
using AdminToys;
using UnityEngine;

namespace DuelArena;

internal static class ToyFactory
{
    // The official 15.0 server registers toys in LabAPI's prefab cache.
    internal static T Create<T>(Vector3 position, Quaternion rotation, Vector3 scale) where T : AdminToyBase
    {
        T prefab = LabApi.Features.Networking.SpawnablePrefabs.GetAll<T>().FirstOrDefault();
        if (prefab == null) throw new InvalidOperationException($"Server toy prefab is unavailable: {typeof(T).Name}");
        return LabApi.Features.Networking.SpawnablePrefabs.Spawn(prefab, position, rotation, scale, networkSpawn: false);
    }
}
