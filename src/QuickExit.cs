using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SuperLiteLethal
{
    /// <summary>
    /// 저장과 접속 종료가 끝나면 Unity가 메모리를 정리하는 것을 기다리지 않고 프로세스를 끝낸다.
    /// 메모리는 프로세스가 끝나면 운영체제가 돌려받으므로 정리할 필요가 없다.
    /// </summary>
    public static class QuickExit
    {
        /// <summary>다른 종료 처리와 상대에게 보내는 접속 종료 알림이 끝나도록 기다리는 시간.</summary>
        private const int GraceMilliseconds = 500;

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

        // 두 신호가 오는 순서와 상관없이 둘 다 온 뒤에만 끝낸다.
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
            new Thread(Exit) { IsBackground = true }.Start();
        }

        /// <summary>LethalPerformance는 세이브를 모아 두었다가 자기 컴포넌트가 꺼질 때 파일에 쓴다. 그 저장을 지금 시킨다.</summary>
        /// <returns>아직 저장되지 않은 것이 있을 수 있으면 false.</returns>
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
