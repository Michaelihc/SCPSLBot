using System.Collections.Generic;
using AdminToys;
using MapGeneration;
using PlaytestHarness.Core;
using UnityEngine;
using UnityEngine.AI;
using Platform = LabApi.Features.Wrappers.PrimitiveObjectToy;

namespace SCPSLBot.PlaytestScenarios.Scenarios;

public sealed class RuntimeTileUpdateScenario : Scenario
{
    public override string Name => "scpslbot-runtime-tile-update";
    public override FidelityRange Supported => FidelityRange.Only(Fidelity.Standard);
    public override string Description => "Follow a native static platform through addition, movement between tiles and removal.";
    public override bool IncludeInRunAll => false;
    public override float TimeoutSeconds => 150f;

    public override IEnumerator<float> Run(ScenarioContext ctx)
    {
        Issue2World.RequireNavigation(ctx);
        Issue2World.AddBot(ctx);
        var floors = new List<Vector3>();
        foreach (var room in RoomIdentifier.AllRoomIdentifiers)
        {
            if (room.Zone != FacilityZone.LightContainment || !NavMesh.SamplePosition(room.transform.position, out var hit, 3f, NavMesh.AllAreas))
                continue;
            var platform = hit.position + 10f * Vector3.up;
            if (NavMesh.SamplePosition(platform, out _, 3f, NavMesh.AllAreas)) continue;
            if (floors.TrueForAll(floor => Vector3.Distance(floor, hit.position) > 38f))
                floors.Add(hit.position);
            if (floors.Count == 3) break;
        }
        ctx.Require(floors.Count == 3, "three separated native floors with empty space above");
        var first = floors[0] + 10f * Vector3.up;
        var second = floors[1] + 10f * Vector3.up;
        var toy = Platform.Create(first - Vector3.up * 0.5f, Quaternion.identity, new Vector3(6f, 1f, 6f), networkSpawn: false);
        try
        {
            toy.Type = AdminToys.PrimitiveToyType.Cube;
            toy.Flags = PrimitiveFlags.Collidable;
            toy.IsStatic = true;
            toy.Spawn();
            yield return ctx.WaitUntil(() => WalkablePlatform(first), 40f, "the added platform has a traversable native navmesh");
            ctx.Require(floors.TrueForAll(OnMesh), "floors under and away from the added platform remain walkable");
            toy.Position = second - Vector3.up * 0.5f;
            Physics.SyncTransforms();
            yield return ctx.WaitUntil(() => !OnMesh(first) && WalkablePlatform(second), 40f, "moving the platform clears its old tile and builds its new tile");
            ctx.Require(floors.TrueForAll(OnMesh), "existing floors survive both tile updates");
            toy.Destroy();
            yield return ctx.WaitUntil(() => !OnMesh(second), 40f, "removing the platform clears its last tile");
            ctx.Require(floors.TrueForAll(OnMesh), "native floors in all three locations survive removal");
        }
        finally
        {
            if (!toy.IsDestroyed) toy.Destroy();
        }
    }

    private static bool OnMesh(Vector3 point) => NavMesh.SamplePosition(point, out _, 0.4f, NavMesh.AllAreas);

    private static bool WalkablePlatform(Vector3 center)
    {
        if (!NavMesh.SamplePosition(center - Vector3.right, out var a, 0.4f, NavMesh.AllAreas)
            || !NavMesh.SamplePosition(center + Vector3.right, out var b, 0.4f, NavMesh.AllAreas))
            return false;
        var path = new NavMeshPath();
        return NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;
    }
}
