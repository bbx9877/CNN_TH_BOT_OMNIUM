using System;
using System.IO;
using System.Runtime.InteropServices;

// ---------------------------------------------------------------------------------------
// BotTypes.cs: Shared constants, TH07 (PCB 1.00b) memory layout, core structs,
// Win32 interop declarations, and runtime configuration for the Dual-Engine AI.
//
// All memory offsets match the TH07 1.00b binary layout and are verified offline
// by PhysicsTest.cs (36/36 unit tests).
// ---------------------------------------------------------------------------------------
partial class Bot
{
    // ---- Win32 P/Invoke (zero-intrusion RPM/WPM + SendInput + high-res timer) ----------
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint a, bool inh, int pid);
    [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr h, IntPtr addr, byte[] buf, int size, out IntPtr read);
    [DllImport("kernel32.dll")] static extern bool WriteProcessMemory(IntPtr h, IntPtr addr, byte[] buf, int size, out IntPtr written);
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }

    // ---- TH07 1.00b static global addresses & struct offsets ---------------------------
    const uint G_PLAYER = 0x004BDAD8;          // sizeof(Player) = 0xB7E78
    const uint G_ITEMMANAGER = 0x00575C70;     // sizeof(Item) = 0x288, MAX_ITEMS = 1100
    const uint G_GAMEMANAGER = 0x00626270;     // sizeof(GameManager) = 0x9644
    const uint G_GUI = 0x0049FBF0;             // sizeof(Gui) = 0x94
    const uint G_RNG = 0x0049FE20;             // Rng { u16 seed, u16 backup, u32 count }
    const uint G_SUPERVISOR = 0x00575950;
    const uint G_ENEMYMANAGER = 0x009A9B00;    // sizeof(EnemyManager) = 0x954710
    const uint ADDR_BULLETS = 0x0063B218;      // g_BulletManager + 16*0xB8C
    const uint ADDR_LASERS = 0x00995F80;       // g_BulletManager.lasers[0]
    const uint ADDR_BM_UPDATE_COUNT = 0x009A9A94; // End-of-calc-chain frame counter (Prio 12)
    const uint ADDR_ISAPPACTIVE = 0x00575C28;  // g_GameWindow.isAppActive
    const uint ADDR_USERELPATH = 0x00575C3C;   // g_GameWindow.usesRelativePath
    const int OFF_FRAMERATE_MULT = 0x178;      // Supervisor.effectiveFramerateMultiplier

    // Player offsets
    const int OFF_PLAYER_POS = 0x930;          // Float3 pos
    const int OFF_SHOOTER = 0xB7E70;           // ShtData*
    const int OFF_PL_BOMBING = 0x23DC;         // i32/u8 != 0 while bombing
    const int OFF_PL_BOMB_HMUL = 0x23F0;       // f32 horizontal bomb speed multiplier
    const int OFF_PL_BOMB_VMUL = 0x23F4;       // f32 vertical bomb speed multiplier
    const int OFF_PL_RESPAWN = 0x23F8;         // i32 deathbomb countdown timer
    const int OFF_PL_BORDER_INVULN = 0x23FC;   // i32 border break invuln frames (40f)
    const int OFF_PL_STATE = 0x2408;           // i8 PlayerState
    const int OFF_PL_BORDER_STATE = 0x240D;    // i8 0=NONE, 1=ACTIVE, 2=READY
    const int OFF_PL_INVULN_CUR = 0x16A08;     // i32 invulnerabilityTimer.current
    const int PSTATE_ALIVE = 0, PSTATE_SPAWNING = 1, PSTATE_DEAD = 2, PSTATE_INVULNERABLE = 3, PSTATE_BORDER = 4;
    const int BSTATE_NONE = 0, BSTATE_ACTIVE = 1, BSTATE_READY = 2;

    // ShtData offsets
    const int OFF_SHT_HITR = 0x0C;             // hitboxRadius (half-width is hitR / 2 = 0.825 px)
    const int OFF_SHT_POCY = 0x20;             // Point-of-Collection Y line (128.0)

    // GameManager & ZunGlobals offsets
    const int OFF_GM_GLOBALS = 0x08;
    const int OFF_GM_DIFFICULTY = 0x10;        // 0=Easy, 1=Normal, 2=Hard, 3=Lunatic
    const int OFF_GM_FLAGS = 0x93D8;           // 0x10 = finished
    const int OFF_GM_FRAMES = 0x95E8;          // framesThisStage
    const int OFF_GM_STAGE = 0x95EC;           // currentStage (1-based)
    const int OFF_ZG_SCORE = 0x04;
    const int OFF_ZG_GRAZE = 0x14;
    const int OFF_ZG_RETRIES = 0x20;
    const int OFF_ZG_DEATHS = 0x50;
    const int OFF_ZG_LIVES = 0x5C;
    const int OFF_ZG_BOMBS = 0x68;
    const int OFF_ZG_BOMBS_USED = 0x6C;
    const int OFF_ZG_POWER = 0x7C;

    // ItemManager offsets
    const int ITEM_STRIDE = 0x288;
    const int MAX_ITEMS = 1100;
    const int OFF_ITEM_POS = 0x24C;
    const int OFF_ITEM_VEL = 0x258;
    const int OFF_ITEM_TYPE = 0x27C;
    const int OFF_ITEM_INUSE = 0x27D;
    const int OFF_ITEM_ONSCREEN = 0x27E;
    const int OFF_ITEM_STATE = 0x27F;
    const int ITEM_PWR_S = 0, ITEM_POINT = 1, ITEM_PWR_BIG = 2, ITEM_BOMB = 3,
              ITEM_FULLPWR = 4, ITEM_LIFE = 5, ITEM_PT_BULLET = 6, ITEM_CHERRY = 7,
              ITEM_CHERRY_S = 8, ITEM_STAR = 9;
    const int STATE_AUTOCOLLECT = 1, STATE_AUTOCOLLECT2 = 3;

    // Bullet offsets
    const int BULLET_STRIDE = 0xD68;
    const int MAX_BULLETS = 1024;
    const int OFF_GRAZE = 0xB7C;
    const int OFF_POS = 0xB8C;
    const int OFF_VEL = 0xB98;
    const int OFF_SPEED = 0xBB0;
    const int OFF_ANGLE = 0xBBC;
    const int OFF_EXFLAGS = 0xBF4;
    const int OFF_STATE = 0xBFC;
    const int OFF_GRAZED = 0xC01;
    const int OFF_CS1 = 0xCB8, OFF_CS2 = 0xCE4;
    const int CS_TIMER_CUR = 0x08, CS_SPEED = 0x0C, CS_ANGLE = 0x10, CS_VEC3 = 0x14, CS_DURATION = 0x20;

    // Laser offsets
    const int LASER_STRIDE = 0x4EC;
    const int MAX_LASERS = 64;
    const int OFF_L_POS = 0x498, OFF_L_ANGLE = 0x4A4, OFF_L_START = 0x4A8, OFF_L_END = 0x4AC;
    const int OFF_L_WIDTH = 0x4B4, OFF_L_INUSE = 0x4D4;
    const int LASER_CELL_SPACING = 10;
    const int LASER_MAX_CELLS = 28;

    // EnemyManager & Enemy offsets
    const uint ENEMY_ARRAY_BASE = G_ENEMYMANAGER + 0x4F50;
    const int ENEMY_STRIDE = 0x4F48;
    const int ENEMY_COUNT = 481;
    const int OFF_EM_BOSS0 = 0x954598;
    const int OFF_EM_SPELL_ACTIVE = 0x9545C8;
    const int OFF_EM_SPELL_IDX = 0x9545D8;
    const int OFF_EM_ENEMYHEAD = 0x954700;
    const int OFF_GUI_SPELL_SEC = 0x1C;
    const int OFF_EN_SPRITE = 0x1E4;
    const int OFF_EN_POS = 0x2B0C;
    const int OFF_EN_VEL = 0x2B18;
    const int OFF_EN_DELTA = 0x2B30;
    const int OFF_EN_HITBOX = 0x2B3C;
    const int OFF_EN_ANGLE = 0x2B54;
    const int OFF_EN_ANGLEVEL = 0x2B58;
    const int OFF_EN_ORBITANG = 0x2B5C;
    const int OFF_EN_ORBITANGVEL = 0x2B60;
    const int OFF_EN_SPEED = 0x2B64;
    const int OFF_EN_ACCEL = 0x2B68;
    const int OFF_EN_ORBITRAD = 0x2B6C;
    const int OFF_EN_ORBITRADVEL = 0x2B70;
    const int OFF_EN_INTERP = 0x2B80;
    const int OFF_EN_INTERP_START = 0x2B8C;
    const int OFF_EN_INTERP_TMR_CUR = 0x2BA0;
    const int OFF_EN_INTERP_STARTTIME = 0x2BA4;
    const int OFF_EN_LIFE = 0x2BB8;
    const int OFF_EN_MAXLIFE = 0x2BBC;
    const int OFF_EN_TMR_CUR = 0x2BCC;
    const int OFF_EN_FLAGS1 = 0x2E28;
    const int OFF_EN_FLAGS2 = 0x2E29;
    const int OFF_EN_FLAGS4 = 0x2E2B;
    const int OFF_EN_TMR_THRESH = 0x2EDC;
    const int OFF_EN_HIST = 0x2F78;
    const int EN_HIST_STRIDE = 0x1C;
    const int OFF_EN_TRAIL_FLAGS = 0x4F30;
    const int OFF_EN_TRAIL_COUNT = 0x4F32;
    const int OFF_EN_TRAIL_INTERVAL = 0x4F34;
    const int OFF_EN_NEXT = 0x4F44;
    const int EN_BLOCK = ENEMY_STRIDE - OFF_EN_POS;
    const int MAX_ENEMY_READ = 64;
    const byte F2_CANDIE = 0x01, F2_CONTACT = 0x02, F2_NOCOLL = 0x08, F2_ISBOSS = 0x40;
    const float ENEMY_BOX_DIV = 3.0f;

    // Virtual key codes & input flags
    const byte VK_LEFT = 0x25, VK_UP = 0x26, VK_RIGHT = 0x27, VK_DOWN = 0x28;
    const byte VK_SHIFT = 0x10, VK_Z = 0x5A, VK_X = 0x58;
    const uint KEYUP = 0x0002, EXT = 0x0001;

    // Playfield bounds & physical constants
    const int PW = 384, PH = 448;
    const float MAX_POWER = 128f;
    static float minX = 8f, maxX = 376f, minY = 16f, maxY = 432f;
    static float homeX = 192f, homeY = 402f;
    static float pocY = 128f;
    static float playerHalf = -1.0f;   // <0 = live ShtData.hitboxRadius/2
    static float pHalfLive = 0.825f;
    static float pHalf = 0.825f;
    static float playerSpeed = 4.167f;
    static float focusSpeed = 1.6f;
    static float speedDiagonal = 2.828f;
    static float speedDiagonalFocus = 1.131f;

    // 9-direction action table: 0=Stay, 1=U, 2=D, 3=L, 4=R, 5=UL, 6=UR, 7=DL, 8=DR
    static readonly float[] DIRX = { 0f, 0f, 0f, -1f, 1f, -0.7071f, 0.7071f, -0.7071f, 0.7071f };
    static readonly float[] DIRY = { 0f, -1f, 1f, 0f, 0f, -0.7071f, -0.7071f, 0.7071f, 0.7071f };
    static readonly int[] DSIGNX = { 0, 0, 0, -1, 1, -1, 1, -1, 1 };
    static readonly int[] DSIGNY = { 0, -1, 1, 0, 0, -1, -1, 1, 1 };
    static readonly bool[] DDIA = { false, false, false, false, false, true, true, true, true };

    // ---- Core data structs -------------------------------------------------------------
    struct GameState
    {
        public float px, py, power, lives, bombs, bombsUsed, deaths;
        public int stage, framesThisStage, retries, score, graze, difficulty;
        public int playerState, respawnTimer;
        public int borderState, borderInvuln;
        public bool bossOk;
        public float bossX, bossY;
        public int bossLife, bossMaxLife;
        public int spellFrames, spellIdx, spellSec;
        public bool spellActive;
    }

    struct Blt
    {
        public float x, y, hw, hh, vx, vy, vmul;
        public int sp, st, slot, cid;
        public ushort ex;
        public byte grazed;
    }

    struct Itm
    {
        public float x, y, vx, vy;
        public byte type, state;
        public bool onscreen;
    }

    struct Enm { public float x, y, hw, hh, vx, vy; }

    struct EnmKin
    {
        public byte moveMode, interpEasing, mirror, disableMove, trailFlags;
        public float velX, velY, angle, angleVel, speed, accel;
        public float orbitAngle, orbitAngleVel, orbitRadius, orbitRadialVel;
        public float interpX, interpY, interpStartX, interpStartY;
        public int interpTimer, interpStartTime;
        public float rawHx, rawHy;
        public short trailCount, trailInterval;
        public int histSlot;
    }

    // ---- Pre-allocated world buffers (zero GC on the hot path) -------------------------
    const int MAX_TRAIL_ENEMIES = 32;
    const int MAX_TRAIL_HIST = 96;
    static byte[] bulletBuf = new byte[(MAX_BULLETS + 1) * BULLET_STRIDE];
    static byte[] itemBuf = new byte[MAX_ITEMS * ITEM_STRIDE];
    static byte[] enBuf = new byte[EN_BLOCK];
    static byte[] headBuf = new byte[16];
    static byte[] statBuf = new byte[0x100];
    static byte[] laserBuf = new byte[MAX_LASERS * LASER_STRIDE];

    static Blt[] bullets = new Blt[MAX_BULLETS + 1];
    static Enm[] enemies = new Enm[MAX_ENEMY_READ * 4];
    static Enm[] softEnemies = new Enm[MAX_ENEMY_READ * 2];
    static Enm[] laserCells = new Enm[512];
    static Itm[] items = new Itm[MAX_ITEMS];
    static EnmKin[] enKin = new EnmKin[MAX_ENEMY_READ * 4];
    static bool[] enHasEx = new bool[MAX_ENEMY_READ * 4];
    static bool[] enIsBoss = new bool[MAX_ENEMY_READ * 4];
    static float[] enHistX = new float[MAX_TRAIL_ENEMIES * MAX_TRAIL_HIST];
    static float[] enHistY = new float[MAX_TRAIL_ENEMIES * MAX_TRAIL_HIST];

    static int nBullets = 0, nItems = 0, nEnemies = 0, nSoftEnemies = 0;
    static int nLaserCells = 0, nLasers = 0, nAim = 0;

    // ---- Legacy curve array kept for PhysicsTest compatibility -------------------------
    const int CURVE_MAXK = 10, CURVE_STRIDE = 3, CURVE_MAX = 320;
    static float[] curvePts = new float[CURVE_MAX * CURVE_MAXK * 2];
    static float[] curveHW = new float[CURVE_MAX], curveHH = new float[CURVE_MAX];
    static int[] curveN = new int[CURVE_MAX];
    static int nCurve = 0;

    // ---- Runtime configuration & flags -------------------------------------------------
    static bool noFocus = false;
    static bool noFire = false;
    static bool noBomb = false;
    static bool noDeathbomb = false;
    static bool noLasers = false;
    static bool noCurve = true;
    static bool noInvModel = false;
    static bool borderActive = true;
    static bool pocChase = true;
    static bool lexCurve = true;
    static int lexiH = 26;
    static int lexPre = 0;
    static int lexPreOnline = 1;
    static bool lexPreOnlineExplicit = false;
    static int[] lexPreD = new int[4] { -1, -1, -1, -1 };
    static int[] lexPreF = new int[4] { 0, 0, 0, 0 };
    static int[] lexWrD = new int[8];
    static bool[] lexWrF = new bool[8];
    static int lexWrN = 0;
    static int lexSafe = 0;
    static float lexPad = 0f;
    static int spawnVel = 2;
    static int wallClamp = 1;
    static float bottomMargin = 90f;
    static float noBombK = 1f;
    static float aimW = 80f;
    static int aimSkipStage = 0;
    static float focusDist = 130f;
    static float deathbombTicks = 4.0f;
    static int collectGate = 2;
    static int readEvery = 1;
    static bool bmSync = false;
    static bool frameLock = false;
    static bool unthrottle = false;
    static bool pinMult = false;
    static int keepActiveAddr = 0;
    static int memInputAddr = 0;
    static int gameInputAddr = 0;
    static int targetPid = 0;
    static int stopAtStage = 0;
    static int stopAtFs = 0;
    static int frozenLimit = 0;
    static int fixSeed = -1;
    static int seedAt = 30;
    static int skipOn = 0;
    static string logPath = "bot.log";

    // ---- Runtime state & telemetry -----------------------------------------------------
    static IntPtr hwnd = IntPtr.Zero, hProc = IntPtr.Zero;
    static StreamWriter log = null;
    static float curEffectiveMult = 1.0f;
    static float bombMulX = 1f, bombMulY = 1f;
    static bool isBombingNow = false;
    static bool goalIsPoc = false;
    static float goalWeight = 0f;
    static bool useFocus = false;
    static int lastDir = 0;
    static float lastPx = 192f, lastPy = 402f;
    static int curFrame = 0;
    static int lastMask = 0;
    static int bombHold = 0;
    static bool giLive = false;
    static bool kLeft, kRight, kUp, kDown, kShift, kZ, kSkip;
    static long pushCount = 0, zOffPush = 0, zeroPush = 0, mbMismatch = 0, giWrites = 0;
    static long kaWrites = 0, kaFixes = 0;
    static readonly byte[] kaBuf = new byte[4];
    static readonly byte[] kaRead = new byte[4];
    static long borderFrames = 0, borderSuppressed = 0;
    static bool lastBorderActive = false;
    static int borderStartF = 0;
    static int lastSpellIdx = -1;
    static int bossLogEvery = 600;
    static int invMaxSeen = 0;
    static long invSafeFrames = 0, bombSuppInv = 0;
    static long tReadTicks = 0, tDecideTicks = 0, tWorkTicks = 0, tLoopTicks = 0, loopN = 0;
    static long tStateTicks = 0, tEnemyTicks = 0, tLaserTicks = 0;
}
