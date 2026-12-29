using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SuperLiteLethal
{
    /// <summary>
    /// Ends the process once saving and disconnecting are done instead of waiting for Unity to free its memory.
    /// The operating system takes the memory back when the process ends, so there is no need to clean it up.
    /// </summary>
    public static class QuickExit
    {
        /// <summary>Time left for other quit handlers and for the disconnect message to reach the other players.</summary>
        private const int GraceMilliseconds = 500;

        private const uint ExecuteOnlyOnce = 8;

        private const string LethalPerformance = "LethalPerformance";

        private static bool gameSaved;
        private static bool quitting;
        private static bool exiting;

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(GameNetworkManager), "OnApplicationQuit"), postfix: new HarmonyMethod(typeof(QuickExit), nameof(OnGameSaved)));
            Application.quitting += OnQuitting;
        }

        private static void OnGameSaved()
        {
            gameSaved = true;
            TryExit();
        }

        private static void OnQuitting()
        {
            quitting = true;
            TryExit();
        }

        // The two signals can come in any order. Exit only after both of them.
        private static void TryExit()
        {
            if (exiting || !quitting || !gameSaved) return;
            exiting = true;
            try
            {
                if (!WriteDelayedSaves()) return;
                PlayerPrefs.Save();
                Plugin.Log.LogInfo("Everything is saved, closing now");
                FlushLog();
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Closing the normal way because saving first failed: {e}");
                return;
            }
            StartNativeTimer();
            new Thread(Exit) { IsBackground = true }.Start();
        }

        /// <summary>LethalPerformance collects saves and writes them when its component is disabled. Make it write them now.</summary>
        /// <returns>False if something may still be unsaved.</returns>
        private static bool WriteDelayedSaves()
        {
            Assembly assembly = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == LethalPerformance);
            if (assembly == null) return true;
            Type saver = assembly.GetType("LethalPerformance.SaveScheduleComponent");
            MethodInfo save = saver == null ? null : AccessTools.DeclaredMethod(saver, "OnDisable");
            Object[] savers = save == null ? new Object[0] : Resources.FindObjectsOfTypeAll(saver);
            if (savers.Length == 0)
            {
                Plugin.Log.LogWarning("Closing the normal way because LethalPerformance's delayed save was not found");
                return false;
            }
            foreach (Object instance in savers) save.Invoke(instance, null);
            return true;
        }

        /// <summary>
        /// Unity may stop the managed thread below before it can end the process. A Windows timer does not depend on it.
        /// TerminateProcess can be the callback itself because both take a pointer sized and an integer argument.
        /// </summary>
        private static void StartNativeTimer()
        {
            try
            {
                IntPtr terminate = GetProcAddress(GetModuleHandle("kernel32.dll"), "TerminateProcess");
                if (terminate != IntPtr.Zero) CreateTimerQueueTimer(out _, IntPtr.Zero, terminate, GetCurrentProcess(), GraceMilliseconds, 0, ExecuteOnlyOnce);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"No native exit timer: {e.Message}");
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string name);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
        private static extern IntPtr GetProcAddress(IntPtr module, string name);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll")]
        private static extern bool CreateTimerQueueTimer(out IntPtr timer, IntPtr queue, IntPtr callback, IntPtr parameter, uint dueTime, uint period, uint flags);

        private static void FlushLog()
        {
            foreach (DiskLogListener listener in BepInEx.Logging.Logger.Listeners.OfType<DiskLogListener>()) listener.LogWriter.Flush();
        }

        private static void Exit()
        {
            Thread.Sleep(GraceMilliseconds);
            Process.GetCurrentProcess().Kill();
        }
    }
}
