using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Th07AIBrain
{
    static class WinApi
    {
        public const uint PROCESS_VM_READ = 0x0010;
        public const uint PROCESS_QUERY_INFORMATION = 0x0400;
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool ReadProcessMemory(IntPtr h, IntPtr addr, byte[] buf, int size, out IntPtr rd);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool CloseHandle(IntPtr h);
    }

    // Standalone MobileUNetV1 (VNET v1) zero-alloc CPU inference engine matching ValNet.cs bit-for-bit
    public class VNetEngine
    {
        public bool Loaded { get; private set; }
        int cIn, cOut, c0, c1, c2, d1, d0, seMid;
        float[] w_e0pw, b_e0pw, w_e0dw, b_e0dw;
        float[] w_e1pw1, b_e1pw1, w_e1dw, b_e1dw, w_e1pw2, b_e1pw2;
        float[] w_e2pw1, b_e2pw1, w_e2dw1, b_e2dw1, w_e2pw2, b_e2pw2, w_e2dw2, b_e2dw2, w_e2pw3, b_e2pw3;
        float[] w_d1pw, b_d1pw, w_d1dw, b_d1dw;
        float[] w_d0pw, b_d0pw, w_d0dw, b_d0dw;
        float[] w_se1, b_se1, w_se2, b_se2;
        float[] w_head, b_head;

        float[] bufA0, bufS0, bufP1, bufA1, bufS1, bufCat1;
        float[] bufP2, bufA2, bufB2, bufU1, bufU1b, bufCat0, bufA0b, bufA0c;
        float[] gap, seH;
        public float[] OutMap = new float[3 * ValNetFeat.AREA];

        static float[] ReadF32(BinaryReader br, int n)
        {
            byte[] raw = br.ReadBytes(n * 4);
            float[] dst = new float[n];
            Buffer.BlockCopy(raw, 0, dst, 0, raw.Length);
            return dst;
        }

        public bool Load(string path)
        {
            Loaded = false;
            if (!File.Exists(path)) return false;
            using (var br = new BinaryReader(File.OpenRead(path)))
            {
                byte[] mag = br.ReadBytes(4);
                if (mag.Length != 4 || mag[0] != 'V' || mag[1] != 'N' || mag[2] != 'E' || mag[3] != 'T') return false;
                if (br.ReadInt32() != 1) return false;
                cIn = br.ReadInt32(); cOut = br.ReadInt32();
                c0 = br.ReadInt32(); c1 = br.ReadInt32(); c2 = br.ReadInt32();
                d1 = br.ReadInt32(); d0 = br.ReadInt32(); seMid = br.ReadInt32();

                w_e0pw = ReadF32(br, c0 * cIn); b_e0pw = ReadF32(br, c0);
                w_e0dw = ReadF32(br, c0 * 9);   b_e0dw = ReadF32(br, c0);
                w_e1pw1 = ReadF32(br, c1 * c0); b_e1pw1 = ReadF32(br, c1);
                w_e1dw  = ReadF32(br, c1 * 9);  b_e1dw  = ReadF32(br, c1);
                w_e1pw2 = ReadF32(br, c1 * c1); b_e1pw2 = ReadF32(br, c1);
                w_e2pw1 = ReadF32(br, c2 * c1); b_e2pw1 = ReadF32(br, c2);
                w_e2dw1 = ReadF32(br, c2 * 9);  b_e2dw1 = ReadF32(br, c2);
                w_e2pw2 = ReadF32(br, c2 * c2); b_e2pw2 = ReadF32(br, c2);
                w_e2dw2 = ReadF32(br, c2 * 9);  b_e2dw2 = ReadF32(br, c2);
                w_e2pw3 = ReadF32(br, c2 * c2); b_e2pw3 = ReadF32(br, c2);
                w_d1pw = ReadF32(br, d1 * (c2 + c1)); b_d1pw = ReadF32(br, d1);
                w_d1dw = ReadF32(br, d1 * 9);         b_d1dw = ReadF32(br, d1);
                w_d0pw = ReadF32(br, d0 * (d1 + c0)); b_d0pw = ReadF32(br, d0);
                w_d0dw = ReadF32(br, d0 * 9);         b_d0dw = ReadF32(br, d0);
                w_se1 = ReadF32(br, seMid * c2); b_se1 = ReadF32(br, seMid);
                w_se2 = ReadF32(br, c2 * seMid); b_se2 = ReadF32(br, c2);
                w_head = ReadF32(br, cOut * d0); b_head = ReadF32(br, cOut);
            }
            const int A0 = 672, A1 = 168, A2 = 42;
            bufA0 = new float[c0 * A0]; bufS0 = new float[c0 * A0];
            bufP1 = new float[c0 * A1]; bufA1 = new float[c1 * A1]; bufS1 = new float[c1 * A1];
            bufP2 = new float[c1 * A2]; bufA2 = new float[c2 * A2]; bufB2 = new float[c2 * A2];
            bufCat1 = new float[(c2 + c1) * A1]; bufU1 = new float[d1 * A1]; bufU1b = new float[d1 * A1];
            bufCat0 = new float[(d1 + c0) * A0]; bufA0b = new float[d0 * A0]; bufA0c = new float[d0 * A0];
            gap = new float[c2]; seH = new float[seMid];
            Loaded = true;
            return true;
        }

        static unsafe void Conv1x1(float[] src, float[] dst, float[] w, float[] b, int ciN, int coN, int area, bool relu, bool sig)
        {
            fixed (float* pS = src, pD = dst, pW = w, pB = b)
            {
                for (int co = 0; co < coN; co++)
                {
                    float* dR = pD + co * area;
                    float bv = pB[co];
                    for (int i = 0; i < area; i++) dR[i] = bv;
                    float* wR = pW + co * ciN;
                    for (int ci = 0; ci < ciN; ci++)
                    {
                        float wv = wR[ci];
                        float* sR = pS + ci * area;
                        for (int i = 0; i < area; i++) dR[i] += wv * sR[i];
                    }
                    if (relu) { for (int i = 0; i < area; i++) if (dR[i] < 0f) dR[i] = 0f; }
                    else if (sig)
                    {
                        for (int i = 0; i < area; i++)
                        {
                            float v = dR[i];
                            dR[i] = v > 20f ? 1f : (v < -20f ? 0f : 1f / (1f + (float)Math.Exp(-v)));
                        }
                    }
                }
            }
        }

        static unsafe void Dw3x3(float[] src, float[] dst, float[] w, float[] b, int C, int H, int W)
        {
            int area = H * W;
            fixed (float* pS = src, pD = dst, pW = w, pB = b)
            {
                for (int c = 0; c < C; c++)
                {
                    float* s = pS + c * area;
                    float* d = pD + c * area;
                    float* kw = pW + c * 9;
                    float bv = pB[c];
                    for (int y = 0; y < H; y++)
                    {
                        int rOff = y * W;
                        for (int x = 0; x < W; x++)
                        {
                            float v = bv;
                            for (int dy = -1; dy <= 1; dy++)
                            {
                                int ny = y + dy; if (ny < 0 || ny >= H) continue;
                                float* sr = s + ny * W;
                                int kOff = (dy + 1) * 3;
                                for (int dx = -1; dx <= 1; dx++)
                                {
                                    int nx = x + dx; if (nx < 0 || nx >= W) continue;
                                    v += kw[kOff + dx + 1] * sr[nx];
                                }
                            }
                            d[rOff + x] = v > 0f ? v : 0f;
                        }
                    }
                }
            }
        }

        static unsafe void Pool2x2(float[] src, float[] dst, int C, int H, int W)
        {
            int H2 = H >> 1, W2 = W >> 1, aI = H * W, aO = H2 * W2;
            fixed (float* pS = src, pD = dst)
            {
                for (int c = 0; c < C; c++)
                {
                    float* s = pS + c * aI; float* d = pD + c * aO;
                    for (int y = 0; y < H2; y++)
                    {
                        float* s0 = s + (y * 2) * W; float* s1 = s0 + W; float* dr = d + y * W2;
                        for (int x = 0; x < W2; x++) { int x2 = x * 2; dr[x] = 0.25f * (s0[x2] + s0[x2 + 1] + s1[x2] + s1[x2 + 1]); }
                    }
                }
            }
        }

        static unsafe void Up2xConcat(float[] lo, int cLo, int Hlo, int Wlo, float[] skip, int cSk, float[] dst)
        {
            int Hhi = Hlo * 2, Whi = Wlo * 2, aLo = Hlo * Wlo, aHi = Hhi * Whi;
            fixed (float* pLo = lo, pSk = skip, pD = dst)
            {
                for (int c = 0; c < cLo; c++)
                {
                    float* s = pLo + c * aLo; float* d = pD + c * aHi;
                    for (int y = 0; y < Hlo; y++)
                    {
                        float* sr = s + y * Wlo; float* d0 = d + (y * 2) * Whi; float* d1 = d0 + Whi;
                        for (int x = 0; x < Wlo; x++) { float v = sr[x]; int x2 = x * 2; d0[x2] = v; d0[x2 + 1] = v; d1[x2] = v; d1[x2 + 1] = v; }
                    }
                }
                int nCopy = cSk * aHi;
                float* dSk = pD + cLo * aHi;
                for (int i = 0; i < nCopy; i++) dSk[i] = pSk[i];
            }
        }

        public void Forward(float[] input)
        {
            if (!Loaded) return;
            const int A0 = 672, A1 = 168, A2 = 42;
            Conv1x1(input, bufA0, w_e0pw, b_e0pw, cIn, c0, A0, true, false);
            Dw3x3(bufA0, bufS0, w_e0dw, b_e0dw, c0, 28, 24);
            Pool2x2(bufS0, bufP1, c0, 28, 24);
            Conv1x1(bufP1, bufA1, w_e1pw1, b_e1pw1, c0, c1, A1, true, false);
            Dw3x3(bufA1, bufS1, w_e1dw, b_e1dw, c1, 14, 12);
            Conv1x1(bufS1, bufA1, w_e1pw2, b_e1pw2, c1, c1, A1, true, false);
            Array.Copy(bufA1, 0, bufS1, 0, c1 * A1);
            Pool2x2(bufS1, bufP2, c1, 14, 12);
            Conv1x1(bufP2, bufA2, w_e2pw1, b_e2pw1, c1, c2, A2, true, false);
            Dw3x3(bufA2, bufB2, w_e2dw1, b_e2dw1, c2, 7, 6);
            Conv1x1(bufB2, bufA2, w_e2pw2, b_e2pw2, c2, c2, A2, true, false);
            Dw3x3(bufA2, bufB2, w_e2dw2, b_e2dw2, c2, 7, 6);
            Conv1x1(bufB2, bufA2, w_e2pw3, b_e2pw3, c2, c2, A2, true, false);

            const float invA2 = 1f / 42f;
            for (int c = 0; c < c2; c++) { float sum = 0; int o = c * A2; for (int i = 0; i < A2; i++) sum += bufA2[o + i]; gap[c] = sum * invA2; }
            for (int m = 0; m < seMid; m++) { float v = b_se1[m]; int ro = m * c2; for (int c = 0; c < c2; c++) v += w_se1[ro + c] * gap[c]; seH[m] = v > 0f ? v : 0f; }
            for (int c = 0; c < c2; c++)
            {
                float v = b_se2[c]; int ro = c * seMid; for (int m = 0; m < seMid; m++) v += w_se2[ro + m] * seH[m];
                float g = v > 20f ? 1f : (v < -20f ? 0f : 1f / (1f + (float)Math.Exp(-v)));
                int o = c * A2; for (int i = 0; i < A2; i++) bufA2[o + i] *= g;
            }
            Up2xConcat(bufA2, c2, 7, 6, bufS1, c1, bufCat1);
            Conv1x1(bufCat1, bufU1, w_d1pw, b_d1pw, c2 + c1, d1, A1, true, false);
            Dw3x3(bufU1, bufU1b, w_d1dw, b_d1dw, d1, 14, 12);
            Up2xConcat(bufU1b, d1, 14, 12, bufS0, c0, bufCat0);
            Conv1x1(bufCat0, bufA0b, w_d0pw, b_d0pw, d1 + c0, d0, A0, true, false);
            Dw3x3(bufA0b, bufA0c, w_d0dw, b_d0dw, d0, 28, 24);
            Conv1x1(bufA0c, OutMap, w_head, b_head, d0, cOut, A0, false, true);
        }

        public float EvalBilinear(int ch, float x, float y)
        {
            float fx = x * ValNetFeat.INV_CELL - 0.5f;
            float fy = y * ValNetFeat.INV_CELL - 0.5f;
            if (fx < 0f) fx = 0f; else if (fx > ValNetFeat.W - 1.001f) fx = ValNetFeat.W - 1.001f;
            if (fy < 0f) fy = 0f; else if (fy > ValNetFeat.H - 1.001f) fy = ValNetFeat.H - 1.001f;
            int ix = (int)fx, iy = (int)fy;
            float tx = fx - ix, ty = fy - iy;
            int o = ch * ValNetFeat.AREA + iy * ValNetFeat.W + ix;
            float v00 = OutMap[o], v10 = OutMap[o + 1];
            float v01 = OutMap[o + ValNetFeat.W], v11 = OutMap[o + ValNetFeat.W + 1];
            return (v00 * (1f - tx) + v10 * tx) * (1f - ty) + (v01 * (1f - tx) + v11 * tx) * ty;
        }
    }

    public struct LiveBul { public float X, Y, Vx, Vy, Hw; }
    public struct LiveEnm { public float X, Y; public bool IsBoss; }
    public struct LiveLz  { public float X, Y, Angle, Start, End, Width; }

    public class LiveGameReader : IDisposable
    {
        const uint G_PLAYER = 0x004BDAD8;
        const int OFF_PLAYER_POS = 0x930;
        const uint G_GAMEMANAGER = 0x00626270;
        const int OFF_GM_FRAMES = 0x95E8;
        const int OFF_GM_STAGE = 0x95EC;
        const uint G_ENEMYMANAGER = 0x009A9B00;
        const int OFF_EM_ENEMYHEAD = 0x954700;
        const int OFF_EM_SPELL_IDX = 0x9545D8;
        const int OFF_EM_SPELL_ACTIVE = 0x9545C8;
        const int OFF_EN_POS = 0x2B0C, OFF_EN_VEL = 0x2B18, OFF_EN_HITBOX = 0x2B3C;
        const int OFF_EN_FLAGS2 = 0x2E29, OFF_EN_NEXT = 0x4F44;

        const uint ADDR_BULLETS = 0x0063B218;
        const int BULLET_STRIDE = 0xD68, MAX_BULLETS = 1024;
        const int OFF_POS = 0xB8C, OFF_VEL = 0xB98, OFF_STATE = 0xBFC;
        const int OFF_HW = 0xB74; // hitboxSize.x / 2 approximation

        const uint ADDR_LASERS = 0x00995F80;
        const int LASER_STRIDE = 0x4EC, MAX_LASERS = 64;
        const int OFF_L_POS = 0x498, OFF_L_ANGLE = 0x4A4, OFF_L_START = 0x4A8, OFF_L_END = 0x4AC;
        const int OFF_L_WIDTH = 0x4B4, OFF_L_INUSE = 0x4D4;

        IntPtr hProc = IntPtr.Zero;
        public int AttachedPid { get; private set; }
        byte[] bulBuf = new byte[MAX_BULLETS * BULLET_STRIDE];
        byte[] lzBuf = new byte[MAX_LASERS * LASER_STRIDE];
        byte[] enBuf = new byte[0x4F48 - OFF_EN_POS];
        byte[] tmp16 = new byte[16];

        public float PlayerX = 192f, PlayerY = 384f;
        public int Stage, Frames, SpellIdx, SpellActive;
        public LiveBul[] Bullets = new LiveBul[MAX_BULLETS];
        public int NB;
        public LiveEnm[] Enemies = new LiveEnm[64];
        public int NE;
        public LiveLz[] Lasers = new LiveLz[64];
        public int NL;

        public bool EnsureAttached()
        {
            if (hProc != IntPtr.Zero)
            {
                try
                {
                    var p = Process.GetProcessById(AttachedPid);
                    if (!p.HasExited) return true;
                }
                catch { }
                Detach();
            }
            var procs = Process.GetProcessesByName("th07");
            if (procs.Length == 0) return false;
            Array.Sort(procs, (a, b) => a.Id.CompareTo(b.Id));
            int pid = procs[0].Id;
            IntPtr h = WinApi.OpenProcess(WinApi.PROCESS_VM_READ | WinApi.PROCESS_QUERY_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return false;
            hProc = h;
            AttachedPid = pid;
            return true;
        }

        public void Detach()
        {
            if (hProc != IntPtr.Zero) { WinApi.CloseHandle(hProc); hProc = IntPtr.Zero; }
            AttachedPid = 0;
        }

        bool Read(uint addr, byte[] dst, int len)
        {
            IntPtr rd;
            return WinApi.ReadProcessMemory(hProc, (IntPtr)(int)addr, dst, len, out rd) && (int)rd == len;
        }

        public bool ReadSnapshotAndBuildFeatures(float[] inBuf, float[] wVel)
        {
            if (!EnsureAttached()) return false;
            if (!Read(G_PLAYER + OFF_PLAYER_POS, tmp16, 8)) { Detach(); return false; }
            PlayerX = BitConverter.ToSingle(tmp16, 0);
            PlayerY = BitConverter.ToSingle(tmp16, 4);

            if (Read(G_GAMEMANAGER + OFF_GM_FRAMES, tmp16, 8))
            {
                Frames = BitConverter.ToInt32(tmp16, 0);
                Stage = BitConverter.ToInt32(tmp16, 4);
            }
            if (Read(G_ENEMYMANAGER + OFF_EM_SPELL_ACTIVE, tmp16, 4)) SpellActive = tmp16[0];
            if (Read(G_ENEMYMANAGER + OFF_EM_SPELL_IDX, tmp16, 4)) SpellIdx = BitConverter.ToInt32(tmp16, 0);

            ValNetFeat.BeginFrame(inBuf, wVel);

            // Bullets
            NB = 0;
            if (Read(ADDR_BULLETS, bulBuf, bulBuf.Length))
            {
                for (int i = 0; i < MAX_BULLETS; i++)
                {
                    int o = i * BULLET_STRIDE;
                    ushort st = BitConverter.ToUInt16(bulBuf, o + OFF_STATE);
                    if (st == 0 || st == 5) continue;
                    float x = BitConverter.ToSingle(bulBuf, o + OFF_POS);
                    float y = BitConverter.ToSingle(bulBuf, o + OFF_POS + 4);
                    float vx = BitConverter.ToSingle(bulBuf, o + OFF_VEL);
                    float vy = BitConverter.ToSingle(bulBuf, o + OFF_VEL + 4);
                    if (float.IsNaN(x) || float.IsNaN(y) || x < -32f || x > 416f || y < -32f || y > 480f) continue;
                    float hw = 3.5f;
                    Bullets[NB++] = new LiveBul { X = x, Y = y, Vx = vx, Vy = vy, Hw = hw };
                    ValNetFeat.AddBullet(inBuf, wVel,
                        x, y,
                        x + vx * 16f, y + vy * 16f,
                        x + vx * 32f, y + vy * 32f,
                        x + vx * 56f, y + vy * 56f,
                        vx, vy, hw, hw, 0);
                }
            }

            // Enemies / Boss
            NE = 0;
            byte[] heads = new byte[16];
            if (Read(G_ENEMYMANAGER + OFF_EM_ENEMYHEAD, heads, 16))
            {
                for (int z = 0; z < 4 && NE < 64; z++)
                {
                    uint ptr = BitConverter.ToUInt32(heads, z * 4);
                    int guard = 0;
                    while (ptr >= 0x00900000u && ptr < 0x01500000u && guard++ < 64 && NE < 64)
                    {
                        if (!Read(ptr + OFF_EN_POS, enBuf, enBuf.Length)) break;
                        float ex = BitConverter.ToSingle(enBuf, 0);
                        float ey = BitConverter.ToSingle(enBuf, 4);
                        float vx = BitConverter.ToSingle(enBuf, OFF_EN_VEL - OFF_EN_POS);
                        float vy = BitConverter.ToSingle(enBuf, OFF_EN_VEL - OFF_EN_POS + 4);
                        float hx = BitConverter.ToSingle(enBuf, OFF_EN_HITBOX - OFF_EN_POS) / 3f;
                        float hy = BitConverter.ToSingle(enBuf, OFF_EN_HITBOX - OFF_EN_POS + 4) / 3f;
                        byte f2 = enBuf[OFF_EN_FLAGS2 - OFF_EN_POS];
                        bool isBoss = (f2 & 0x40) != 0;
                        if (!float.IsNaN(ex) && ex > -32f && ex < 416f && ey > -32f && ey < 480f)
                        {
                            Enemies[NE++] = new LiveEnm { X = ex, Y = ey, IsBoss = isBoss };
                            ValNetFeat.AddEnemy(inBuf, ex, ey, ex + vx * 26f, ey + vy * 26f,
                                Math.Max(6f, hx), Math.Max(6f, hy), isBoss ? (byte)2 : (byte)0);
                        }
                        ptr = BitConverter.ToUInt32(enBuf, OFF_EN_NEXT - OFF_EN_POS);
                    }
                }
            }

            // Lasers
            NL = 0;
            if (Read(ADDR_LASERS, lzBuf, lzBuf.Length))
            {
                for (int i = 0; i < MAX_LASERS && NL < 64; i++)
                {
                    int o = i * LASER_STRIDE;
                    if (BitConverter.ToInt32(lzBuf, o + OFF_L_INUSE) == 0) continue;
                    float lx = BitConverter.ToSingle(lzBuf, o + OFF_L_POS);
                    float ly = BitConverter.ToSingle(lzBuf, o + OFF_L_POS + 4);
                    float ang = BitConverter.ToSingle(lzBuf, o + OFF_L_ANGLE);
                    float st = BitConverter.ToSingle(lzBuf, o + OFF_L_START);
                    float en = BitConverter.ToSingle(lzBuf, o + OFF_L_END);
                    float wd = BitConverter.ToSingle(lzBuf, o + OFF_L_WIDTH);
                    if (en <= st + 2f || wd <= 0.5f) continue;
                    Lasers[NL++] = new LiveLz { X = lx, Y = ly, Angle = ang, Start = st, End = en, Width = wd };
                    float cs = (float)Math.Cos(ang), sn = (float)Math.Sin(ang);
                    ValNetFeat.AddLaserBox(inBuf, lx, ly, cs, sn, 0.5f * (st + en), en - st, wd, 1.0f);
                }
            }

            ValNetFeat.Finalize(inBuf, wVel);
            return true;
        }

        public void Dispose() { Detach(); }
    }

    public class ViewerForm : Form
    {
        static readonly string REPO_ROOT = ResolveRepoRoot();
        string modelPath = Path.Combine(REPO_ROOT, "models", "valnet_v2_basin.bin");
        string figDir = Path.Combine(REPO_ROOT, "figures");

        static string ResolveRepoRoot()
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.Equals(Path.GetFileName(dir), "bin", StringComparison.OrdinalIgnoreCase))
            {
                DirectoryInfo parent = Directory.GetParent(dir);
                if (parent != null) return parent.FullName;
            }
            return dir;
        }

        static string ResolveGameExe()
        {
            string env = Environment.GetEnvironmentVariable("TH07_EXE");
            if (!string.IsNullOrEmpty(env) && File.Exists(env)) return env;
            return "";
        }

        static readonly Color C_BG     = Color.FromArgb(15, 23, 42);
        static readonly Color C_CARD   = Color.FromArgb(30, 41, 59);
        static readonly Color C_BORDER = Color.FromArgb(51, 65, 85);
        static readonly Color C_TEXT   = Color.FromArgb(248, 250, 252);
        static readonly Color C_MUTED  = Color.FromArgb(148, 163, 184);
        static readonly Color C_ACCENT = Color.FromArgb(59, 130, 246);
        static readonly Color C_GREEN  = Color.FromArgb(52, 211, 153);

        VNetEngine vnet = new VNetEngine();
        LiveGameReader reader = new LiveGameReader();
        float[] inBuf = new float[ValNetFeat.IN_LEN];
        float[] wVel = new float[ValNetFeat.AREA];

        // Tab controls
        Button btnTabLive, btnTabGallery;
        Panel pnlLive, pnlGallery;

        // Live panel controls
        PictureBox picHeat;
        Bitmap heatBmp;
        ComboBox cmbLayer;
        CheckBox chkBul, chkBossLz, chkArrow, chkGrid;
        Label lblConn, lblStageSpell, lblCounts, lblVHere, lblVMax, lblInferMs;
        Panel barVHere;
        float curVHere = 0f;
        System.Windows.Forms.Timer liveTimer;
        Stopwatch fpsSw = Stopwatch.StartNew();
        int fpsFrames = 0;
        double liveFps = 0;

        // Gallery controls
        ListBox lstFigs;
        PictureBox picFig;
        Label lblFigCaption;

        struct FigItem
        {
            public string Title;
            public string Path;
            public string Caption;
            public override string ToString() { return Title; }
        }

        FigItem[] FIGURES;

        FigItem[] BuildFigures(string dir)
        {
            return new FigItem[]
            {
                new FigItem { Title = "01  双引擎神经-符号架构总图", Path = Path.Combine(dir, "fig3_system_architecture.png"),
                    Caption = "PlannerV3 (H=26 短程硬安全束搜索) + ReachGrid (H=60 在线64-bit物理盆地位板) + ValNet v2 (H=90 58.5KB 神经价值场) 三视界协同架构。" },
                new FigItem { Title = "02  7 档匹配消融阶梯 (0% → 90%)", Path = Path.Combine(dir, "fig1_ablation_ladder.png"),
                    Caption = "匹配 20 局 (31001–31020, 400万帧/组)：纯NN(0%) → 手工势能(30%) → 纯符号(45%) → +ReachGrid(55%) → Leave-Stage-6-Out(65%) → Phase A(70%) → Phase B 双引擎(90%, 仅2雷 -89.5%)。" },
                new FigItem { Title = "03  匹配集 vs 未开封盲测集 (零过拟合)", Path = Path.Combine(dir, "fig2_matched_vs_blind.png"),
                    Caption = "未开封 20 局盲测集 (32001–32020) 一次性开封：纯符号 40% → Phase A 80% → Phase B 双引擎 90.0% (+50 pp)，与匹配集 90.0% 零过拟合；合计 44 局保留集达 40/44 (90.9%)。" },
                new FigItem { Title = "04  S6:sp99 盆地机理 (v1 vs v2)", Path = Path.Combine(dir, "basin_probe.png"),
                    Caption = "关键发现：v1 后向二值可达性给窄缝角落打 1.0 分诱发“恐弹症”；v2 前向生存盆地体积清晰标出中央绿色安全海与角落红色陷阱，一举扭转实战表现。" },
                new FigItem { Title = "05  ValNet v2 训练收敛曲线", Path = Path.Combine(dir, "valnet_v2_training_curves.png"),
                    Caption = "RTX 3050 4GB GPU 训练 126,000 帧 (8,470 万格点目标)：验证集 valLoss=1.5172 < trLoss=1.5364 零过拟合，AUC_trap=0.9308，MAE=0.0982。" },
                new FigItem { Title = "06  ValNet v2 多场景热力图对比", Path = Path.Combine(dir, "valnet_v2_heatmaps.png"),
                    Caption = "多张高密弹幕帧下：输入时空密度场、真实前向生存盆地标签与 15,859 参数轻量化网络预测结果高度吻合。" },
                new FigItem { Title = "07  纯 NN 负基准训练曲线 (0/20)", Path = Path.Combine(dir, "bc_training_curves.png"),
                    Caption = "BCNetV1 (22,793 参数，比 ValNet 多 44%) 离线 Top-1=45.27% / Top-3=75.26%，但摘掉符号护盾后 20 局全部阵亡于第 1 面 (0/20，均存活 90 秒)，证明神经-符号混合的必要性。" },
                new FigItem { Title = "08  留 6 面零样本泛化曲线", Path = Path.Combine(dir, "nostg6_training_curves.png"),
                    Caption = "Leave-Stage-6-Out (仅用 1–5 面训练、完全未见第 6 面)：未见第 6 面 ZS_AUC=0.8175，零样本 LNNNN 通过率 13/20 (65.0%)。" }
            };
        }

        public ViewerForm(int startTab, string modelOverride, string figOverride)
        {
            if (!string.IsNullOrEmpty(modelOverride)) modelPath = modelOverride;
            if (!string.IsNullOrEmpty(figOverride)) figDir = figOverride;
            FIGURES = BuildFigures(figDir);

            Text = "东方妖妖梦 AI 大脑实时透视 & 论文图表画廊";
            BackColor = C_BG;
            ForeColor = C_TEXT;
            Font = new Font("Microsoft YaHei UI", 9.2f);
            ClientSize = new Size(980, 720);
            MinimumSize = new Size(920, 680);
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            string gameExe = ResolveGameExe();
            try { if (!string.IsNullOrEmpty(gameExe) && File.Exists(gameExe)) Icon = Icon.ExtractAssociatedIcon(gameExe); } catch { }

            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int x = Math.Min(Math.Max(wa.Left + 716, wa.Left + 40), wa.Right - Width - 40);
            int y = wa.Top + 72;
            Location = new Point(x, y);

            vnet.Load(modelPath);
            heatBmp = new Bitmap(480, 560, PixelFormat.Format32bppRgb);

            BuildUI();
            SwitchTab(startTab);

            liveTimer = new System.Windows.Forms.Timer { Interval = 33 }; // ~30 FPS
            liveTimer.Tick += (s, e) => TickLive();
            liveTimer.Start();

            FormClosed += (s, e) =>
            {
                liveTimer.Stop();
                reader.Dispose();
                if (heatBmp != null) heatBmp.Dispose();
            };
        }

        void BuildUI()
        {
            // Top tab strip
            var topBar = new Panel { Dock = DockStyle.Top, Height = 52, BackColor = Color.FromArgb(18, 28, 49) };
            topBar.Paint += (s, e) => { using (var p = new Pen(C_BORDER)) e.Graphics.DrawLine(p, 0, topBar.Height - 1, topBar.Width, topBar.Height - 1); };
            Controls.Add(topBar);

            btnTabLive = MakeTabBtn("实时 AI 神经网络视角 (ValNet v2 生存盆地)", 16, 10, 320, 32);
            btnTabLive.Click += (s, e) => SwitchTab(0);
            btnTabGallery = MakeTabBtn("终版论文高清图表画廊 (8 张实测主图)", 348, 10, 290, 32);
            btnTabGallery.Click += (s, e) => SwitchTab(1);
            var btnOpenDir = MakeTabBtn("打开图表目录", 838, 10, 124, 32);
            btnOpenDir.BackColor = Color.FromArgb(51, 65, 85);
            btnOpenDir.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnOpenDir.Click += (s, e) => { if (Directory.Exists(figDir)) Process.Start("explorer.exe", figDir); };
            topBar.Controls.AddRange(new Control[] { btnTabLive, btnTabGallery, btnOpenDir });

            // ===== TAB 0: LIVE AI BRAIN =====
            pnlLive = new Panel { Dock = DockStyle.Fill, BackColor = C_BG };
            Controls.Add(pnlLive);
            pnlLive.BringToFront();

            // Left canvas container (480x560 + color bar)
            var canvasCard = new Panel { Location = new Point(20, 18), Size = new Size(540, 626), BackColor = C_CARD };
            canvasCard.Paint += (s, e) => { using (var p = new Pen(C_BORDER)) e.Graphics.DrawRectangle(p, 0, 0, canvasCard.Width - 1, canvasCard.Height - 1); };
            pnlLive.Controls.Add(canvasCard);

            var lblCanvasTitle = new Label
            {
                Text = "ValNet v2 实时生存盆地场 (384×448 → 24×28 神经张量双线性插值)",
                Location = new Point(14, 10), AutoSize = true,
                Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold), ForeColor = Color.FromArgb(147, 197, 253)
            };
            picHeat = new PictureBox
            {
                Location = new Point(14, 38), Size = new Size(480, 560),
                BackColor = Color.FromArgb(2, 6, 23), BorderStyle = BorderStyle.FixedSingle,
                SizeMode = PictureBoxSizeMode.Normal
            };
            // Vertical colorbar legend
            var picBar = new PictureBox { Location = new Point(504, 38), Size = new Size(22, 560) };
            picBar.Paint += (s, e) =>
            {
                for (int py = 0; py < 560; py++)
                {
                    float v = 1f - (float)py / 559f;
                    using (var pen = new Pen(ValueToColor(v))) e.Graphics.DrawLine(pen, 0, py, 21, py);
                }
                using (var pen = new Pen(C_BORDER)) e.Graphics.DrawRectangle(pen, 0, 0, 21, 559);
            };
            var lblBarHi = new Label { Text = "1.0\n安全", Location = new Point(497, 599), Size = new Size(38, 26), Font = new Font("Microsoft YaHei UI", 7.2f), ForeColor = C_GREEN, TextAlign = ContentAlignment.TopCenter };
            var lblLegend = new Label { Text = "● 绿/青=开阔盆地   ● 黄=过渡   ● 红=角落/密弹陷阱   ✦ 青色箭头=AI最优盆地梯度", Location = new Point(14, 603), AutoSize = true, Font = new Font("Microsoft YaHei UI", 8.0f), ForeColor = C_MUTED };
            canvasCard.Controls.AddRange(new Control[] { lblCanvasTitle, picHeat, picBar, lblBarHi, lblLegend });

            // Right telemetry & controls panel
            var sideCard = new Panel { Location = new Point(576, 18), Size = new Size(384, 626), BackColor = C_CARD };
            sideCard.Paint += (s, e) => { using (var p = new Pen(C_BORDER)) e.Graphics.DrawRectangle(p, 0, 0, sideCard.Width - 1, sideCard.Height - 1); };
            pnlLive.Controls.Add(sideCard);

            lblConn = new Label
            {
                Text = "○ 等待 th07.exe 启动（自动零侵入只读连接）",
                Location = new Point(14, 14), Size = new Size(356, 32),
                BackColor = Color.FromArgb(30, 41, 59), ForeColor = Color.FromArgb(251, 191, 36),
                Font = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft
            };
            var lblMod = new Label
            {
                Text = vnet.Loaded ? "✓ 已加载实机权重: valnet_v2_basin.bin (15,859 params / 58.5 KB)" : "✕ 未找到 valnet_v2_basin.bin",
                Location = new Point(14, 52), Size = new Size(356, 22), Font = new Font("Microsoft YaHei UI", 8.2f),
                ForeColor = vnet.Loaded ? C_GREEN : Color.IndianRed
            };

            var lblLay = new Label { Text = "热力图可视化通道：", Location = new Point(14, 86), AutoSize = true, ForeColor = C_MUTED };
            cmbLayer = new ComboBox
            {
                Location = new Point(14, 110), Size = new Size(356, 28),
                DropDownStyle = ComboBoxStyle.DropDownList, BackColor = C_BG, ForeColor = C_TEXT, FlatStyle = FlatStyle.Flat
            };
            cmbLayer.Items.AddRange(new object[] {
                "ValNet 输出 Ch2：V_bot90 综合生存盆地（推荐主视图）",
                "ValNet 输出 Ch1：S_fut60 未来 60 帧生存场",
                "ValNet 输出 Ch0：S_now60 即时 60 帧生存场",
                "输入特征 Ch0：当前帧弹幕空间密度场 (t+0)",
                "输入特征 Ch3：未来弹幕预测密度场 (t+56 帧)"
            });
            cmbLayer.SelectedIndex = 0;

            chkBul    = new CheckBox { Text = "叠加实时弹幕点与速度矢量", Location = new Point(16, 152), AutoSize = true, Checked = true, ForeColor = C_TEXT };
            chkBossLz = new CheckBox { Text = "叠加 Boss / 敌机与旋转激光束", Location = new Point(16, 180), AutoSize = true, Checked = true, ForeColor = C_TEXT };
            chkArrow  = new CheckBox { Text = "叠加自机判定点与安全盆地引导箭头", Location = new Point(16, 208), AutoSize = true, Checked = true, ForeColor = C_TEXT };
            chkGrid   = new CheckBox { Text = "叠加 16px 神经张量网格 (24×28)", Location = new Point(16, 236), AutoSize = true, Checked = false, ForeColor = C_TEXT };

            var statBox = new Panel { Location = new Point(14, 274), Size = new Size(356, 226), BackColor = Color.FromArgb(15, 23, 42) };
            statBox.Paint += (s, e) => { using (var p = new Pen(C_BORDER)) e.Graphics.DrawRectangle(p, 0, 0, statBox.Width - 1, statBox.Height - 1); };
            lblStageSpell = new Label { Text = "关卡 / 符卡：等待游戏画面...", Location = new Point(12, 12), Size = new Size(332, 24), Font = new Font("Consolas", 9.5f, FontStyle.Bold), ForeColor = C_TEXT };
            lblCounts     = new Label { Text = "弹幕: 0   敌机: 0   激光: 0", Location = new Point(12, 42), Size = new Size(332, 22), Font = new Font("Consolas", 9.2f), ForeColor = Color.FromArgb(147, 197, 253) };
            lblVHere      = new Label { Text = "当前位置生存盆地 V_here : --", Location = new Point(12, 74), Size = new Size(332, 22), Font = new Font("Consolas", 9.5f, FontStyle.Bold), ForeColor = C_GREEN };
            barVHere      = new Panel { Location = new Point(12, 100), Size = new Size(332, 18), BackColor = Color.FromArgb(30, 41, 59) };
            barVHere.Paint += (s, e) =>
            {
                int fw = (int)(barVHere.Width * Math.Max(0f, Math.Min(1f, curVHere)));
                if (fw > 0) using (var br = new SolidBrush(ValueToColor(curVHere))) e.Graphics.FillRectangle(br, 0, 0, fw, barVHere.Height);
                using (var p = new Pen(C_BORDER)) e.Graphics.DrawRectangle(p, 0, 0, barVHere.Width - 1, barVHere.Height - 1);
            };
            lblVMax    = new Label { Text = "全场最优盆地峰值 V_max  : --", Location = new Point(12, 130), Size = new Size(332, 22), Font = new Font("Consolas", 9.2f), ForeColor = C_MUTED };
            lblInferMs = new Label { Text = "CPU 实时推理: -- ms | 显示: -- FPS", Location = new Point(12, 160), Size = new Size(332, 22), Font = new Font("Consolas", 9.2f), ForeColor = Color.FromArgb(196, 181, 253) };
            var lblHint = new Label
            {
                Text = "提示：请先在右侧控制台点击「60fps LNNNN」或\n「高潮直达」，本窗口会自动无感挂载并实时渲染！",
                Location = new Point(12, 188), Size = new Size(332, 34), Font = new Font("Microsoft YaHei UI", 8.0f), ForeColor = C_MUTED
            };
            statBox.Controls.AddRange(new Control[] { lblStageSpell, lblCounts, lblVHere, barVHere, lblVMax, lblInferMs, lblHint });

            var lblExplain = new Label
            {
                Text = "原理说明（答辩解说参考）：\n• 网络完全不输入关卡号/符卡号，仅吃 12 通道局部物理场；\n• 绿色区域代表未来 60–90 帧内仍存在广阔机动空间；\n• 红色区域代表即将封口的角落死胡同或高密螺旋壁；\n• 底层 PlannerV3 束搜索严格保证不撞弹，同时沿绿色盆地梯度移动。",
                Location = new Point(14, 512), Size = new Size(356, 104), Font = new Font("Microsoft YaHei UI", 8.2f), ForeColor = C_MUTED
            };

            sideCard.Controls.AddRange(new Control[] { lblConn, lblMod, lblLay, cmbLayer, chkBul, chkBossLz, chkArrow, chkGrid, statBox, lblExplain });

            // ===== TAB 1: FIGURE GALLERY =====
            pnlGallery = new Panel { Dock = DockStyle.Fill, BackColor = C_BG };
            Controls.Add(pnlGallery);

            lstFigs = new ListBox
            {
                Location = new Point(18, 18), Size = new Size(256, 630),
                BackColor = C_CARD, ForeColor = C_TEXT, BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Microsoft YaHei UI", 9.2f), ItemHeight = 32, DrawMode = DrawMode.OwnerDrawFixed,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left
            };
            lstFigs.DrawItem += (s, e) =>
            {
                if (e.Index < 0) return;
                bool sel = (e.State & DrawItemState.Selected) != 0;
                using (var br = new SolidBrush(sel ? C_ACCENT : C_CARD)) e.Graphics.FillRectangle(br, e.Bounds);
                TextRenderer.DrawText(e.Graphics, lstFigs.Items[e.Index].ToString(), e.Font,
                    new Rectangle(e.Bounds.X + 8, e.Bounds.Y + 6, e.Bounds.Width - 12, e.Bounds.Height - 8),
                    sel ? Color.White : C_TEXT, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            };
            foreach (var f in FIGURES) lstFigs.Items.Add(f);
            lstFigs.SelectedIndexChanged += (s, e) => LoadSelectedFigure();

            picFig = new PictureBox
            {
                Location = new Point(288, 18), Size = new Size(674, 560),
                BackColor = Color.FromArgb(2, 6, 23), BorderStyle = BorderStyle.FixedSingle,
                SizeMode = PictureBoxSizeMode.Zoom,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };
            lblFigCaption = new Label
            {
                Location = new Point(288, 586), Size = new Size(674, 62),
                BackColor = C_CARD, ForeColor = C_TEXT, Padding = new Padding(10, 8, 10, 8),
                Font = new Font("Microsoft YaHei UI", 9.0f),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };
            pnlGallery.Controls.AddRange(new Control[] { lstFigs, picFig, lblFigCaption });
            lstFigs.SelectedIndex = 0;
        }

        Button MakeTabBtn(string text, int x, int y, int w, int h)
        {
            var b = new Button
            {
                Text = text, Location = new Point(x, y), Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat, BackColor = C_CARD, ForeColor = Color.White,
                Font = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Bold), Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }

        void SwitchTab(int idx)
        {
            pnlLive.Visible = (idx == 0);
            pnlGallery.Visible = (idx == 1);
            if (idx == 0) pnlLive.BringToFront(); else pnlGallery.BringToFront();
            btnTabLive.BackColor = (idx == 0) ? C_ACCENT : C_CARD;
            btnTabGallery.BackColor = (idx == 1) ? C_ACCENT : C_CARD;
        }

        void LoadSelectedFigure()
        {
            if (lstFigs.SelectedIndex < 0) return;
            var item = FIGURES[lstFigs.SelectedIndex];
            lblFigCaption.Text = item.Caption;
            if (picFig.Image != null) { var old = picFig.Image; picFig.Image = null; old.Dispose(); }
            if (File.Exists(item.Path))
            {
                using (var fs = File.OpenRead(item.Path))
                    picFig.Image = Image.FromStream(fs);
            }
        }

        static Color ValueToColor(float v)
        {
            if (v < 0f) v = 0f; else if (v > 1f) v = 1f;
            int r, g, b;
            if (v < 0.35f)
            {
                float t = v / 0.35f; // Deep Crimson -> Orange-Red
                r = (int)(135 + 105 * t);
                g = (int)(18 + 62 * t);
                b = (int)(28 + 10 * t);
            }
            else if (v < 0.65f)
            {
                float t = (v - 0.35f) / 0.30f; // Orange -> Warm Yellow
                r = (int)(240 - 15 * t);
                g = (int)(80 + 135 * t);
                b = (int)(38 + 20 * t);
            }
            else
            {
                float t = (v - 0.65f) / 0.35f; // Yellow -> Vivid Emerald/Cyan
                r = (int)(225 - 195 * t);
                g = (int)(215 + 15 * t);
                b = (int)(58 + 110 * t);
            }
            return Color.FromArgb(r, g, b);
        }

        unsafe void TickLive()
        {
            if (!pnlLive.Visible) return;
            if (!reader.ReadSnapshotAndBuildFeatures(inBuf, wVel))
            {
                lblConn.Text = "○ 等待 th07.exe 启动（零侵入只读连接待命）";
                lblConn.ForeColor = Color.FromArgb(251, 191, 36);
                DrawIdlePlaceholder();
                return;
            }

            lblConn.Text = string.Format("● 已零侵入只读连接 th07.exe (PID {0})", reader.AttachedPid);
            lblConn.ForeColor = C_GREEN;

            var sw = Stopwatch.StartNew();
            vnet.Forward(inBuf);
            sw.Stop();
            double inferMs = sw.Elapsed.TotalMilliseconds;

            int sel = cmbLayer.SelectedIndex;
            float[] srcField;
            int chOff;
            bool invertColor = false;
            if (sel == 0) { srcField = vnet.OutMap; chOff = 2 * ValNetFeat.AREA; }
            else if (sel == 1) { srcField = vnet.OutMap; chOff = 1 * ValNetFeat.AREA; }
            else if (sel == 2) { srcField = vnet.OutMap; chOff = 0 * ValNetFeat.AREA; }
            else if (sel == 3) { srcField = inBuf; chOff = 0 * ValNetFeat.AREA; invertColor = true; }
            else { srcField = inBuf; chOff = 3 * ValNetFeat.AREA; invertColor = true; }

            // Render smooth bilinear heatmap into 480x560 Bitmap via LockBits
            const int BW = 480, BH = 560;
            const float invScaleX = 384f / BW, invScaleY = 448f / BH;
            BitmapData bd = heatBmp.LockBits(new Rectangle(0, 0, BW, BH), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            try
            {
                byte* basePtr = (byte*)bd.Scan0;
                int stride = bd.Stride;
                for (int py = 0; py < BH; py++)
                {
                    float fy = (py * invScaleY) * ValNetFeat.INV_CELL - 0.5f;
                    if (fy < 0f) fy = 0f; else if (fy > 26.999f) fy = 26.999f;
                    int iy = (int)fy; float ty = fy - iy;
                    int r0 = chOff + iy * 24, r1 = r0 + 24;
                    uint* rowPtr = (uint*)(basePtr + py * stride);
                    for (int px = 0; px < BW; px++)
                    {
                        float fx = (px * invScaleX) * ValNetFeat.INV_CELL - 0.5f;
                        if (fx < 0f) fx = 0f; else if (fx > 22.999f) fx = 22.999f;
                        int ix = (int)fx; float tx = fx - ix;
                        float v = (srcField[r0 + ix] * (1f - tx) + srcField[r0 + ix + 1] * tx) * (1f - ty)
                                + (srcField[r1 + ix] * (1f - tx) + srcField[r1 + ix + 1] * tx) * ty;
                        if (invertColor) v = 1f - Math.Min(1f, v * 1.4f);
                        Color c = ValueToColor(v);
                        rowPtr[px] = 0xFF000000u | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;
                    }
                }
            }
            finally { heatBmp.UnlockBits(bd); }

            // Compute V_here, V_max, and local basin gradient target
            float vHere = vnet.EvalBilinear(2, reader.PlayerX, reader.PlayerY);
            float vMax = 0f;
            for (int i = 0; i < ValNetFeat.AREA; i++)
            {
                float vv = vnet.OutMap[2 * ValNetFeat.AREA + i];
                if (vv > vMax) vMax = vv;
            }
            float bestX = reader.PlayerX, bestY = reader.PlayerY, bestV = vHere;
            for (int dy = -64; dy <= 64; dy += 16)
            {
                for (int dx = -64; dx <= 64; dx += 16)
                {
                    float tx = reader.PlayerX + dx, ty = reader.PlayerY + dy;
                    if (tx < 16f || tx > 368f || ty < 32f || ty > 420f) continue;
                    float tv = vnet.EvalBilinear(2, tx, ty);
                    if (tv > bestV + 0.015f) { bestV = tv; bestX = tx; bestY = ty; }
                }
            }

            // Draw crisp vector overlays
            const float sx = BW / 384f, sy = BH / 448f;
            using (var g = Graphics.FromImage(heatBmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (chkGrid.Checked)
                {
                    using (var gp = new Pen(Color.FromArgb(42, 255, 255, 255), 1))
                    {
                        for (int gx = 1; gx < 24; gx++) g.DrawLine(gp, gx * 16f * sx, 0, gx * 16f * sx, BH);
                        for (int gy = 1; gy < 28; gy++) g.DrawLine(gp, 0, gy * 16f * sy, BW, gy * 16f * sy);
                    }
                }
                if (chkBossLz.Checked)
                {
                    using (var lp = new Pen(Color.FromArgb(190, 250, 204, 21), 4f))
                    {
                        for (int i = 0; i < reader.NL; i++)
                        {
                            var lz = reader.Lasers[i];
                            float cs = (float)Math.Cos(lz.Angle), sn = (float)Math.Sin(lz.Angle);
                            float x1 = (lz.X + cs * lz.Start) * sx, y1 = (lz.Y + sn * lz.Start) * sy;
                            float x2 = (lz.X + cs * lz.End) * sx,   y2 = (lz.Y + sn * lz.End) * sy;
                            g.DrawLine(lp, x1, y1, x2, y2);
                        }
                    }
                    for (int i = 0; i < reader.NE; i++)
                    {
                        var en = reader.Enemies[i];
                        float ex = en.X * sx, ey = en.Y * sy;
                        float rad = en.IsBoss ? 18f : 7f;
                        using (var ep = new Pen(en.IsBoss ? Color.Magenta : Color.FromArgb(220, 244, 114, 182), en.IsBoss ? 2.5f : 1.5f))
                            g.DrawEllipse(ep, ex - rad, ey - rad, rad * 2, rad * 2);
                    }
                }
                if (chkBul.Checked)
                {
                    using (var br = new SolidBrush(Color.FromArgb(230, 255, 255, 255)))
                    using (var vp = new Pen(Color.FromArgb(110, 125, 211, 252), 1.1f))
                    {
                        for (int i = 0; i < reader.NB; i++)
                        {
                            var b = reader.Bullets[i];
                            float bx = b.X * sx, by = b.Y * sy;
                            g.DrawLine(vp, bx, by, bx + b.Vx * 3.5f * sx, by + b.Vy * 3.5f * sy);
                            g.FillEllipse(br, bx - 2.3f, by - 2.3f, 4.6f, 4.6f);
                        }
                    }
                }
                if (chkArrow.Checked)
                {
                    float px = reader.PlayerX * sx, py = reader.PlayerY * sy;
                    float dx = (bestX - reader.PlayerX) * sx, dy = (bestY - reader.PlayerY) * sy;
                    if (dx * dx + dy * dy > 100f)
                    {
                        using (var ap = new Pen(Color.Cyan, 2.8f))
                        {
                            ap.EndCap = LineCap.ArrowAnchor;
                            g.DrawLine(ap, px, py, px + dx * 0.75f, py + dy * 0.75f);
                        }
                    }
                    using (var rp = new Pen(Color.White, 2.2f))
                    using (var rbr = new SolidBrush(Color.FromArgb(255, 56, 189, 248)))
                    {
                        g.DrawEllipse(rp, px - 9, py - 9, 18, 18);
                        g.FillEllipse(rbr, px - 3.5f, py - 3.5f, 7, 7);
                    }
                }
            }

            picHeat.Image = heatBmp;
            picHeat.Invalidate();

            fpsFrames++;
            if (fpsSw.ElapsedMilliseconds >= 500)
            {
                liveFps = fpsFrames * 1000.0 / fpsSw.ElapsedMilliseconds;
                fpsFrames = 0; fpsSw.Restart();
            }

            curVHere = vHere;
            lblStageSpell.Text = string.Format("Stage {0} | 帧 {1} | 符卡 {2}",
                reader.Stage, reader.Frames, reader.SpellActive != 0 ? ("#" + reader.SpellIdx) : "道中/通常");
            lblCounts.Text = string.Format("同屏弹幕: {0,4}  敌机: {1,2}  激光: {2,2}", reader.NB, reader.NE, reader.NL);
            lblVHere.Text = string.Format("当前位置生存盆地 V_here : {0:F3}", vHere);
            lblVHere.ForeColor = ValueToColor(vHere);
            barVHere.Invalidate();
            lblVMax.Text = string.Format("全场最优盆地峰值 V_max  : {0:F3}", vMax);
            lblInferMs.Text = string.Format("CPU 推理: {0:F2} ms | 显示: {1:F1} FPS", inferMs, liveFps);
        }

        void DrawIdlePlaceholder()
        {
            using (var g = Graphics.FromImage(heatBmp))
            {
                g.Clear(Color.FromArgb(10, 16, 30));
                using (var f1 = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold))
                using (var f2 = new Font("Microsoft YaHei UI", 9.5f))
                using (var b1 = new SolidBrush(Color.FromArgb(147, 197, 253)))
                using (var b2 = new SolidBrush(C_MUTED))
                {
                    var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString("等待 th07.exe 游戏启动...", f1, b1, new RectangleF(0, 210, 480, 40), sf);
                    g.DrawString("请先在控制台启动「60fps LNNNN」或「高潮直达」\n本窗口将自动零侵入只读挂载并渲染实时生存盆地热力图\n\n也可以点击上方「终版论文高清图表画廊」立即浏览 8 张主图", f2, b2, new RectangleF(24, 255, 432, 120), sf);
                }
            }
            picHeat.Image = heatBmp;
            picHeat.Invalidate();
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            try { WinApi.SetProcessDPIAware(); } catch { }
            int tab = 0;
            string modelOverride = null, figOverride = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--gallery") tab = 1;
                else if (args[i] == "--model" && i + 1 < args.Length) modelOverride = args[++i];
                else if (args[i] == "--figures" && i + 1 < args.Length) figOverride = args[++i];
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new ViewerForm(tab, modelOverride, figOverride));
        }
    }
}
