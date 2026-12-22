using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Th07DemoNative
{
    public struct SandboxProgress
    {
        public bool Ok;
        public int Stage;
        public int FramesThisStage;
        public int SpellActive;
        public int SpellIdx;
        public int SpellFrames;
        public int Bullets;
        public float Lives;
        public float BombsUsed;
        public float Deaths;
        public uint FrameCount;
    }

    public static class NativeHelper
    {
        const uint PROCESS_SET_INFORMATION = 0x0200;
        const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        const uint PROCESS_VM_OPERATION = 0x0008;
        const uint PROCESS_VM_READ = 0x0010;
        const uint PROCESS_VM_WRITE = 0x0020;
        const int ProcessPowerThrottling = 4;
        const uint EXECUTION_SPEED = 0x1;
        const uint IGNORE_TIMER_RESOLUTION = 0x4;
        const uint HIGH_PRIORITY_CLASS = 0x00000080;

        // Exact byte offsets inside Th07SandboxShm (pack(4), verified against Th07Shm.h)
        // Header: 16 ints (64B) + 8 ints (32B) + 5 uint64 (40B) = 136 bytes before ShmState st
        const int OFF_SHM_HEADLESS     = 16;
        const int OFF_SHM_PRESENTEVERY = 20;
        const int OFF_SHM_BOTATTACHED  = 24;
        const int OFF_SHM_SHUTDOWN     = 28;
        const int OFF_SHM_SKIPSOUND    = 56;
        const int OFF_SHM_NBULLETS     = 64;
        const int OFF_SHM_ST           = 136;

        // Offsets inside ShmState (relative to OFF_SHM_ST)
        const int OFF_ST_LIVES       = 12; // float
        const int OFF_ST_BOMBSUSED   = 20; // float
        const int OFF_ST_DEATHS      = 24; // float
        const int OFF_ST_STAGE       = 28; // int32
        const int OFF_ST_FS          = 32; // int32
        const int OFF_ST_SPELLFRAMES = 104; // int32
        const int OFF_ST_SPELLIDX    = 108; // int32
        const int OFF_ST_SPELLACTIVE = 116; // int32
        const int OFF_ST_FRAMECOUNT  = 124; // uint32

        [StructLayout(LayoutKind.Sequential)]
        struct POWER_THROTTLING_STATE { public uint Version; public uint ControlMask; public uint StateMask; }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetProcessInformation(IntPtr h, int cls, ref POWER_THROTTLING_STATE info, int size);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetProcessAffinityMask(IntPtr h, UIntPtr mask);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetPriorityClass(IntPtr h, uint prio);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetSystemCpuSetInformation(IntPtr info, uint bufLen, out uint retLen, IntPtr proc, uint flags);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool VirtualProtectEx(IntPtr hProcess, IntPtr addr, UIntPtr size, uint newProtect, out uint oldProtect);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool WriteProcessMemory(IntPtr hProcess, IntPtr addr, byte[] buf, int size, out IntPtr written);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool FlushInstructionCache(IntPtr hProcess, IntPtr baseAddr, UIntPtr size);

        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hAfter, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool SetWindowText(IntPtr hWnd, string text);

        public static ulong[] GetPCoreMasks()
        {
            uint len = 0;
            GetSystemCpuSetInformation(IntPtr.Zero, 0, out len, IntPtr.Zero, 0);
            if (len == 0) return new ulong[] { 0x3UL, 0xCUL, 0x30UL, 0xC0UL };
            IntPtr buf = Marshal.AllocHGlobal((int)len);
            try
            {
                if (!GetSystemCpuSetInformation(buf, len, out len, IntPtr.Zero, 0))
                    return new ulong[] { 0x3UL, 0xCUL, 0x30UL, 0xC0UL };
                int maxEff = 0;
                var entries = new List<Tuple<int, int, int>>();
                int off = 0;
                while (off < (int)len)
                {
                    int sz = Marshal.ReadInt32(buf, off);
                    if (sz <= 0) break;
                    int lp = Marshal.ReadByte(buf, off + 14);
                    int core = Marshal.ReadByte(buf, off + 15);
                    int eff = Marshal.ReadByte(buf, off + 18);
                    if (eff > maxEff) maxEff = eff;
                    entries.Add(Tuple.Create(lp, core, eff));
                    off += sz;
                }
                var coreMasks = new SortedDictionary<int, ulong>();
                foreach (var e in entries)
                {
                    if (e.Item3 == maxEff && e.Item1 < 64)
                    {
                        ulong cur = 0;
                        coreMasks.TryGetValue(e.Item2, out cur);
                        coreMasks[e.Item2] = cur | (1UL << e.Item1);
                    }
                }
                if (coreMasks.Count == 0) return new ulong[] { 0x3UL, 0xCUL, 0x30UL, 0xC0UL };
                var res = new ulong[coreMasks.Count];
                int idx = 0;
                foreach (var kv in coreMasks) res[idx++] = kv.Value;
                return res;
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        public static bool TuneProcess(int pid, ulong affinityMask)
        {
            IntPtr h = OpenProcess(PROCESS_SET_INFORMATION | PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return false;
            try
            {
                var st = new POWER_THROTTLING_STATE { Version = 1, ControlMask = EXECUTION_SPEED | IGNORE_TIMER_RESOLUTION, StateMask = 0 };
                SetProcessInformation(h, ProcessPowerThrottling, ref st, Marshal.SizeOf(typeof(POWER_THROTTLING_STATE)));
                SetPriorityClass(h, HIGH_PRIORITY_CLASS);
                if (affinityMask != 0) SetProcessAffinityMask(h, (UIntPtr)affinityMask);
                return true;
            }
            catch { return false; }
            finally { CloseHandle(h); }
        }

        public static bool RestoreGetInput(int pid)
        {
            IntPtr h = OpenProcess(PROCESS_VM_OPERATION | PROCESS_VM_WRITE, false, pid);
            if (h == IntPtr.Zero) return false;
            try
            {
                IntPtr wr;
                WriteProcessMemory(h, (IntPtr)0x004B9E68, new byte[] { 0, 0 }, 2, out wr);
                byte[] orig = new byte[] { 0x55, 0x8B, 0xEC, 0x81, 0xEC, 0x08, 0x01, 0x00 };
                uint oldp;
                if (!VirtualProtectEx(h, (IntPtr)0x00430B50, (UIntPtr)orig.Length, 0x40, out oldp)) return false;
                bool ok = WriteProcessMemory(h, (IntPtr)0x00430B50, orig, orig.Length, out wr);
                FlushInstructionCache(h, (IntPtr)0x00430B50, (UIntPtr)orig.Length);
                uint dummy;
                VirtualProtectEx(h, (IntPtr)0x00430B50, (UIntPtr)orig.Length, oldp, out dummy);
                return ok;
            }
            finally { CloseHandle(h); }
        }

        public static bool SetUseRelPath(int pid, byte val)
        {
            IntPtr h = OpenProcess(PROCESS_VM_OPERATION | PROCESS_VM_WRITE, false, pid);
            if (h == IntPtr.Zero) return false;
            try
            {
                IntPtr wr;
                return WriteProcessMemory(h, (IntPtr)0x00575C3C, new byte[] { val }, 1, out wr);
            }
            finally { CloseHandle(h); }
        }

        public static bool ClearMailbox(int pid)
        {
            IntPtr h = OpenProcess(PROCESS_VM_OPERATION | PROCESS_VM_WRITE, false, pid);
            if (h == IntPtr.Zero) return false;
            try
            {
                IntPtr wr;
                return WriteProcessMemory(h, (IntPtr)0x004B9E68, new byte[] { 0, 0 }, 2, out wr);
            }
            finally { CloseHandle(h); }
        }

        public static string PositionWindow(int pid, int x, int y, string title, bool bringFront)
        {
            try
            {
                var p = Process.GetProcessById(pid);
                IntPtr hwnd = IntPtr.Zero;
                for (int t = 0; t < 35; t++)
                {
                    p.Refresh();
                    if (p.MainWindowHandle != IntPtr.Zero) { hwnd = p.MainWindowHandle; break; }
                    Thread.Sleep(100);
                }
                if (hwnd == IntPtr.Zero) return "NO_HWND";
                ShowWindow(hwnd, 9);
                RECT rc;
                GetWindowRect(hwnd, out rc);
                int w = rc.Right - rc.Left;
                int h = rc.Bottom - rc.Top;
                uint flags = 0x0001u | 0x0040u | (bringFront ? 0u : 0x0010u);
                SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, flags);
                if (!string.IsNullOrEmpty(title)) SetWindowText(hwnd, title);
                if (bringFront) SetForegroundWindow(hwnd);
                return string.Format("pos=({0},{1}) size={2}x{3}", x, y, w, h);
            }
            catch (Exception ex) { return "ERR:" + ex.Message; }
        }

        public static string TileWindow2x2(int pid, int slotIdx, int ox, int oy, int gap, string title)
        {
            try
            {
                var p = Process.GetProcessById(pid);
                IntPtr hwnd = IntPtr.Zero;
                for (int t = 0; t < 35; t++)
                {
                    p.Refresh();
                    if (p.MainWindowHandle != IntPtr.Zero) { hwnd = p.MainWindowHandle; break; }
                    Thread.Sleep(100);
                }
                if (hwnd == IntPtr.Zero) return "NO_HWND";
                ShowWindow(hwnd, 9);
                RECT rc;
                GetWindowRect(hwnd, out rc);
                int w = rc.Right - rc.Left;
                int h = rc.Bottom - rc.Top;
                if (w < 400) w = 646;
                if (h < 300) h = 509;
                int col = slotIdx % 2;
                int row = slotIdx / 2;
                int x = ox + col * (w + gap);
                int y = oy + row * (h + gap);
                SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, 0x0001u | 0x0010u | 0x0040u);
                if (!string.IsNullOrEmpty(title)) SetWindowText(hwnd, title);
                return string.Format("pos=({0},{1}) size={2}x{3}", x, y, w, h);
            }
            catch (Exception ex) { return "ERR:" + ex.Message; }
        }

        public static SandboxProgress ReadSandboxProgress(int gpid)
        {
            var r = new SandboxProgress();
            try
            {
                using (var mmf = MemoryMappedFile.OpenExisting("Local\\Th07Sandbox_" + gpid, MemoryMappedFileRights.Read))
                using (var acc = mmf.CreateViewAccessor(0, 320, MemoryMappedFileAccess.Read))
                {
                    uint magic = acc.ReadUInt32(0);
                    if (magic != 0x54483037u) return r;
                    r.Bullets = acc.ReadInt32(OFF_SHM_NBULLETS);
                    r.Lives = acc.ReadSingle(OFF_SHM_ST + OFF_ST_LIVES);
                    r.BombsUsed = acc.ReadSingle(OFF_SHM_ST + OFF_ST_BOMBSUSED);
                    r.Deaths = acc.ReadSingle(OFF_SHM_ST + OFF_ST_DEATHS);
                    r.Stage = acc.ReadInt32(OFF_SHM_ST + OFF_ST_STAGE);
                    r.FramesThisStage = acc.ReadInt32(OFF_SHM_ST + OFF_ST_FS);
                    r.SpellFrames = acc.ReadInt32(OFF_SHM_ST + OFF_ST_SPELLFRAMES);
                    r.SpellIdx = acc.ReadInt32(OFF_SHM_ST + OFF_ST_SPELLIDX);
                    r.SpellActive = acc.ReadInt32(OFF_SHM_ST + OFF_ST_SPELLACTIVE);
                    r.FrameCount = acc.ReadUInt32(OFF_SHM_ST + OFF_ST_FRAMECOUNT);
                    r.Ok = true;
                }
            }
            catch { }
            return r;
        }

        // Cleanly detaches Th07Sandbox.dll mid-flight so th07.exe restores native 60fps rendering & audio!
        public static bool DetachSandboxToNative60(int gpid)
        {
            try
            {
                using (var mmf = MemoryMappedFile.OpenExisting("Local\\Th07Sandbox_" + gpid, MemoryMappedFileRights.ReadWrite))
                using (var acc = mmf.CreateViewAccessor(0, 128, MemoryMappedFileAccess.ReadWrite))
                {
                    if (acc.ReadUInt32(0) != 0x54483037u) return false;
                    acc.Write(OFF_SHM_SKIPSOUND, 0);
                    acc.Write(OFF_SHM_PRESENTEVERY, 1);
                    acc.Write(OFF_SHM_HEADLESS, 0);
                    acc.Write(OFF_SHM_BOTATTACHED, 0);
                    acc.Write(OFF_SHM_SHUTDOWN, 1);
                }
                ClearMailbox(gpid);
                SetUseRelPath(gpid, 0); // Restore TH07 authentic 60fps limiter!
                return true;
            }
            catch { return false; }
        }
    }
}
