using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Experimental.Rendering.RenderGraphModule;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace SuperLiteLethal
{
    /// <summary>
    /// HDRP rebuilds its color grading table every frame when color curves are used, and whenever two cameras take turns
    /// with different colors. The last few tables are kept and rebuilt only when their colors change.
    /// </summary>
    public static class GradingTables
    {
        private const int MaxTables = 4;

        private class Table
        {
            public RTHandle Texture;
            public int Settings;
            public long Curves;
            public bool Filled;
            public int LastUse;
        }

        public static bool Enabled = true;

        private static readonly List<Table> tables = new List<Table>(MaxTables);
        private static HDRenderPipeline owner;
        private static int uses;
        private static bool failed;

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HDRenderPipeline), "ColorGradingPass"), prefix: new HarmonyMethod(typeof(GradingTables), nameof(BeforeGrading)));
        }

        private static bool BeforeGrading(HDRenderPipeline __instance, RenderGraph renderGraph, HDCamera hdCamera, ref TextureHandle __result)
        {
            if (!Enabled || failed) return true;
            try
            {
                if (!UseTable(__instance, hdCamera)) return true;
                __result = renderGraph.ImportTexture(__instance.m_GradingAndTonemappingLUT);
                return false;
            }
            catch (Exception e)
            {
                // This runs in the middle of rendering, so after a single failure stop and leave it to HDRP.
                failed = true;
                Plugin.Log.LogError($"ReuseGradingTables is disabled: {e}");
                return true;
            }
        }

        /// <summary>Makes the matching table current. Returns false when HDRP still has to fill it.</summary>
        private static bool UseTable(HDRenderPipeline pipeline, HDCamera camera)
        {
            if (owner != pipeline) Reset(pipeline);
            int settings = pipeline.ComputeLUTHash(camera);
            long curves = HashCurves(pipeline.m_Curves);
            Table table = null;
            foreach (Table candidate in tables)
            {
                if (!candidate.Filled || candidate.Settings != settings || candidate.Curves != curves || !candidate.Texture.rt.IsCreated()) continue;
                table = candidate;
                break;
            }
            bool found = table != null;
            if (!found) table = Recycle(pipeline);
            table.LastUse = ++uses;
            table.Settings = settings;
            table.Curves = curves;
            table.Filled = true;
            pipeline.m_GradingAndTonemappingLUT = table.Texture;
            // A different hash makes HDRP fill the table.
            pipeline.m_LutHash = found ? settings : ~settings;
            return found;
        }

        private static void Reset(HDRenderPipeline pipeline)
        {
            // The old pipeline released the table that was current and the others belong to nobody.
            foreach (Table table in tables)
            {
                if (owner == null || table.Texture != owner.m_GradingAndTonemappingLUT) RTHandles.Release(table.Texture);
            }
            tables.Clear();
            tables.Add(new Table { Texture = pipeline.m_GradingAndTonemappingLUT });
            owner = pipeline;
        }

        private static Table Recycle(HDRenderPipeline pipeline)
        {
            Table oldest = tables[0];
            foreach (Table table in tables)
            {
                if (table.LastUse < oldest.LastUse) oldest = table;
            }
            if (!oldest.Filled || tables.Count >= MaxTables) return oldest;
            int size = pipeline.m_LutSize;
            var added = new Table
            {
                Texture = RTHandles.Alloc(size, size, size, dimension: TextureDimension.Tex3D, colorFormat: pipeline.m_LutFormat, filterMode: FilterMode.Bilinear, wrapMode: TextureWrapMode.Clamp, enableRandomWrite: true, name: "Color Grading Log Lut")
            };
            tables.Add(added);
            return added;
        }

        internal static long HashCurves(ColorCurves curves)
        {
            long hash = 17;
            hash = AddCurve(hash, curves.master.value);
            hash = AddCurve(hash, curves.red.value);
            hash = AddCurve(hash, curves.green.value);
            hash = AddCurve(hash, curves.blue.value);
            hash = AddCurve(hash, curves.hueVsHue.value);
            hash = AddCurve(hash, curves.hueVsSat.value);
            hash = AddCurve(hash, curves.satVsSat.value);
            return AddCurve(hash, curves.lumVsSat.value);
        }

        private static long AddCurve(long hash, TextureCurve curve)
        {
            if (curve == null) return Add(hash, 0f);
            hash = Add(hash, curve.length);
            hash = Add(hash, curve.m_ZeroValue);
            hash = Add(hash, curve.m_Range);
            hash = Add(hash, curve.m_Loop ? 1f : 0f);
            for (int i = 0; i < curve.length; i++)
            {
                Keyframe key = curve[i];
                hash = Add(hash, key.time);
                hash = Add(hash, key.value);
                hash = Add(hash, key.inTangent);
                hash = Add(hash, key.outTangent);
                hash = Add(hash, key.inWeight);
                hash = Add(hash, key.outWeight);
                hash = Add(hash, (int)key.weightedMode);
            }
            return hash;
        }

        private static long Add(long hash, float value)
        {
            return unchecked((hash ^ (uint)BitConverter.SingleToInt32Bits(value)) * 1099511628211L);
        }
    }
}
