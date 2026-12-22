using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

// FastBoot: deterministic closed-loop menu launcher for pristine th07.exe.
// Uses REAL MainMenu.menuState (+0xD0F8), menuSubState (+0x08), stateTimer (+0xD0FC),
// keeps isAppActive=1 in RAM during boot (no disk patch on th07.exe!), patches
// Controller::GetInput (0x00430B50) to read mailbox 0x004B9E68, and leaves th07 running
// at Stage 1 with 60fps default (usesRelativePath=0).
//
// Usage: FastBoot.exe --game <path> --difficulty <0..3> --cfg <cfgPath> [--char <0..2>] [--shot <0..1>]
class FastBoot
{
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint a, bool inh, int pid);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadProcessMemory(IntPtr h, IntPtr addr, byte[] buf, int size, out IntPtr rd);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool WriteProcessMemory(IntPtr h, IntPtr addr, byte[] buf, int size, out IntPtr wr);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool VirtualProtectEx(IntPtr h, IntPtr addr, int size, uint np, out uint op);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool CloseHandle(IntPtr h);
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);

    const uint G_CHAIN = 0x00626218;
    const uint MAINMENU_ONUPDATE = 0x004554D6;
    const uint ADDR_GETINPUT = 0x00430B50;
    const uint ADDR_MAILBOX = 0x004B9E68;
    const uint ADDR_ISAPPACTIVE = 0x00575C28;
    const uint ADDR_USERELPATH = 0x00575C3C;
    const uint G_GAMEMANAGER = 0x00626270;

    const int OFF_MM_CURSOR = 0x00;
    const int OFF_MM_SUBSTATE = 0x08;
    const int OFF_MM_STATE = 0xD0F8;
    const int OFF_MM_TIMER = 0xD0FC;

    const int OFF_GM_GLOBALS = 0x08;
    const int OFF_GM_DIFF = 0x10;
    const int OFF_GM_FLAGS = 0x93D8;
    const int OFF_GM_FRAMES = 0x95E8;
    const int OFF_GM_STAGE = 0x95EC;
    const int OFF_ZG_LIVES = 0x5C;

    const ushort MB_Z = 0x0001;
    const ushort MB_UP = 0x0010;
    const ushort MB_DOWN = 0x0020;

    static IntPtr hp;

    static bool ReadBytes(uint addr, byte[] b)
    {
        IntPtr rd;
        return ReadProcessMemory(hp, (IntPtr)(int)addr, b, b.Length, out rd) && (int)rd == b.Length;
    }
    static uint ReadU32(uint addr)
    {
        byte[] b = new byte[4];
        return ReadBytes(addr, b) ? BitConverter.ToUInt32(b, 0) : 0xFFFFFFFFu;
    }
    static float ReadF32(uint addr)
    {
        byte[] b = new byte[4];
        return ReadBytes(addr, b) ? BitConverter.ToSingle(b, 0) : -999f;
    }
    static bool WriteBytes(uint addr, byte[] b)
    {
        IntPtr wr;
        return WriteProcessMemory(hp, (IntPtr)(int)addr, b, b.Length, out wr);
    }
    static void KeepActive()
    {
        WriteBytes(ADDR_ISAPPACTIVE, new byte[] { 1, 0, 0, 0 });
    }
    static void WriteMail(ushort mask)
    {
        WriteBytes(ADDR_MAILBOX, new byte[] { (byte)(mask & 0xFF), (byte)((mask >> 8) & 0xFF) });
    }
    static uint FindMainMenu()
    {
        uint cur = ReadU32(G_CHAIN + 0x14);
        for (int i = 0; i < 32 && cur != 0 && cur != G_CHAIN && cur != 0xFFFFFFFFu; i++)
        {
            uint cb = ReadU32(cur + 0x04);
            if (cb == MAINMENU_ONUPDATE) return ReadU32(cur + 0x1C);
            cur = ReadU32(cur + 0x14);
        }
        return 0;
    }
    static void PulseKey(ushort mask, int holdMs, int releaseMs)
    {
        KeepActive();
        WriteMail(mask);
        Thread.Sleep(holdMs);
        KeepActive();
        WriteMail(0);
        Thread.Sleep(releaseMs);
    }

    static bool ApplyInputPatch()
    {
        byte[] patch = { 0x0F, 0xB7, 0x05, 0x68, 0x9E, 0x4B, 0x00, 0xC3 };
        uint oldp;
        if (!VirtualProtectEx(hp, (IntPtr)(int)ADDR_GETINPUT, patch.Length, 0x40, out oldp)) return false;
        bool ok = WriteBytes(ADDR_GETINPUT, patch);
        uint dummy;
        VirtualProtectEx(hp, (IntPtr)(int)ADDR_GETINPUT, patch.Length, oldp, out dummy);
        if (!ok) return false;
        byte[] check = new byte[8];
        if (!ReadBytes(ADDR_GETINPUT, check)) return false;
        for (int i = 0; i < 8; i++) if (check[i] != patch[i]) return false;
        return true;
    }

    static bool WaitForMenuState(int wantState, int wantSub, int minTimer, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            KeepActive();
            uint mm = FindMainMenu();
            if (mm != 0)
            {
                int ms = (int)ReadU32(mm + OFF_MM_STATE);
                int sub = (int)ReadU32(mm + OFF_MM_SUBSTATE);
                int tmr = (int)ReadU32(mm + OFF_MM_TIMER);
                if (ms == wantState && (wantSub < 0 || sub == wantSub) && tmr >= minTimer)
                    return true;
            }
            Thread.Sleep(40);
        }
        return false;
    }

    static bool MoveCursorTo(int wantState, int wantCursor, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            KeepActive();
            uint mm = FindMainMenu();
            if (mm == 0) return false;
            int ms = (int)ReadU32(mm + OFF_MM_STATE);
            if (ms != wantState) return false;
            int cur = (int)ReadU32(mm + OFF_MM_CURSOR);
            if (cur == wantCursor) return true;
            PulseKey(cur < wantCursor ? MB_DOWN : MB_UP, 55, 140);
        }
        return false;
    }

    static bool AdvanceMenuState(int fromState, int toState, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            KeepActive();
            uint mm = FindMainMenu();
            if (toState < 0 && mm == 0) return true;
            if (mm != 0)
            {
                int ms = (int)ReadU32(mm + OFF_MM_STATE);
                if (toState >= 0 && ms == toState) return true;
                if (ms == fromState)
                {
                    PulseKey(MB_Z, 65, 220);
                    continue;
                }
            }
            Thread.Sleep(50);
        }
        uint mmEnd = FindMainMenu();
        return toState < 0 ? (mmEnd == 0) : (mmEnd != 0 && (int)ReadU32(mmEnd + OFF_MM_STATE) == toState);
    }

    static int Main(string[] args)
    {
        string gamePath = Environment.GetEnvironmentVariable("TH07_EXE") ?? "";
        string cfgPath = @"configs\lunatic.cfg";
        int diff = 3;
        int wantChar = 0; // 0=Reimu, 1=Marisa, 2=Sakuya
        int wantShot = 0; // 0=A, 1=B
        bool noKill = false;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--game" && i + 1 < args.Length) gamePath = args[++i];
            else if (args[i] == "--cfg" && i + 1 < args.Length) cfgPath = args[++i];
            else if (args[i] == "--difficulty" && i + 1 < args.Length) diff = int.Parse(args[++i]);
            else if (args[i] == "--char" && i + 1 < args.Length) wantChar = int.Parse(args[++i]);
            else if (args[i] == "--shot" && i + 1 < args.Length) wantShot = int.Parse(args[++i]);
            else if (args[i] == "--nokill") noKill = true;
        }
        if (string.IsNullOrEmpty(gamePath) || !File.Exists(gamePath))
        {
            Console.WriteLine("FASTBOOT_FAIL: pass --game <path-to-th07.exe> or set TH07_EXE");
            return 2;
        }

        timeBeginPeriod(1);
        try
        {
            var sw = Stopwatch.StartNew();
            if (!noKill)
            {
                foreach (var p in Process.GetProcessesByName("th07")) { try { p.Kill(); } catch { } }
                Thread.Sleep(1200);
            }

            string dstCfg = Path.Combine(Path.GetDirectoryName(gamePath), "th07.cfg");
            if (File.Exists(cfgPath))
            {
                bool needCopy = true;
                if (noKill && File.Exists(dstCfg))
                {
                    try
                    {
                        byte[] a = File.ReadAllBytes(cfgPath), b = File.ReadAllBytes(dstCfg);
                        if (a.Length == b.Length)
                        {
                            needCopy = false;
                            for (int k = 0; k < a.Length; k++) if (a[k] != b[k]) { needCopy = true; break; }
                        }
                    }
                    catch { needCopy = true; }
                }
                if (needCopy) File.Copy(cfgPath, dstCfg, true);
            }

            var psi = new ProcessStartInfo(gamePath)
            {
                WorkingDirectory = Path.GetDirectoryName(gamePath),
                UseShellExecute = true
            };
            var proc = Process.Start(psi);
            if (proc == null) { Console.WriteLine("FASTBOOT_FAIL reason=START_NULL"); return 1; }
            hp = OpenProcess(0x0400 | 0x0020 | 0x0008 | 0x0010, false, proc.Id);
            if (hp == IntPtr.Zero)
            {
                Console.WriteLine("FASTBOOT_FAIL reason=OPEN_FAIL");
                try { proc.Kill(); } catch { }
                return 1;
            }

            // Wait for MainMenu (state 0, sub 1, stateTimer >= 12)
            if (!WaitForMenuState(0, 1, 12, 20000))
            {
                Console.WriteLine("FASTBOOT_FAIL reason=NO_MAINMENU");
                try { proc.Kill(); } catch { }
                return 2;
            }
            if (!ApplyInputPatch())
            {
                Console.WriteLine("FASTBOOT_FAIL reason=INPUT_PATCH_FAIL");
                try { proc.Kill(); } catch { }
                return 2;
            }
            WriteMail(0);

            // Title (0): ensure cursor=0 (Start) -> advance to Difficulty (4)
            if (!MoveCursorTo(0, 0, 5000) || !AdvanceMenuState(0, 4, 6000))
            {
                Console.WriteLine("FASTBOOT_FAIL reason=STEP_TITLE_TO_DIFF");
                try { proc.Kill(); } catch { }
                return 3;
            }

            // Difficulty (4): wait subState=1 (stateTimer==30), ensure cursor=diff -> advance to Character (5)
            if (!WaitForMenuState(4, 1, 30, 6000) || !MoveCursorTo(4, diff, 5000) || !AdvanceMenuState(4, 5, 6000))
            {
                Console.WriteLine("FASTBOOT_FAIL reason=STEP_DIFF_TO_CHAR");
                try { proc.Kill(); } catch { }
                return 3;
            }

            // Character (5): wait subState=1, ensure cursor=wantChar -> advance to ShotType (6)
            if (!WaitForMenuState(5, 1, 30, 6000) || !MoveCursorTo(5, wantChar, 5000) || !AdvanceMenuState(5, 6, 6000))
            {
                Console.WriteLine("FASTBOOT_FAIL reason=STEP_CHAR_TO_SHOT");
                try { proc.Kill(); } catch { }
                return 3;
            }

            // ShotType (6): wait subState=1, ensure cursor=wantShot -> advance into gameplay (MainMenu gone)
            if (!WaitForMenuState(6, 1, 30, 6000) || !MoveCursorTo(6, wantShot, 5000) || !AdvanceMenuState(6, -1, 8000))
            {
                Console.WriteLine("FASTBOOT_FAIL reason=STEP_SHOT_TO_GAME");
                try { proc.Kill(); } catch { }
                return 3;
            }

            // Verify gameplay started (stage==1, diff==diff, flags==0x04, lives>0, frames advancing)
            WriteBytes(ADDR_USERELPATH, new byte[] { 0 }); // 60fps default
            int f1 = -1, f2 = -1, stg = -1, gd = -1;
            uint flg = 0;
            float lives = -1f;
            var vsw = Stopwatch.StartNew();
            while (vsw.ElapsedMilliseconds < 10000)
            {
                KeepActive();
                stg = (int)ReadU32(G_GAMEMANAGER + OFF_GM_STAGE);
                gd = (int)ReadU32(G_GAMEMANAGER + OFF_GM_DIFF);
                flg = ReadU32(G_GAMEMANAGER + OFF_GM_FLAGS);
                int fr = (int)ReadU32(G_GAMEMANAGER + OFF_GM_FRAMES);
                uint zg = ReadU32(G_GAMEMANAGER + OFF_GM_GLOBALS);
                lives = (zg != 0 && zg != 0xFFFFFFFFu) ? ReadF32(zg + OFF_ZG_LIVES) : -1f;
                bool okFlags = (flg & 0x04u) != 0 && (flg & 0x1Bu) == 0; // notInMenu & !practice/demo/replay/finished
                if (stg == 1 && gd == diff && okFlags && lives > 0f && fr >= 15)
                {
                    if (f1 < 0) f1 = fr;
                    else if (fr > f1 + 5) { f2 = fr; break; }
                }
                Thread.Sleep(80);
            }

            if (f2 < 0)
            {
                Console.WriteLine(string.Format("FASTBOOT_FAIL reason=VERIFY_TIMEOUT stage={0} diff={1} flags=0x{2:X} lives={3:F1} f1={4}", stg, gd, flg, lives, f1));
                try { proc.Kill(); } catch { }
                return 4;
            }

            Console.WriteLine("PID " + proc.Id);
            Console.WriteLine("MENU_OK");
            Console.WriteLine(string.Format("FASTBOOT_OK pid={0} stage={1} diff={2} flags=0x{3:X2} lives={4:F0} frames={5}->{6} ms={7}",
                proc.Id, stg, gd, flg, lives, f1, f2, sw.ElapsedMilliseconds));
            return 0;
        }
        finally
        {
            if (hp != IntPtr.Zero) { CloseHandle(hp); hp = IntPtr.Zero; }
            timeEndPeriod(1);
        }
    }
}
