using System;
using System.Runtime.InteropServices;

namespace SuperLiteLethal
{
    /// <summary>
    /// Changes the load type of long sounds inside the engine right before it loads them, so that they are never decoded as a whole.
    /// It is only applied if the engine contains exactly the expected instructions.
    /// </summary>
    internal static class SoundLoader
    {
        // The start of the function that turns the load type into decoder flags. Every way to load a sound calls it, with the sound in rcx and rdi.
        private const int Site = 0xBDB7A0;
        private const int SiteLength = 6;
        private const int LengthOffset = 27;
        private const int FlagOffset = 56;
        private const uint AllocateNow = 0x3000;
        private const uint ExecuteReadWrite = 0x40;

        /// <summary>mov ecx, [rcx+98h]; lea eax, [rcx-4]; test eax, 0FFFFFFFAh.</summary>
        private static readonly byte[] expected = { 0x8B, 0x89, 0x98, 0x00, 0x00, 0x00, 0x8D, 0x41, 0xFC, 0xA9, 0xFA, 0xFF, 0xFF, 0xFF };

        private static readonly byte[] code =
        {
            0x80, 0x3D, 0x31, 0x00, 0x00, 0x00, 0x00, // cmp byte [enabled], 0
            0x74, 0x1F, // je original
            0x83, 0x7F, 0x4C, 0x00, // cmp dword [rdi+4Ch], 0 (load type: decompress on load)
            0x75, 0x19, // jne original
            0x83, 0xBF, 0x98, 0x00, 0x00, 0x00, 0x01, // cmp dword [rdi+98h], 1 (format: Vorbis)
            0x75, 0x10, // jne original
            0x81, 0x7F, 0x48, 0x00, 0x00, 0x00, 0x00, // cmp dword [rdi+48h], minimum length
            0x7C, 0x07, // jl original
            0xC7, 0x47, 0x4C, 0x01, 0x00, 0x00, 0x00, // mov dword [rdi+4Ch], 1 (compressed in memory)
            0x8B, 0x89, 0x98, 0x00, 0x00, 0x00, // original
            0xE9, 0x00, 0x00, 0x00, 0x00 // jmp back
        };

        private static IntPtr block;

        public static bool Installed => block != IntPtr.Zero;

        public static bool Active
        {
            set
            {
                if (Installed) Marshal.WriteByte(block, FlagOffset, value ? (byte)1 : (byte)0);
            }
        }

        public static bool Install()
        {
            IntPtr module = GetModuleHandle("UnityPlayer.dll");
            if (module == IntPtr.Zero || ImageSize(module) < Site + expected.Length) return false;
            IntPtr site = module + Site;
            for (int i = 0; i < expected.Length; i++)
            {
                if (Marshal.ReadByte(site, i) != expected[i]) return false;
            }
            IntPtr memory = AllocateNear(module);
            if (memory == IntPtr.Zero) return false;
            Marshal.Copy(code, 0, memory, code.Length);
            Marshal.Copy(BitConverter.GetBytes(CompactSounds.MinimumLength), 0, memory + LengthOffset, sizeof(float));
            Marshal.WriteInt32(memory, code.Length - 4, Distance(memory + code.Length, site + SiteLength));
            var jump = new byte[] { 0xE9, 0, 0, 0, 0, 0x90, expected[6], expected[7] };
            BitConverter.GetBytes(Distance(site + 5, memory)).CopyTo(jump, 1);
            if (!VirtualProtect(site, (UIntPtr)8, ExecuteReadWrite, out uint protection)) return false;
            // The site is aligned, so this replaces the instruction at once even if another thread is loading.
            Marshal.WriteInt64(site, BitConverter.ToInt64(jump, 0));
            VirtualProtect(site, (UIntPtr)8, protection, out _);
            FlushInstructionCache(GetCurrentProcess(), site, (UIntPtr)8);
            block = memory;
            Active = true;
            return true;
        }

        private static int ImageSize(IntPtr module)
        {
            int header = Marshal.ReadInt32(module, 0x3C);
            return Marshal.ReadInt32(module, header + 0x50);
        }

        private static int Distance(IntPtr from, IntPtr to) => checked((int)(to.ToInt64() - from.ToInt64()));

        /// <summary>Jumps reach 2 GB, so the new code has to be close to the engine.</summary>
        private static IntPtr AllocateNear(IntPtr module)
        {
            const long step = 0x10000;
            for (long distance = step; distance < 0x70000000; distance += step)
            {
                long address = module.ToInt64() - distance;
                if (address <= step) break;
                IntPtr memory = VirtualAlloc(new IntPtr(address), (UIntPtr)4096, AllocateNow, ExecuteReadWrite);
                if (memory != IntPtr.Zero) return memory;
            }
            return IntPtr.Zero;
        }

        [DllImport("kernel32", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string name);

        [DllImport("kernel32")]
        private static extern IntPtr VirtualAlloc(IntPtr address, UIntPtr size, uint type, uint protection);

        [DllImport("kernel32")]
        private static extern bool VirtualProtect(IntPtr address, UIntPtr size, uint protection, out uint previous);

        [DllImport("kernel32")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32")]
        private static extern bool FlushInstructionCache(IntPtr process, IntPtr address, UIntPtr size);
    }
}
