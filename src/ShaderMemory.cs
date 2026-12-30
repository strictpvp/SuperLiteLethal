using System;
using System.Runtime.InteropServices;
using HarmonyLib;
using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>
    /// The engine stores the variants of a shader in compressed blocks and by default keeps every block unpacked for the whole session, although a variant is only read once, when it is first used.
    /// The main HDRP shader alone takes 340 MB that way. The engine can also keep only the last used blocks unpacked, which the game does not turn on.
    /// </summary>
    public static class ShaderMemory
    {
        private const string EngineVersion = "2022.3.62f2";
        /// <summary>Multiplied by the number of shader stage groups, which is 2 for the main shader. A block has 8 MB.</summary>
        private const int Blocks = 3;

        // Fields of the engine's variant storage. A block is an array: address, label, size, capacity.
        private const int StorageInShader = 0x78;
        private const int BlockCount = 0x10;
        private const int Lock = 0x40;
        private const int BlockSizes = 0xC0;
        private const int BlockSizeCount = 0xD0;
        private const int RecentBlocks = 0x100;
        private const int RecentBlockCount = 0x110;
        private const int HasSeparateBlocks = 0x12D;
        private const int KeepsAll = 0x12E;
        private const int BlockStride = 0x20;

        private const int FreeArray = 0x152600;
        private const int ResizeArray = 0x295460;
        private const int FindVariant = 0x5F4620;
        private const int ReplaceBlock = 0x5F4841;

        private static readonly byte[] freeArrayCode = { 0x40, 0x53, 0x48, 0x83, 0xEC, 0x30, 0x48, 0x8B, 0x11, 0x48, 0x8B, 0xD9, 0x48, 0x85, 0xD2, 0x74, 0x21, 0x0F, 0xB6, 0x41, 0x18 };
        private static readonly byte[] resizeArrayCode = { 0x48, 0x83, 0xEC, 0x38, 0x41, 0xB9, 0x04, 0x00, 0x00, 0x00, 0x48, 0xC7, 0x44, 0x24, 0x20, 0x04, 0x00, 0x00, 0x00, 0xE8 };
        private static readonly byte[] findVariantCode = { 0x48, 0x89, 0x5C, 0x24, 0x10, 0x48, 0x89, 0x74, 0x24, 0x18, 0x48, 0x89, 0x7C, 0x24, 0x20, 0x41, 0x54, 0x41, 0x56, 0x41, 0x57, 0x48, 0x83, 0xEC, 0x30 };
        private static readonly byte[] replaceBlockCode = { 0x4C, 0x8B, 0x87, 0x10, 0x01, 0x00, 0x00, 0x33, 0xD2, 0x4D, 0x85, 0xC0, 0x74, 0x2D };

        private static readonly AccessTools.FieldRef<UnityEngine.Object, IntPtr> pointerOf = AccessTools.FieldRefAccess<UnityEngine.Object, IntPtr>("m_CachedPtr");

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate void FreeArrayFunction(IntPtr array);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate void ResizeArrayFunction(IntPtr array, UIntPtr size, int exact);

        /// <summary>Has to run while the game starts, before anything is drawn and could read a variant at the same time.</summary>
        public static void Apply()
        {
            // Applies to every shader that is loaded from now on.
            Shader.maximumChunksOverride = Blocks;
            if (Application.platform != RuntimePlatform.WindowsPlayer || IntPtr.Size != 8 || Application.unityVersion != EngineVersion) return;
            IntPtr module = GetModuleHandle("UnityPlayer.dll");
            if (module == IntPtr.Zero || !Matches(module + FreeArray, freeArrayCode) || !Matches(module + ResizeArray, resizeArrayCode) || !Matches(module + FindVariant, findVariantCode) || !Matches(module + ReplaceBlock, replaceBlockCode)) return;
            var freeArray = Marshal.GetDelegateForFunctionPointer<FreeArrayFunction>(module + FreeArray);
            var resizeArray = Marshal.GetDelegateForFunctionPointer<ResizeArrayFunction>(module + ResizeArray);
            long saved = 0;
            foreach (Shader shader in Resources.FindObjectsOfTypeAll<Shader>())
            {
                IntPtr storage = Marshal.ReadIntPtr(pointerOf(shader), StorageInShader);
                if (storage != IntPtr.Zero) saved += Limit(storage, freeArray, resizeArray);
            }
            if (saved > 0) Plugin.Log.LogInfo($"Freed {saved >> 20} MB of unpacked shader variants");
        }

        /// <summary>Brings a storage that was loaded without a limit into the state that the engine creates with one.</summary>
        private static long Limit(IntPtr storage, FreeArrayFunction freeArray, ResizeArrayFunction resizeArray)
        {
            const int limit = Blocks * 2;
            long count = Marshal.ReadInt64(storage, BlockCount);
            if (count - 1 <= limit || count > 4096 || Marshal.ReadInt64(storage, BlockSizeCount) != count) return 0;
            if (Marshal.ReadByte(storage, KeepsAll) != 1 || Marshal.ReadByte(storage, HasSeparateBlocks) != 1 || Marshal.ReadInt64(storage, Lock) != 0 || Marshal.ReadInt64(storage, RecentBlockCount) != 0) return 0;
            IntPtr blocks = Marshal.ReadIntPtr(storage);
            IntPtr sizes = Marshal.ReadIntPtr(storage, BlockSizes);
            for (int i = 0; i < count; i++)
            {
                IntPtr block = blocks + i * BlockStride;
                if (Marshal.ReadIntPtr(block) == IntPtr.Zero || Marshal.ReadInt64(block, 0x10) != (uint)Marshal.ReadInt32(sizes, i * 4)) return 0;
            }
            resizeArray(storage + RecentBlocks, (UIntPtr)limit, 1);
            IntPtr recent = Marshal.ReadIntPtr(storage, RecentBlocks);
            if (recent == IntPtr.Zero) return 0;
            for (int i = 0; i < limit; i++) Marshal.WriteInt32(recent, i * 4, -1);
            Marshal.WriteInt64(storage, RecentBlockCount, limit);
            Marshal.WriteByte(storage, KeepsAll, 0);
            long freed = 0;
            // The first block is the index and stays.
            for (int i = 1; i < count; i++)
            {
                IntPtr block = blocks + i * BlockStride;
                freed += Marshal.ReadInt64(block, 0x10);
                freeArray(block);
                Marshal.WriteIntPtr(block, IntPtr.Zero);
                Marshal.WriteInt64(block, 0x10, 0);
                Marshal.WriteInt64(block, 0x18, 1);
            }
            return freed;
        }

        private static bool Matches(IntPtr address, byte[] code)
        {
            for (int i = 0; i < code.Length; i++)
            {
                if (Marshal.ReadByte(address, i) != code[i]) return false;
            }
            return true;
        }

        [DllImport("kernel32", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string name);
    }
}
