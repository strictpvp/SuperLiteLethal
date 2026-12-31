using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace SuperLiteLethal
{
    [BepInPlugin(Guid, "SuperLiteLethal", "0.30.5")]
    [BepInDependency(FasterDeduplication.SpongeId, BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string Guid = "me.strictpvp.superlitelethal";

        internal static ManualLogSource Log { get; private set; }
        internal static ConfigEntry<bool> LimitPhysicsCatchUp { get; private set; }
        internal static ConfigEntry<bool> ShowFps { get; private set; }
        internal static ConfigEntry<ScreenCorner> FpsCorner { get; private set; }

        private void Awake()
        {
            Log = Logger;
            ConfigEntry<bool> skipEmptySlots = Config.Bind("CPU", "SkipEmptyPlayerSlots", true, "Skip the per-frame work of player slots that nobody uses");
            ConfigEntry<bool> stripLogs = Config.Bind("CPU", "StripDebugLogs", true, "Remove debug logs from code that runs often, including the string building");
            ConfigEntry<bool> hideLogs = Config.Bind("CPU", "HideDebugLogs", true, "Do not write the remaining debug logs. Warnings and errors are kept");
            ConfigEntry<bool> restingItems = Config.Bind("CPU", "RestingItems", true, "Reduce the per-frame work of items lying on the floor");
            ConfigEntry<bool> sightOrigin = Config.Bind("CPU", "ReuseSightOrigin", true, "Read the enemy eye position once within each player sight search");
            ConfigEntry<bool> occlusionQueries = Config.Bind("CPU", "BooleanOcclusionQueries", true, "Skip detailed hit data for audio and enemy sight checks that only test for obstruction");
            ConfigEntry<bool> audioFilters = Config.Bind("CPU", "SkipUnchangedAudioFilters", true, "Avoid writing unchanged reverb and low-pass filter values");
            ConfigEntry<bool> idleObjects = Config.Bind("CPU", "IdleWorldObjects", true, "Reduce repeated work of silent audio sources, open doors and the scan UI");
            ConfigEntry<bool> cacheSearches = Config.Bind("CPU", "CacheSceneSearches", true, "Let code that searches the whole scene for objects reuse its previous result");
            ConfigEntry<bool> repeatedWork = Config.Bind("CPU", "FixRepeatedWork", true, "Stop the map screen path, entrance searches and foliage material copies from being repeated every frame");
            ConfigEntry<bool> redundantUpdates = Config.Bind("CPU", "SkipRedundantUpdates", true, "Do not recompute resting ship furniture, cursor tips, numeric labels, HUD opacity and faded screen effects every frame");
            ConfigEntry<bool> nodeSorting = Config.Bind("CPU", "FasterNodeSorting", true, "Read each node position once when enemies sort path nodes. Mostly helps the host");
            ConfigEntry<bool> moldSearch = Config.Bind("CPU", "FasterVainShrouds", true, "Compare each vain shroud only with those near it when a moon with vain shrouds loads");
            ConfigEntry<bool> tileSearch = Config.Bind("CPU", "FasterRoomSearch", true, "Skip room searches outside the dungeon and track visited rooms when moving between them");
            ConfigEntry<bool> finishedAnimations = Config.Bind("CPU", "SleepFinishedAnimations", true, "Stop computing animations of lamps, doors, vents and HUD messages that have already ended. They wake up as soon as the game uses them");
            ConfigEntry<bool> layoutSorting = Config.Bind("CPU", "FasterLayoutSorting", true, "Reuse the depth of UI elements within each Unity layout sort");
            ConfigEntry<bool> parameterIds = Config.Bind("CPU", "CacheParameterIds", true, "Resolve constant animator and shader parameter names once for frequent updates");
            ConfigEntry<bool> volumeReset = Config.Bind("CPU", "FasterEffectBlending", true, "Reset only the effect settings that were changed before blending the effects of each camera, instead of all of them");
            LimitPhysicsCatchUp = Config.Bind("CPU", "LimitPhysicsCatchUp", true, "Catch up on at most 0.1 seconds of physics after a hitch. Below 10 FPS the game runs slower by that much");
            ConfigEntry<bool> quickStart = Config.Bind("Startup", "SkipLaunchScreen", true, "Show a loading screen instead of the launch mode window and go straight to the main menu in online mode. Turn off to play on LAN");
            ConfigEntry<bool> loadingDisplay = Config.Bind("HUD", "ShowLoadingProgress", true, "Show progress and each player's loading state in the bottom right corner while a planet loads. The progress is an estimate");
            ConfigEntry<bool> shadowReuse = Config.Bind("Experimental", "ReuseShadows", false, "Experimental. Keep the shadows of dungeon walls and floors and redraw only those of moving things every frame. Turn off if shadows look wrong");
            ConfigEntry<bool> emptyPasses = Config.Bind("GPU", "SkipEmptyPasses", true, "Skip creating and reading the buffers for decals, shadow masks and low resolution transparency when nothing uses them");
            ConfigEntry<bool> flatCameras = Config.Bind("GPU", "SimplifyFlatCameras", true, "Let cameras without 3D objects, such as the HUD and the map, skip the 3D rendering passes. Turn off if the HUD looks wrong");
            ConfigEntry<bool> shadowCulling = Config.Bind("GPU", "SkipOffscreenShadows", true, "Do not draw shadows that cannot reach anything on screen. Visible shadows stay the same");
            ConfigEntry<bool> sunShadows = Config.Bind("GPU", "SkipOffscreenSunShadows", true, "Do not draw trees, grass and buildings into the sun's shadows where their shadow cannot reach the screen. Visible shadows stay the same");
            ConfigEntry<bool> colorMips = Config.Bind("GPU", "SkipUnusedColorMips", true, "Do not make blurred smaller copies of the picture when no effect reads them. Turn off if an effect of another mod looks wrong");
            ConfigEntry<bool> constantExposure = Config.Bind("GPU", "SkipConstantExposure", true, "Do not measure the brightness of the picture while the game's limits leave only one possible result");
            ConfigEntry<bool> farSunShadows = Config.Bind("GPU", "AlternateFarSunShadows", false, "Draw each of the two farthest parts of the sun's shadows only every second frame. More FPS outdoors, but far shadows of moving things lag one frame and shadows at the edge of the screen can flicker while turning");
            ConfigEntry<bool> invisibleGlass = Config.Bind("GPU", "SkipInvisibleGlass", true, "Do not draw the condensation on the helmet glass while it is fully transparent. It still appears in rain and steam");
            ConfigEntry<bool> coveredPanels = Config.Bind("GPU", "SkipCoveredPanels", true, "Do not draw the full screen HUD panels that are completely hidden behind the game view");
            ConfigEntry<bool> depthMips = Config.Bind("GPU", "SkipUnusedDepthMips", true, "Do not make smaller copies of the depth buffer when no effect reads them");
            ConfigEntry<bool> hiddenHelmetCamera = Config.Bind("GPU", "SkipHiddenHelmetCamera", true, "Do not draw the radar camera in orbit while nobody looks at the screen, or the radar's helmet camera while its picture is hidden, which is the case when the radar follows you");
            ConfigEntry<bool> spreadMonitors = Config.Bind("GPU", "SpreadMonitorCameras", true, "Draw the pictures of the ship's monitors in different frames instead of all in the same one. Their frame rate stays the same");
            ConfigEntry<bool> stencilClear = Config.Bind("GPU", "SkipUnusedStencilClear", true, "Do not clear the stencil buffer for transparent objects when no effect reads it. Works together with SkipEmptyPasses");
            ConfigEntry<bool> blackLights = Config.Bind("GPU", "SkipBlackLights", true, "Do not compute lamps whose brightness is exactly 0 or draw their shadows");
            ConfigEntry<bool> depthCopy = Config.Bind("GPU", "SkipUnusedDepthCopy", true, "Do not copy the depth buffer into textures of which only the color is shown. Turn off if another mod needs that depth");
            ConfigEntry<bool> directHud = Config.Bind("GPU", "DrawHudDirectly", true, "Draw the HUD straight onto the screen instead of through the whole 3D pipeline. HDRP takes over whenever the HUD shows a 3D object or a color effect. Without the rounding errors of the color step, the picture gets about 1/255 darker");
            ConfigEntry<bool> neutralColors = Config.Bind("GPU", "SkipNeutralColors", false, "Skip the full screen color step of cameras without any color effect, such as the HUD camera outdoors. More FPS, but its rounding errors go away too, so the picture gets about 1 of 255 steps darker");
            ConfigEntry<bool> gradingTables = Config.Bind("GPU", "ReuseGradingTables", true, "Rebuild the color grading table only when the colors change instead of every frame");
            RenderQualityPatch.Mode = Config.Bind("GPU", "RenderQuality", RenderQuality.Original, "Original preserves quality. Performance drops screen-space lighting, reflections, contact shadows and lens blur. Minimum also removes shadow maps, bloom and skin scattering. Restart after changing.").Value;
            ConfigEntry<bool> unusedPasses = Config.Bind("GPU", "SkipUnusedPasses", true, "Turn off rendering passes that nothing on screen uses (motion vectors, skin buffers). They come back when needed");

            ConfigEntry<bool> fasterLoading = Config.Bind("Loading", "FasterLoading", true, "Do more loading work per frame so that the ship and planets load faster. The picture may stutter more while loading");
            ConfigEntry<bool> fasterDeduplication = Config.Bind("Loading", "FasterDeduplication", true, "Only with LethalSponge: find the same duplicate textures and meshes much faster, and leave the cleanup after each landing to the one at the end of the day");
            ConfigEntry<bool> compactSounds = Config.Bind("Memory", "CompactSounds", true, "Keep sounds longer than 2 seconds compressed in memory and decode them while they play. Saves several hundred MB and loading time. They sound the same");
            ConfigEntry<bool> compactShaders = Config.Bind("Memory", "CompactShaders", true, "Unpack only the parts of shaders that are being used instead of keeping all of them unpacked. Saves about 200 MB and does not change the picture");
            ConfigEntry<bool> compactReflections = Config.Bind("Memory", "CompactReflections", true, "Start with a small texture for reflections and enlarge it when needed, instead of always reserving about 700 MB of video memory");
            ConfigEntry<bool> compactShadows = Config.Bind("Memory", "CompactShadows", true, "Start with small textures for the shadows of lamps and enlarge them when needed. Saves about 100 MB in dungeons and does not change the picture. Not used together with ReuseShadows, which needs all of it");
            ConfigEntry<bool> compactBuffers = Config.Bind("Memory", "CompactBuffers", true, "Shrink the internal render buffers to the size of the game view. They otherwise stay as large as the window. Saves about 90 MB with a 1920x1080 window and a 1280x720 game view. The picture looks the same");
            ShowFps = Config.Bind("HUD", "ShowFps", true, "Show the FPS in a corner of the screen. Changes apply immediately");
            FpsCorner = Config.Bind("HUD", "FpsCorner", ScreenCorner.TopRight, "Corner in which the FPS is shown");

            var harmony = new Harmony(Guid);
            if (skipEmptySlots.Value) TryPatch("SkipEmptyPlayerSlots", () => EmptyPlayerSlots.Patch(harmony));
            if (stripLogs.Value) TryPatch("StripDebugLogs", () => DebugLogStripper.Patch(harmony, typeof(PumaAI), typeof(StingrayAI)));
            if (stripLogs.Value) TryPatch("StripRepeatedLogs", () => DebugLogStripper.PatchRepeatedMethods(harmony));
            if (cacheSearches.Value) TryPatch("CacheSceneSearches", () => SceneSearchCache.Patch(harmony));
            if (cacheSearches.Value) TryPatch("DryNodes", () => DryNodes.Patch(harmony));
            if (repeatedWork.Value) TryPatch("FixRepeatedWork", () => RepeatedWork.Patch(harmony));
            if (restingItems.Value) TryPatch("RestingItems", () => RestingItems.Patch(harmony));
            if (redundantUpdates.Value) TryPatch("SkipRedundantUpdates", () => RedundantUpdates.Patch(harmony));
            if (redundantUpdates.Value) TryPatch("DisplayNumbers", () => DisplayNumbers.Patch(harmony));
            if (redundantUpdates.Value) TryPatch("HudFades", () => HudFades.Patch(harmony));
            if (nodeSorting.Value) TryPatch("FasterNodeSorting", () => NodeSorting.Patch(harmony));
            if (moldSearch.Value) TryPatch("FasterVainShrouds", () => MoldSearch.Patch(harmony));
            if (tileSearch.Value) TryPatch("FasterRoomSearch", () => TileSearch.Patch(harmony));
            if (sightOrigin.Value) TryPatch("ReuseSightOrigin", () => SightOrigin.Patch(harmony));
            if (occlusionQueries.Value) TryPatch("BooleanOcclusionQueries", () => OcclusionQueries.Patch(harmony));
            if (audioFilters.Value) TryPatch("SkipUnchangedAudioFilters", () => AudioFilters.Patch(harmony));
            if (idleObjects.Value) TryPatch("IdleWorldObjects", () => IdleWorldObjects.Patch(harmony));
            if (RenderQualityPatch.Mode != RenderQuality.Original) TryPatch("RenderQuality", () => RenderQualityPatch.Patch(harmony));
            if (emptyPasses.Value) TryPatch("SkipEmptyPasses", () => EmptyPasses.Patch(harmony));
            if (flatCameras.Value) TryPatch("SimplifyFlatCameras", () => FlatCameras.Patch(harmony));
            if (shadowCulling.Value) TryPatch("SkipOffscreenShadows", () => ShadowCulling.Patch(harmony));
            if (sunShadows.Value) TryPatch("SkipOffscreenSunShadows", () => SunShadows.Patch(harmony));
            if (colorMips.Value) TryPatch("SkipUnusedColorMips", () => ColorMips.Patch(harmony));
            if (constantExposure.Value) TryPatch("SkipConstantExposure", () => ConstantExposure.Patch(harmony));
            if (farSunShadows.Value) TryPatch("AlternateFarSunShadows", () => FarSunShadows.Patch(harmony));
            if (invisibleGlass.Value) TryPatch("SkipInvisibleGlass", () => InvisibleGlass.Patch(harmony));
            if (coveredPanels.Value) TryPatch("SkipCoveredPanels", () => CoveredPanels.Patch(harmony));
            if (depthMips.Value) TryPatch("SkipUnusedDepthMips", () => DepthMips.Patch(harmony));
            if (blackLights.Value) TryPatch("SkipBlackLights", () => BlackLights.Patch(harmony));
            if (stencilClear.Value) TryPatch("SkipUnusedStencilClear", () => StencilClear.Patch(harmony));
            if (hiddenHelmetCamera.Value) TryPatch("SkipHiddenHelmetCamera", () => MonitorCameras.PatchHidden(harmony));
            if (spreadMonitors.Value) TryPatch("SpreadMonitorCameras", () => MonitorCameras.PatchSpread(harmony));
            if (depthCopy.Value) TryPatch("SkipUnusedDepthCopy", () => DepthCopy.Patch(harmony));
            if (directHud.Value) TryPatch("DrawHudDirectly", () => DirectHud.Patch(harmony));
            if (neutralColors.Value) TryPatch("SkipNeutralColors", () => NeutralColors.Patch(harmony));
            if (gradingTables.Value) TryPatch("ReuseGradingTables", () => GradingTables.Patch(harmony));
            if (hideLogs.Value) Debug.unityLogger.filterLogType = LogType.Warning;

            // Use a separate object that survives the game deleting the BepInEx object.
            var host = new GameObject("SuperLiteLethal") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(host);
            host.AddComponent<FrameRate>();
            host.AddComponent<FpsDisplay>();
            if (quickStart.Value)
            {
                TryPatch("SkipLaunchScreen", () =>
                {
                    QuickStart.Patch(harmony);
                    host.AddComponent<StartupScreen>();
                });
            }
            if (fasterDeduplication.Value) TryPatch("FasterDeduplication", () => FasterDeduplication.Patch(harmony));
            if (compactShaders.Value) TryPatch("CompactShaders", ShaderMemory.Apply);
            if (compactSounds.Value) TryPatch("CompactSounds", () => CompactSounds.Patch(harmony));
            if (compactShadows.Value && !shadowReuse.Value) TryPatch("CompactShadows", () =>
            {
                CachedShadowSize.Patch(harmony);
                LiveShadowSize.Patch(harmony);
            });
            if (compactBuffers.Value) TryPatch("CompactBuffers", () => BufferSize.Patch(harmony));
            if (compactReflections.Value) TryPatch("CompactReflections", () => ReflectionAtlas.Patch(harmony));
            if (fasterLoading.Value)
            {
                TryPatch("FasterLoading", () => FasterLoading.Patch(harmony));
                host.AddComponent<FasterLoading>();
            }
            if (finishedAnimations.Value)
            if (layoutSorting.Value) TryPatch("FasterLayoutSorting", () => LayoutSorting.Patch(harmony));
            if (parameterIds.Value) TryPatch("CacheParameterIds", () => ParameterIds.Patch(harmony));
            if (volumeReset.Value) TryPatch("FasterEffectBlending", () => VolumeReset.Patch(harmony));
            {
                TryPatch("SleepFinishedAnimations", () =>
                {
                    FinishedAnimations.Patch(harmony);
                    host.AddComponent<FinishedAnimations>();
                });
            }
            if (unusedPasses.Value) host.AddComponent<UnusedPasses>();
            if (loadingDisplay.Value)
            {
                TryPatch("ShowLoadingProgress", () => LoadingDisplay.Patch(harmony));
                host.AddComponent<LoadingDisplay>();
            }
            if (shadowReuse.Value)
            {
                TryPatch("ReuseShadows", () => ShadowReuse.Patch(harmony));
                host.AddComponent<ShadowReuse>();
            }
            Log.LogInfo("Loaded");
        }

        private static void TryPatch(string name, Action patch)
        {
            try
            {
                patch();
            }
            catch (Exception e)
            {
                Log.LogError($"{name} is disabled because patching failed: {e}");
            }
        }
    }
}
