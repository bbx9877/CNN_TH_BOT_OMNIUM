using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;

// ---------------------------------------------------------------------------------------
// Program.cs: Entry point, clean CLI parser, and main per-frame control loop for the
// Dual-Engine Neuro-Symbolic TH07 AI (PlannerV3 + ReachGrid + ValNet v2 Basin-Net).
//
// Supported modes:
//   - Offline verification : --physicstest | --valnettest <bin> <parity> | --bctest <bin> <parity>
//   - Zero-intrusion live  : --bmsync --keepactive --meminput 4B9E68 [--pid <id>]
//   - Lockstep sandbox     : --sandbox [--sbxlag 0] [--sbxpresent 0] [--fixseed <n>]
// ---------------------------------------------------------------------------------------
partial class Bot
{
    static void PrintUsage()
    {
        Console.WriteLine("Th07Bot - Dual-Engine Neuro-Symbolic AI for Touhou 07 (PCB 1.00b)");
        Console.WriteLine("Offline tests:");
        Console.WriteLine("  --physicstest                           Run 36 physics, laser, curve & ReachGrid unit tests");
        Console.WriteLine("  --valnettest <model.bin> <parity.bin>   Verify ValNet C# vs PyTorch numerical parity & latency");
        Console.WriteLine("  --bctest <model.bin> <parity.bin>       Verify BCNet C# vs PyTorch numerical parity & latency");
        Console.WriteLine("Runtime modes:");
        Console.WriteLine("  --bmsync --keepactive --meminput 4B9E68 Zero-intrusion native 60fps mode");
        Console.WriteLine("  --sandbox [--sbxlag 0] [--sbxpresent N] Lockstep super-realtime sandbox mode");
        Console.WriteLine("  --pid <pid>                             Attach to a specific th07.exe PID");
        Console.WriteLine("Dual-Engine AI:");
        Console.WriteLine("  --plannerv3 / --plannerv3off            Enable/disable PlannerV3 H=26 beam search (default ON)");
        Console.WriteLine("  --pv3h <H> --pv3w <W> --pv3fast <0|1>   Horizon, beam width, and fast-pruning toggle");
        Console.WriteLine("  --lexcurve2                             Exact Curve2 command-bullet predictor (default ON with PlannerV3)");
        Console.WriteLine("  --reachgrid [--rgstride 2 --rgw 1.0 --rgpad 3.2] (Phase B: --rgw 0.50 --rgpad 1.5)");
        Console.WriteLine("  --valnet <path.bin> [--valnetstride 2 --valnetw 1.0 --valnetwall 1.0 --valnetalt 0.0] (Phase B: --valnetwall 1.10 --valnetalt 0.60)");
        Console.WriteLine("  --bconly <bcnet.bin>                    Run pure-NN BCNet negative baseline without symbolic shield");
        Console.WriteLine("Constraints & evaluation:");
        Console.WriteLine("  --nofocus --nofire --nobomb --nodbs     Challenge constraint switches (LNNNN = --nofocus --nofire)");
        Console.WriteLine("  --fixseed <seed> [--seedat 30]          Deterministic RNG seed injection");
        Console.WriteLine("  --recbin <out.trec> [--recstride 2]     Record binary TREC v1 trajectories for training");
        Console.WriteLine("  --log <path> --frames <N> --stopwhenfrozen <N> --stopatstage <S> --stopatfs <F>");
    }

    static void SetParam(string kv)
    {
        int eq = kv.IndexOf('=');
        if (eq <= 0) { Console.WriteLine("BAD_PARAM " + kv); return; }
        string k = kv.Substring(0, eq);
        string v = kv.Substring(eq + 1);
        var inv = CultureInfo.InvariantCulture;
        switch (k)
        {
            case "spawnVel": spawnVel = int.Parse(v); break;
            case "wallClamp": wallClamp = int.Parse(v); break;
            case "bottomMargin": bottomMargin = float.Parse(v, inv); break;
            case "aimW": aimW = float.Parse(v, inv); break;
            case "aimSkipStage": aimSkipStage = int.Parse(v); break;
            case "noBombK": noBombK = float.Parse(v, inv); break;
            case "pocChase": pocChase = int.Parse(v) != 0; break;
            case "focusDist": focusDist = float.Parse(v, inv); break;
            case "deathbombTicks": deathbombTicks = float.Parse(v, inv); break;
            case "collectGate": collectGate = int.Parse(v); break;
            case "readEvery": readEvery = int.Parse(v); break;
            case "salogDepth": break; // Accepted for compatibility with shared evaluator scripts
            default: Console.WriteLine("UNKNOWN_PARAM " + k); break;
        }
    }

    static string ParamString()
    {
        return string.Format(CultureInfo.InvariantCulture,
            "plannerv3={0} pv3h={1} pv3w={2} pv3fast={3} lexCurve2={4} noFocus={5} noFire={6} noBomb={7} " +
            "spawnVel={8} wallClamp={9} bottomMargin={10:F1} aimW={11:F1} lexPreOnline={12} " +
            "rg={13} rgw={14:F2} rgpad={15:F2} valnet={16} vnw={17:F2} vnwall={18:F2} vnalt={19:F2}",
            usePlannerV3 ? 1 : 0, pv3H, pv3BeamW, pv3Fast, lexCurve2 ? 1 : 0,
            noFocus ? 1 : 0, noFire ? 1 : 0, noBomb ? 1 : 0,
            spawnVel, wallClamp, bottomMargin, aimW, lexPreOnline,
            rgEnabled ? 1 : 0, rgW, rgPad, valNetLoaded ? 1 : 0, valNetW, valNetWallScale, valNetAltScale);
    }

    static void Main(string[] args)
    {
        var inv = CultureInfo.InvariantCulture;
        usePlannerV3 = true;

        // Pre-scan standalone offline modes
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            if (a == "--help" || a == "-h") { PrintUsage(); return; }
            if (a == "--physicstest") { PhysicsSelfTest(); return; }
            if (a == "--valnettest" && i + 2 < args.Length) { ValNetSelfTest(args[i + 1], args[i + 2]); return; }
            if (a == "--bctest" && i + 2 < args.Length) { BCNetSelfTest(args[i + 1], args[i + 2]); return; }
        }

        int maxFrames = 200000;
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            if (a == "--frames" && i + 1 < args.Length) maxFrames = int.Parse(args[++i]);
            else if (a == "--nofocus") noFocus = true;
            else if (a == "--nofire") noFire = true;
            else if (a == "--nobomb") noBomb = true;
            else if (a == "--nodbs") noDeathbomb = true;
            else if (a == "--nolasers") noLasers = true;
            else if (a == "--nocurve") noCurve = true;
            else if (a == "--lexnoinv") noInvModel = true;
            else if (a == "--lexcurveoff") lexCurve = false;
            else if (a == "--lexcurve2") lexCurve2 = true;
            else if (a == "--lexi" || a == "--lexifocus") { if (a == "--lexifocus" && i + 1 < args.Length) i++; }
            else if (a == "--lexih" && i + 1 < args.Length) lexiH = int.Parse(args[++i]);
            else if (a == "--lexpreonline" && i + 1 < args.Length) { lexPreOnline = int.Parse(args[++i]); lexPreOnlineExplicit = true; }
            else if (a == "--lexpad" && i + 1 < args.Length) lexPad = float.Parse(args[++i], inv);
            else if (a == "--plannerv3") usePlannerV3 = true;
            else if (a == "--plannerv3off") usePlannerV3 = false;
            else if (a == "--pv3h" && i + 1 < args.Length) pv3H = int.Parse(args[++i]);
            else if (a == "--pv3w" && i + 1 < args.Length) pv3BeamW = int.Parse(args[++i]);
            else if (a == "--pv3fast" && i + 1 < args.Length) pv3Fast = int.Parse(args[++i]);
            else if (a == "--sandbox") sandboxMode = true;
            else if (a == "--sbxlag" && i + 1 < args.Length) sbxInputLag = int.Parse(args[++i]);
            else if (a == "--sbxpresent" && i + 1 < args.Length) sbxPresentEvery = int.Parse(args[++i]);
            else if (a == "--sbxsound" && i + 1 < args.Length) sbxSkipSound = (int.Parse(args[++i]) != 0) ? 0 : 1;
            else if (a == "--bmsync") bmSync = true;
            else if (a == "--framelock") frameLock = true;
            else if (a == "--unthrottle") unthrottle = true;
            else if (a == "--pinmult") pinMult = true;
            else if (a == "--keepactive") keepActiveAddr = (int)ADDR_ISAPPACTIVE;
            else if (a == "--meminput" && i + 1 < args.Length) memInputAddr = Convert.ToInt32(args[++i], 16);
            else if (a == "--gameinput")
            {
                if (i + 1 < args.Length && args[i + 1].Length > 0 && args[i + 1][0] != '-')
                    gameInputAddr = Convert.ToInt32(args[++i], 16);
                else gameInputAddr = 0x4B9E50;
            }
            else if (a == "--pid" && i + 1 < args.Length) targetPid = int.Parse(args[++i]);
            else if (a == "--stopatstage" && i + 1 < args.Length) stopAtStage = int.Parse(args[++i]);
            else if (a == "--stopatfs" && i + 1 < args.Length) stopAtFs = int.Parse(args[++i]);
            else if (a == "--stopwhenfrozen" && i + 1 < args.Length) frozenLimit = int.Parse(args[++i]);
            else if (a == "--fixseed" && i + 1 < args.Length) fixSeed = int.Parse(args[++i]);
            else if (a == "--seedat" && i + 1 < args.Length) seedAt = int.Parse(args[++i]);
            else if (a == "--skip" && i + 1 < args.Length) skipOn = int.Parse(args[++i]);
            else if (a == "--salog" && i + 1 < args.Length) i++; // Accepted for compatibility
            else if (a == "--curvestat") curvestat = true;
            else if (a == "--log" && i + 1 < args.Length) logPath = args[++i];
            else if (a == "--recbin" && i + 1 < args.Length) recBinPath = args[++i];
            else if (a == "--recstride" && i + 1 < args.Length) recStride = int.Parse(args[++i]);
            else if (a == "--valnet" && i + 1 < args.Length) valNetPath = args[++i];
            else if (a == "--valnetstride" && i + 1 < args.Length) valNetStride = int.Parse(args[++i]);
            else if (a == "--valnetw" && i + 1 < args.Length) valNetW = float.Parse(args[++i], inv);
            else if (a == "--valnetwall" && i + 1 < args.Length)
            {
                valNetWallScale = float.Parse(args[++i], inv);
                if (valNetWallScale < 0f) valNetWallScale = 0f;
            }
            else if (a == "--valnetalt" && i + 1 < args.Length)
            {
                valNetAltScale = float.Parse(args[++i], inv);
                if (valNetAltScale < 0f) valNetAltScale = 0f;
            }
            else if (a == "--reachgrid") rgEnabled = true;
            else if (a == "--rgstride" && i + 1 < args.Length) { rgStride = int.Parse(args[++i]); if (rgStride < 1) rgStride = 1; }
            else if (a == "--rgw" && i + 1 < args.Length)
            {
                float v = float.Parse(args[++i], inv);
                if (!float.IsNaN(v) && !float.IsInfinity(v)) rgW = v < 0f ? 0f : v;
            }
            else if (a == "--rgpad" && i + 1 < args.Length)
            {
                float v = float.Parse(args[++i], inv);
                if (!float.IsNaN(v) && !float.IsInfinity(v)) rgPad = v < 0f ? 0f : (v > 12f ? 12f : v);
            }
            else if (a == "--rgwall" && i + 1 < args.Length)
            {
                float v = float.Parse(args[++i], inv);
                if (!float.IsNaN(v) && !float.IsInfinity(v)) rgWallScale = v < 0f ? -1f : v;
            }
            else if (a == "--rgalt" && i + 1 < args.Length)
            {
                float v = float.Parse(args[++i], inv);
                if (!float.IsNaN(v) && !float.IsInfinity(v)) rgAltScale = v < 0f ? -1f : v;
            }
            else if (a == "--bconly" && i + 1 < args.Length) bcNetPath = args[++i];
            else if (a == "--p" && i + 1 < args.Length)
            {
                if (args[i + 1] == "list") { Console.WriteLine(ParamString()); return; }
                SetParam(args[++i]);
            }
        }

        if (sandboxMode)
        {
            usePlannerV3 = true;
            frameLock = false;
            unthrottle = false;
            if (memInputAddr == 0) memInputAddr = 0x4B9E68;
        }
        if (usePlannerV3)
        {
            // TH07's calc chain has an exact 2-frame input buffer (Prio 0 -> Prio 16 -> Prio 8):
            // live --bmsync and --sandbox --sbxlag 0 both use lexPreOnline = 1.
            if (!lexPreOnlineExplicit) lexPreOnline = sandboxMode ? (1 + sbxInputLag) : 1;
            if (readEvery == 0) readEvery = 1;
            lexCurve2 = true;
        }
        if (bmSync && !sandboxMode)
        {
            try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.High; } catch { }
        }

        ResetLaserTracker();
        PlannerV3EnsureHorizon();
        PlannerV3Reset();

        // Attach to target th07.exe process
        var procs = Process.GetProcessesByName("th07");
        if (procs.Length == 0) { Console.WriteLine("NO_PROC"); return; }
        Process target = procs[0];
        if (targetPid != 0)
        {
            foreach (var pr in procs)
                if (pr.Id == targetPid) target = pr;
        }
        hwnd = target.MainWindowHandle;
        hProc = OpenProcess(0x0400 | 0x0020 | 0x0008 | 0x0010, false, target.Id);
        if (hProc == IntPtr.Zero) { Console.WriteLine("OPEN_FAIL"); return; }

        timeBeginPeriod(1);
        string logDir = Path.GetDirectoryName(logPath);
        if (!string.IsNullOrEmpty(logDir)) Directory.CreateDirectory(logDir);
        log = new StreamWriter(logPath, false);
        log.AutoFlush = true;

        RecBinOpen();
        if (!string.IsNullOrEmpty(valNetPath))
        {
            if (ValNetLoad(valNetPath))
                log.WriteLine(string.Format(inv, "VALNET_LOADED path={0} stride={1} w={2:F2}", valNetPath, valNetStride, valNetW));
            else
                log.WriteLine("VALNET_LOAD_FAIL path=" + valNetPath);
        }
        if (rgEnabled)
            log.WriteLine(string.Format(inv, "REACHGRID_ON stride={0} w={1:F2} pad={2:F2} wall={3:F2} alt={4:F2}",
                rgStride, rgW, rgPad, rgWallScale, rgAltScale));
        if (!string.IsNullOrEmpty(bcNetPath))
        {
            if (BCNetLoad(bcNetPath)) log.WriteLine("BCNET_LOADED path=" + bcNetPath);
            else log.WriteLine("BCNET_LOAD_FAIL path=" + bcNetPath);
        }

        if (!sandboxMode)
        {
            SetForegroundWindow(hwnd);
            Thread.Sleep(400);
        }
        else
        {
            if (!SbxAttach(target.Id))
            {
                log.WriteLine("SBX_ATTACH_FAIL pid=" + target.Id);
                Console.WriteLine("SBX_ATTACH_FAIL pid=" + target.Id);
                return;
            }
            log.WriteLine(string.Format("SANDBOX_ATTACHED pid={0} lag={1} presentEvery={2} pinMult={3} pv3Fast={4} lexPreOnline={5}",
                target.Id, sbxInputLag, sbxPresentEvery, pinMult ? 1 : 0, pv3Fast, lexPreOnline));
        }

        if (unthrottle)
        {
            byte[] ub = new byte[] { 1 };
            IntPtr uw;
            WriteProcessMemory(hProc, (IntPtr)(int)ADDR_USERELPATH, ub, 1, out uw);
            log.WriteLine("UNTHROTTLED via 0x" + ADDR_USERELPATH.ToString("X8"));
        }
        if (!noFire) SetZ(true);
        ReadShtData();

        int bombCooldown = 0, idleFrames = 0, dialogueFrames = 0;
        int lastFs = -1, frozenCount = 0, lastDecisionFs = -1, startStage = 0;
        bool seedDone = false;
        float maxPower = 0f, lastDeaths = 0f, minGap = 9999f;
        double gapSum = 0.0, closeCall = 0.0;
        long gapFrames = 0, statB = 0, statF = 0, statFB = 0, moveFrames = 0, focusFrames = 0;
        long moveFramesB = 0, focusFramesB = 0, goalFrames = 0, missedFrames = 0;
        const float CLOSE_REF = 12f;

        var swRun = Stopwatch.StartNew();
        uint lastBmUpd = bmSync ? ReadU32(ADDR_BM_UPDATE_COUNT) : 0u;

        // ---- Main per-frame decision loop ----------------------------------------------
        for (int f = 0; f < maxFrames; f++)
        {
            int sbxSeq = 0, sbxInvuln = 0;
            uint sbxGmFlags = 0;
            if (bmSync && !sandboxMode) lastBmUpd = ReadU32(ADDR_BM_UPDATE_COUNT);
            if (sandboxMode)
            {
                if (!SbxWaitFrame(out sbxSeq))
                {
                    log.WriteLine("SBX_TIMEOUT f=" + f);
                    break;
                }
            }

            long loopT0 = Stopwatch.GetTimestamp();
            if (!sandboxMode)
            {
                if (keepActiveAddr != 0) KeepActiveTick();
                if (memInputAddr == 0 && GetForegroundWindow() != hwnd) { SetForegroundWindow(hwnd); Thread.Sleep(20); }
            }

            long tS0 = Stopwatch.GetTimestamp();
            curFrame = f;
            GameState gs = sandboxMode ? ReadSandboxFrame(out sbxGmFlags, out sbxInvuln) : ReadState();
            kSkip = false;
            tStateTicks += Stopwatch.GetTimestamp() - tS0;
            giLive = gs.stage >= 1;

            if (stopAtFs > 0 && gs.framesThisStage >= stopAtFs)
            {
                log.WriteLine("STOP_AT_FS f=" + f + " fs=" + gs.framesThisStage);
                break;
            }
            if (startStage == 0 && gs.stage > 0) startStage = gs.stage;
            if (gs.stage > 0 && gs.stage != startStage)
            {
                log.WriteLine("STAGE_CHANGE f=" + f + " " + startStage + " -> " + gs.stage);
                startStage = gs.stage;
                ResetLaserTracker();
                if (stopAtStage > 0 && gs.stage >= stopAtStage) { log.WriteLine("STOP_AT_STAGE f=" + f); break; }
            }

            // Detect stage clear / frozen end screen
            if (frozenLimit > 0 && startStage >= 1)
            {
                if (gs.framesThisStage != lastFs) { lastFs = gs.framesThisStage; frozenCount = 0; }
                else frozenCount++;
                if (frozenCount > frozenLimit) { log.WriteLine("STAGE_FROZEN f=" + f + " fs=" + gs.framesThisStage); break; }
                uint gmFlagsNow = sandboxMode ? sbxGmFlags : ReadU32(G_GAMEMANAGER + OFF_GM_FLAGS);
                if (frozenCount > 60 && gs.lives > 0f && (gmFlagsNow & 0x10u) != 0)
                {
                    log.WriteLine(string.Format("CLEARED_STOP f={0} fs={1} stage={2} lives={3}", f, gs.framesThisStage, gs.stage, gs.lives));
                    break;
                }
            }

            // Optional deterministic RNG seed injection (non-sandbox mode)
            if (!sandboxMode && fixSeed >= 0 && !seedDone && gs.framesThisStage >= seedAt)
            {
                byte[] sb = new byte[8];
                sb[0] = (byte)(fixSeed & 0xFF); sb[1] = (byte)((fixSeed >> 8) & 0xFF);
                sb[2] = sb[0]; sb[3] = sb[1];
                IntPtr wr;
                WriteProcessMemory(hProc, (IntPtr)(int)G_RNG, sb, 8, out wr);
                seedDone = true;
                log.WriteLine("SEED_FIXED value=" + fixSeed + " at_fs=" + gs.framesThisStage);
            }

            bool diedThisFrame = false;
            if (gs.deaths > lastDeaths)
            {
                diedThisFrame = true;
                lastDeaths = gs.deaths;
                log.WriteLine(string.Format(inv,
                    "DEATH f={0} fs={1} stage={2} deaths={3:F0} lives={4:F0} bombs={5:F0} power={6:F1} ps={7} rt={8} p=({9:F1},{10:F1}) mb=0x{11:X3} kz={12}",
                    f, gs.framesThisStage, gs.stage, gs.deaths, gs.lives, gs.bombs, gs.power,
                    gs.playerState, gs.respawnTimer, gs.px, gs.py, lastMask, kZ ? 1 : 0));
            }
            if (gs.power > maxPower) maxPower = gs.power;

            // Optional frame lock when pacing without bmSync
            if (frameLock && gs.framesThisStage == lastDecisionFs)
            {
                PushInput();
                Thread.SpinWait(200);
                continue;
            }
            if (lastDecisionFs >= 0 && gs.framesThisStage > lastDecisionFs + 1)
                missedFrames += gs.framesThisStage - lastDecisionFs - 1;
            lastDecisionFs = gs.framesThisStage;

            if (!sandboxMode && pinMult)
            {
                byte[] fb = BitConverter.GetBytes(1.0f);
                IntPtr wp;
                WriteProcessMemory(hProc, (IntPtr)(int)(G_SUPERVISOR + OFF_FRAMERATE_MULT), fb, 4, out wp);
            }
            if (gs.lives <= 0f && startStage >= 1 && f > 120) { log.WriteLine("LIVES_ZERO f=" + f); break; }

            // Read world state (live RAM path; sandbox path already filled arrays in SbxReadAll)
            if (!sandboxMode)
            {
                if (f % 8 == 0) ReadShtData();
                long tE0 = Stopwatch.GetTimestamp();
                if (frameLock || readEvery > 0 || f % 2 == 0) { ReadBullets(); ReadEnemies(); }
                else Extrapolate();
                tEnemyTicks += Stopwatch.GetTimestamp() - tE0;

                long tL0 = Stopwatch.GetTimestamp();
                ReadLasers(gs.stage, gs.framesThisStage);
                tLaserTicks += Stopwatch.GetTimestamp() - tL0;

                if (f % 4 == 0) ReadItems();
            }

            int nb = nBullets;
            statF++;
            statB += nb;

            // Dialogue auto-advance via periodic Z release pulse (only when firing is allowed)
            bool quiet = (nb == 0 && nItems == 0);
            if (quiet) idleFrames++; else idleFrames = 0;
            bool inDialogue = idleFrames > 45 && (frozenCount < 15 || frozenCount > 60);
            bool dlgPulseZOff = false;
            if (inDialogue)
            {
                dialogueFrames++;
                if (!noFire)
                {
                    if (sandboxMode || bmSync) { if (idleFrames % 6 == 0) dlgPulseZOff = true; }
                    else if (idleFrames % 12 == 0) { SetZ(false); PushInput(); Thread.Sleep(30); SetZ(true); PushInput(); }
                }
            }

            if (bombCooldown > 0) bombCooldown--;

            // Item / POC target selection
            float px = gs.px, py = gs.py;
            lastPx = px; lastPy = py;
            float gx, gy;
            bool pursuing = ComputeGoal(px, py, gs.power, gs.bombs, gs.difficulty, gs.bossOk, gs.bossX, gs.bossY, out gx, out gy);
            if (pursuing) goalFrames++;

            bool inBorder = borderActive && gs.borderState == BSTATE_ACTIVE;
            bool noHazards = (nb + nEnemies + nSoftEnemies + nLaserCells + nLzRaw == 0);
            bool pv3SafeCol = noHazards || (pv3LastSurv >= pv3H && pv3LastNear >= 12f && pv3LastViable >= 6);
            bool collect = pursuing && !inBorder && (usePlannerV3 ? pv3SafeCol : true);
            float tgtX = collect ? gx : homeX;
            float tgtY = collect ? gy : homeY;

            // Spellcard transition logging
            if (gs.spellIdx != lastSpellIdx)
            {
                log.WriteLine(string.Format(inv,
                    "SPELL f={0} fs={1} stage={2} idx={3} active={4} sec={5} frames={6} hp={7}/{8} p={9:F1},{10:F1}",
                    f, gs.framesThisStage, gs.stage, gs.spellIdx, gs.spellActive ? 1 : 0, gs.spellSec,
                    gs.spellFrames, gs.bossLife, gs.bossMaxLife, px, py));
                lastSpellIdx = gs.spellIdx;
            }
            if (bossLogEvery > 0 && gs.bossOk && (f % bossLogEvery) == 0)
            {
                log.WriteLine(string.Format(inv,
                    "BOSS f={0} fs={1} stage={2} p=({3:F1},{4:F1}) boss=({5:F1},{6:F1}) hp={7}/{8} spell={9} sf={10}",
                    f, gs.framesThisStage, gs.stage, px, py, gs.bossX, gs.bossY,
                    gs.bossLife, gs.bossMaxLife, gs.spellIdx, gs.spellFrames));
            }

            // DPS X-alignment target (disabled under --nofire)
            bool bossAimOk = aimW > 0f && gs.bossOk
                             && (aimSkipStage <= 0 || gs.stage != aimSkipStage)
                             && py > gs.bossY + 24f
                             && gs.bossX > minX + 4f && gs.bossX < maxX - 4f;
            float aimTx = -1e9f;
            if (!noFire)
            {
                if (bossAimOk) aimTx = gs.bossX;
                else
                {
                    float bestArea = 0f;
                    for (int ei = 0; ei < nEnemies; ei++)
                    {
                        if (enemies[ei].y >= py) continue;
                        float area = enemies[ei].hw * enemies[ei].hh;
                        if (area > bestArea) { bestArea = area; aimTx = enemies[ei].x; }
                    }
                }
            }

            // Action-delay prefix & invulnerability window
            PopulateDelayPrefix();
            lexSafe = 0;
            if (!noInvModel && gs.playerState != PSTATE_ALIVE)
            {
                int invL = 999;
                if (gs.playerState == PSTATE_INVULNERABLE)
                {
                    invL = sandboxMode ? sbxInvuln : (int)ReadU32(G_PLAYER + OFF_PL_INVULN_CUR);
                    if (invL < 0 || invL > 600) invL = 0;
                    if (invL > invMaxSeen) invMaxSeen = invL;
                }
                lexSafe = invL < lexiH ? invL : lexiH;
                if (lexSafe < 0) lexSafe = 0;
                invSafeFrames++;
            }

            // ---- Dual-Engine Decision --------------------------------------------------
            long tD0 = Stopwatch.GetTimestamp();
            int bestDir = 0;
            bool nextFocus = false;

            if (bcNetLoaded)
            {
                // Pure-NN behavioral cloning negative baseline (zero symbolic shield)
                bestDir = BCNetChooseLive(px, py, nb, nEnemies);
                nextFocus = false;
                pv3LastSurv = 999;
            }
            else if (!noHazards && usePlannerV3)
            {
                if (valNetLoaded) ValNetUpdateLive(gs.stage, gs.framesThisStage, nb, nEnemies);
                if (rgEnabled) ReachGridUpdateLive(gs.stage, gs.framesThisStage, nb, nEnemies);

                PlannerV3Choose(px, py, playerSpeed, speedDiagonal, nb, nEnemies, nLaserCells,
                                aimTx, collect, tgtX, tgtY, gs.power, gs.bombs, inBorder, gs.bossOk,
                                out bestDir, out nextFocus);
            }
            else
            {
                // Completely clear frame: steer smoothly to item/POC target or home position
                float freeTgtX = (!collect && aimTx > -1e8f) ? aimTx : tgtX;
                bestDir = PickFreeMoveDir(px, py, freeTgtX, tgtY, playerSpeed, speedDiagonal);
                nextFocus = false;
                pv3LastSurv = pv3H;
                pv3LastViable = 9;
                pv3LastNear = 99f;
            }

            useFocus = !noFocus && nextFocus;
            lastDir = bestDir;
            tDecideTicks += Stopwatch.GetTimestamp() - tD0;

            // Track clearance telemetry on hazard frames
            if (nb > 0)
            {
                statFB++;
                if (bestDir != 0) moveFramesB++;
                if (useFocus) focusFramesB++;
                float clr = Clearance(px, py, 999f);
                if (clr < 900f)
                {
                    gapSum += clr; gapFrames++;
                    if (clr < minGap) minGap = clr;
                    if (clr < CLOSE_REF) closeCall += CLOSE_REF - clr;
                }
            }

            // Border telemetry
            bool nowBorder = gs.borderState == BSTATE_ACTIVE;
            if (nowBorder) borderFrames++;
            if (nowBorder && !lastBorderActive)
            {
                borderStartF = f;
                log.WriteLine(string.Format(inv, "BORDER_ON f={0} fs={1} stage={2} bombs={3:F0} lives={4:F0} nb={5}",
                    f, gs.framesThisStage, gs.stage, gs.bombs, gs.lives, nb));
            }
            else if (!nowBorder && lastBorderActive)
            {
                log.WriteLine(string.Format(inv, "BORDER_OFF f={0} fs={1} held={2} nb={3} bombs={4:F0} lives={5:F0} inv={6}",
                    f, gs.framesThisStage, f - borderStartF, nb, gs.bombs, gs.lives, gs.borderInvuln));
            }
            lastBorderActive = nowBorder;

            // Safety Bomb / Deathbomb gate (strictly suppressed during border, invuln, and --nobomb)
            bool borderSafe = borderActive && (gs.borderState == BSTATE_ACTIVE || gs.borderInvuln > 0);
            bool dbState = !noDeathbomb && gs.playerState == PSTATE_DEAD && gs.respawnTimer > 0;
            bool bInv = !noInvModel && (gs.playerState == PSTATE_INVULNERABLE
                                     || gs.playerState == PSTATE_SPAWNING
                                     || gs.playerState == PSTATE_BORDER);
            bool predBomb = usePlannerV3 && !bcNetLoaded && (pv3LastSurv <= 2 && pv3LastViable == 0);
            if (borderSafe && (predBomb || dbState)) borderSuppressed++;
            if (bInv && bombCooldown == 0 && gs.bombs > 0f && (predBomb || dbState)) bombSuppInv++;

            bool bombed = false;
            if (!noBomb && bombCooldown == 0 && gs.bombs > 0f && !borderSafe && !bInv && (predBomb || dbState))
            {
                TapX();
                bombed = true;
                bombCooldown = 45;
                log.WriteLine(string.Format(inv,
                    "BOMB f={0} db={1} bs={2} p={3:F0},{4:F0} nb={5} power={6:F1} mb=0x{7:X3} stage={8} spell={9} surv={10} viab={11} near={12:F1} pred={13}",
                    f, dbState ? 1 : 0, gs.borderState, px, py, nb, gs.power, lastMask,
                    gs.stage, gs.spellActive ? gs.spellIdx : -1, pv3LastSurv, pv3LastViable, pv3LastNear, predBomb ? 1 : 0));
            }

            // Issue input commands (Shift & Z MUST be updated before PushInput)
            int mgx = bombed ? 0 : Math.Sign(DIRX[bestDir]);
            int mgy = bombed ? 0 : Math.Sign(DIRY[bestDir]);
            kSkip = (skipOn != 0 && gs.stage >= 1 && nb == 0);
            SetDir(mgx < 0, mgx > 0, mgy < 0, mgy > 0);
            SetShift(!noFocus && useFocus);
            SetZ(!noFire && !dlgPulseZOff);
            PushInput();
            RecordCommandHistory(bestDir, useFocus);

            if (recBw != null)
                RecBinTick(gs, px, py, nb, nEnemies, bestDir, useFocus, bombed, dbState, diedThisFrame, inBorder, predBomb);

            if (useFocus) focusFrames++;
            if (mgx != 0 || mgy != 0) moveFrames++;

            long workTicks = Stopwatch.GetTimestamp() - loopT0;

            // End-of-frame synchronization
            if (sandboxMode)
            {
                SbxCommit(lastMask, sbxSeq);
            }
            else if (bmSync)
            {
                // Zero-intrusion native 60fps sync: wait for BulletManager::OnUpdate() (Prio 12)
                long bmT0 = Stopwatch.GetTimestamp();
                long bmSleepCut = Stopwatch.Frequency * 10 / 1000;
                long bmTimeout = Stopwatch.Frequency * 22 / 1000;
                while (true)
                {
                    if (ReadU32(ADDR_BM_UPDATE_COUNT) != lastBmUpd) break;
                    long el = Stopwatch.GetTimestamp() - bmT0;
                    if (el >= bmTimeout) break;
                    if (el < bmSleepCut) Thread.Sleep(1);
                    else Thread.SpinWait(50);
                }
            }
            else if (frameLock)
            {
                Thread.SpinWait(200);
            }
            else
            {
                uint fsBefore = ReadU32(G_GAMEMANAGER + OFF_GM_FRAMES);
                for (int spin = 0; spin < 200000; spin++)
                {
                    if (ReadU32(G_GAMEMANAGER + OFF_GM_FRAMES) != fsBefore) break;
                    Thread.SpinWait(20);
                }
            }

            tWorkTicks += workTicks;
            tLoopTicks += Stopwatch.GetTimestamp() - loopT0;
            loopN++;
        }

        // ---- Clean shutdown & summary metrics ------------------------------------------
        if (sandboxMode) SbxDetach();
        GameState e = ReadState();
        SetDir(false, false, false, false);
        SetShift(false);
        SetZ(false);
        if (memInputAddr != 0) { bombHold = 0; PushInput(); }

        double freqMs = 1000.0 / Stopwatch.Frequency;
        double denom = loopN > 0 ? loopN : 1.0;
        log.WriteLine("PARAMS " + ParamString());
        log.WriteLine(string.Format(inv,
            "DONE diff={0} stage={1} retries={2} deaths={3} lives={4} bombs={5} bombsUsed={6} " +
            "maxPower={7:F1} endPower={8:F1} score={9} graze={10} avgBullets={11:F1} " +
            "focus={12:P1} moving={13:P1} collect={14:P1} dialogue={15:P1} " +
            "[gameplay {16}f moving={17:P1} focus={18:P1}] minGap={19:F2} meanGap={20:F2} closeCall={21:F0} " +
            "borderFrames={22} bombSuppressed={23} invSafeFrames={24} bombSuppInv={25} " +
            "readMs={26:F3} enemyMs={27:F3} laserMs={28:F3} decMs={29:F3} workMs={30:F3} loopMs={31:F3} " +
            "missedGameFrames={32} decisions={33} gameFps={34:F0} wallSec={35:F1} keepActiveFixes={36}",
            e.difficulty, e.stage, e.retries, (int)e.deaths, (int)e.lives, (int)e.bombs, (int)e.bombsUsed,
            maxPower, e.power, e.score, e.graze, statF > 0 ? (float)statB / statF : 0f,
            statF > 0 ? (double)focusFrames / statF : 0.0,
            statF > 0 ? (double)moveFrames / statF : 0.0,
            statF > 0 ? (double)goalFrames / statF : 0.0,
            statF > 0 ? (double)dialogueFrames / statF : 0.0,
            statFB,
            statFB > 0 ? (double)moveFramesB / statFB : 0.0,
            statFB > 0 ? (double)focusFramesB / statFB : 0.0,
            minGap > 9990f ? -1f : minGap,
            gapFrames > 0 ? gapSum / gapFrames : 0.0,
            closeCall,
            borderFrames, borderSuppressed, invSafeFrames, bombSuppInv,
            statF > 0 ? tReadTicks * freqMs / statF : 0.0,
            tEnemyTicks * freqMs / denom,
            tLaserTicks * freqMs / denom,
            tDecideTicks * freqMs / denom,
            tWorkTicks * freqMs / denom,
            tLoopTicks * freqMs / denom,
            missedFrames, loopN,
            swRun.Elapsed.TotalSeconds > 0 ? statF / swRun.Elapsed.TotalSeconds : 0.0,
            swRun.Elapsed.TotalSeconds,
            kaFixes));

        if (curvestat) C2Stat();
        if (usePlannerV3) PlannerV3Stat();
        if (valNetLoaded) ValNetStat();
        if (rgEnabled) ReachGridStat();
        if (bcNetLoaded) BCNetStat();
        RecBinClose();
        log.Close();
        timeEndPeriod(1);
        Console.WriteLine("DONE");
    }

    static GameState ReadSandboxFrame(out uint gmFlags, out int invuln)
    {
        GameState gs;
        SbxReadAll(out gs, out gmFlags, out invuln);
        return gs;
    }
}
