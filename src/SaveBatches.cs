using System;
using System.Collections.Generic;
using System.Reflection;
using ES3Internal;
using HarmonyLib;

namespace SuperLiteLethal
{
    /// <summary>
    /// The game reads, decrypts, merges, encrypts and writes the whole save file for every single value, about a hundred times at the end of a day.
    /// While one of the methods below runs, the file is kept in memory instead: it is read once, and written once if anything changed.
    /// </summary>
    public static class SaveBatches
    {
        private sealed class OpenFile
        {
            public ES3Settings Settings;
            public ES3File File;
            public Dictionary<string, byte[]> Before;
        }

        private static readonly AccessTools.FieldRef<ES3File, Dictionary<string, ES3Data>> valuesOf = AccessTools.FieldRefAccess<ES3File, Dictionary<string, ES3Data>>("cache");

        private static readonly HashSet<string> wholeFile = new HashSet<string> { "FileExists", "DeleteFile", "CopyFile", "RenameFile", "GetTimestamp", "GetKeys", "LoadRawBytes", "LoadRawString", "SaveRaw", "AppendRaw", "CreateBackup", "RestoreBackup", "CacheFile", "StoreCachedFile" };

        public static bool Enabled = true;

        /// <summary>The files of the running method by path, or null for those that the game has to handle itself.</summary>
        private static readonly Dictionary<string, OpenFile> open = new Dictionary<string, OpenFile>();
        private static readonly HashSet<MethodBase> repeatable = new HashSet<MethodBase>();
        private static bool active;
        private static bool internalWork;

        public static void Patch(Harmony harmony)
        {
            // LethalPerformance keeps save files in memory all the time.
            if (AccessTools.DeclaredMethod(typeof(ES3), "LethalPerformance_Save") != null) return;
            harmony.Patch(AccessTools.DeclaredConstructor(typeof(ES3Settings), new[] { typeof(string), typeof(ES3Settings) }), postfix: new HarmonyMethod(typeof(SaveBatches), nameof(AfterSettings)));
            foreach (MethodInfo method in AccessTools.GetDeclaredMethods(typeof(ES3)))
            {
                if (wholeFile.Contains(method.Name) && Array.Exists(method.GetParameters(), parameter => parameter.ParameterType == typeof(ES3Settings)))
                    harmony.Patch(method, prefix: new HarmonyMethod(typeof(SaveBatches), nameof(BeforeFileAccess)));
            }
            // These write the current state of the game, so they can run again without this feature if the file could not be written.
            repeatable.Add(Batch(harmony, typeof(GameNetworkManager), "SaveGame"));
            repeatable.Add(Batch(harmony, typeof(IngamePlayerSettings), "SaveSettingsToPrefs"));
            repeatable.Add(Batch(harmony, typeof(GameNetworkManager), "ResetSavedGameValues"));
            Batch(harmony, typeof(IngamePlayerSettings), "LoadSettingsFromPrefs");
            Batch(harmony, typeof(StartOfRound), "SetTimeAndPlanetToSavedSettings");
            Batch(harmony, typeof(StartOfRound), "LoadUnlockables");
            Batch(harmony, typeof(StartOfRound), "LoadShipGrabbableItems");
            Batch(harmony, typeof(StartOfRound), "LoadPlanetsMoldSpreadData");
            Batch(harmony, typeof(MoldSpreadManager), "Start");
            Batch(harmony, typeof(Terminal), "Start");
            Batch(harmony, typeof(HUDManager), "SetSavedValues");
        }

        private static MethodBase Batch(Harmony harmony, Type type, string name)
        {
            MethodInfo method = AccessTools.DeclaredMethod(type, name);
            // Close the file before other mods react to the save, for example to copy it.
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(SaveBatches), nameof(Open)) { priority = Priority.Last },
                postfix: new HarmonyMethod(typeof(SaveBatches), nameof(Close)) { priority = Priority.First },
                finalizer: new HarmonyMethod(typeof(SaveBatches), nameof(Close)));
            return method;
        }

        private static void Open(out bool __state)
        {
            __state = Enabled && !active;
            if (__state) active = true;
        }

        private static void Close(object __instance, MethodBase __originalMethod, ref bool __state)
        {
            if (!__state) return;
            __state = false;
            active = false;
            bool failed = false;
            foreach (KeyValuePair<string, OpenFile> entry in open)
            {
                if (entry.Value != null && !Write(entry.Key, entry.Value)) failed = true;
            }
            open.Clear();
            if (!failed) return;
            Enabled = false;
            if (repeatable.Contains(__originalMethod)) __originalMethod.Invoke(__instance, null);
        }

        private static bool Write(string path, OpenFile file)
        {
            ES3File.cachedFiles.Remove(path);
            if (!HasChanged(file)) return true;
            try
            {
                // Writes a new file next to the old one and then swaps them, like the game does for each value.
                file.File.Sync(file.Settings);
                return true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"FasterSaving is disabled: {e}");
                return false;
            }
        }

        /// <summary>Another mod wants the whole file while the game saves, for example to copy or delete it. It has to see the real one.</summary>
        private static void BeforeFileAccess(object[] __args)
        {
            if (!active) return;
            foreach (object argument in __args)
            {
                if (!(argument is ES3Settings settings) || settings.location != ES3.Location.Cache || !open.TryGetValue(settings.path, out OpenFile file) || file == null) continue;
                open.Remove(settings.path);
                if (!Write(settings.path, file)) Enabled = false;
                settings.location = ES3.Location.File;
            }
        }

        private static bool HasChanged(OpenFile file)
        {
            Dictionary<string, ES3Data> values = valuesOf(file.File);
            if (values.Count != file.Before.Count) return true;
            foreach (KeyValuePair<string, ES3Data> value in values)
            {
                if (!file.Before.TryGetValue(value.Key, out byte[] bytes) || !ReferenceEquals(bytes, value.Value.bytes)) return true;
            }
            return false;
        }

        /// <summary>Every access of the game to a save file starts by creating these settings.</summary>
        private static void AfterSettings(ES3Settings __instance, string path)
        {
            // Copies of settings are created without a path.
            if (path == null || !active || internalWork || __instance.location != ES3.Location.File) return;
            if (!open.TryGetValue(path, out OpenFile file))
            {
                file = Read(__instance);
                open.Add(path, file);
            }
            if (file != null) __instance.location = ES3.Location.Cache;
        }

        private static OpenFile Read(ES3Settings settings)
        {
            // Another mod already keeps this file in memory and may not have written it yet.
            if (ES3File.cachedFiles.ContainsKey(settings.path)) return null;
            internalWork = true;
            try
            {
                var own = (ES3Settings)settings.Clone();
                var file = new ES3File(own, true);
                var before = new Dictionary<string, byte[]>();
                foreach (KeyValuePair<string, ES3Data> value in valuesOf(file)) before.Add(value.Key, value.Value.bytes);
                ES3File.cachedFiles.Add(settings.path, file);
                return new OpenFile { Settings = own, File = file, Before = before };
            }
            catch (Exception e)
            {
                // The game has its own way to deal with damaged files.
                Plugin.Log.LogWarning($"{settings.path} is left to the game: {e.Message}");
                return null;
            }
            finally
            {
                internalWork = false;
            }
        }
    }
}
