using System.Collections.Generic;
using System.Diagnostics;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SuperLiteLethal
{
    /// <summary>
    /// The game was built without prepared collision meshes, so the engine builds each one on the main thread when its first object appears, for example while a dungeon is created.
    /// They are built on all cores during the loading screen instead. The engine reuses the result.
    /// </summary>
    public static class CollisionMeshes
    {
        private struct Work
        {
            public int Mesh;
            public MeshColliderCookingOptions Options;
            public bool Normal;
            public bool Convex;
        }

        private struct Job : IJobParallelFor
        {
            [ReadOnly] public NativeArray<Work> Items;

            public void Execute(int index)
            {
                Work work = Items[index];
                if (work.Normal) Physics.BakeMesh(work.Mesh, false, work.Options);
                if (work.Convex) Physics.BakeMesh(work.Mesh, true, work.Options);
            }
        }

        private static readonly Dictionary<int, Work> found = new Dictionary<int, Work>();
        private static readonly HashSet<int> done = new HashSet<int>();

        public static bool Enabled = true;

        public static void Start()
        {
            SceneManager.sceneLoaded += (scene, mode) =>
            {
                // This may unload meshes, which come back later with the same id but without their collision mesh.
                if (mode == LoadSceneMode.Single) done.Clear();
                Prepare();
            };
        }

        private static void Prepare()
        {
            if (!Enabled) return;
            foreach (MeshCollider collider in Resources.FindObjectsOfTypeAll<MeshCollider>())
            {
                // Objects in a scene already have theirs.
                if (collider.gameObject.scene.IsValid()) continue;
                Mesh mesh = collider.sharedMesh;
                if (mesh == null || !mesh.isReadable || done.Contains(mesh.GetInstanceID())) continue;
                int id = mesh.GetInstanceID();
                MeshColliderCookingOptions options = collider.cookingOptions;
                if (!found.TryGetValue(id, out Work work)) work = new Work { Mesh = id, Options = options };
                else if (work.Options != options) continue;
                if (collider.convex) work.Convex = true;
                else work.Normal = true;
                found[id] = work;
            }
            if (found.Count == 0) return;
            var time = Stopwatch.StartNew();
            var items = new NativeArray<Work>(found.Count, Allocator.TempJob);
            int count = 0;
            foreach (Work work in found.Values) items[count++] = work;
            new Job { Items = items }.Schedule(count, 1).Complete();
            items.Dispose();
            done.UnionWith(found.Keys);
            found.Clear();
            Plugin.Log.LogInfo($"{count} collision meshes prepared in {time.ElapsedMilliseconds} ms");
        }
    }
}
