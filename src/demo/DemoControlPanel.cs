using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Th07DemoPanel
{
    static class Win32
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hAfter, int x, int y, int cx, int cy, uint flags);
    }

    public class MainForm : Form
    {
        const string EXPECTED_MD5 = "0126AFCE1E805370D36C3482445E98DA";
        static readonly string REPO_ROOT = ResolveRepoRoot();
        static readonly string LOCAL_CFG = Path.Combine(REPO_ROOT, "configs", "local_paths.txt");
        static readonly string SCRIPT_LIVE   = Path.Combine(REPO_ROOT, "src", "demo", "scripts", "demo_60fps_live.ps1");
        static readonly string SCRIPT_4WIN   = Path.Combine(REPO_ROOT, "src", "demo", "scripts", "demo_4win_sandbox.ps1");
        static readonly string SCRIPT_CLIMAX = Path.Combine(REPO_ROOT, "src", "demo", "scripts", "demo_climax_jump.ps1");
        static readonly string VIEWER_EXE    = Path.Combine(REPO_ROOT, "bin", "AIBrainViewer.exe");
        static readonly string GPU_VIZ_PY    = Path.Combine(REPO_ROOT, "src", "demo", "live_gpu_train_viz.py");
        static readonly string RUNS_DIR      = Path.Combine(REPO_ROOT, "runs");
        string gameExePath = "";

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

        static string ResolvePythonExe()
        {
            string env = Environment.GetEnvironmentVariable("TH07_PYTHON");
            if (!string.IsNullOrEmpty(env) && File.Exists(env)) return env;
            string venvPyw = Path.Combine(REPO_ROOT, ".venv", "Scripts", "pythonw.exe");
            if (File.Exists(venvPyw)) return venvPyw;
            string venvPy = Path.Combine(REPO_ROOT, ".venv", "Scripts", "python.exe");
            if (File.Exists(venvPy)) return venvPy;
            return "pythonw.exe";
        }

        static string LoadGameExePath()
        {
            string env = Environment.GetEnvironmentVariable("TH07_EXE");
            if (!string.IsNullOrEmpty(env) && File.Exists(env)) return env;
            try
            {
                if (File.Exists(LOCAL_CFG))
                {
                    string saved = File.ReadAllText(LOCAL_CFG, Encoding.UTF8).Trim();
                    if (!string.IsNullOrEmpty(saved) && File.Exists(saved)) return saved;
                }
            }
            catch { }
            return "";
        }

        static void SaveGameExePath(string path)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LOCAL_CFG));
                File.WriteAllText(LOCAL_CFG, path ?? "", Encoding.UTF8);
            }
            catch { }
        }

        static readonly string[] CLEANUP_PROCS = { "th07", "FastBoot", "Th07Bot" };

        // Palette (Dark Slate Studio)
        static readonly Color C_BG       = Color.FromArgb(15, 23, 42);
        static readonly Color C_CARD     = Color.FromArgb(30, 41, 59);
        static readonly Color C_CARD_ALT = Color.FromArgb(22, 33, 52);
        static readonly Color C_BORDER   = Color.FromArgb(51, 65, 85);
        static readonly Color C_TEXT     = Color.FromArgb(248, 250, 252);
        static readonly Color C_MUTED    = Color.FromArgb(148, 163, 184);
        static readonly Color C_BLUE     = Color.FromArgb(37, 99, 235);
        static readonly Color C_BLUE_HV  = Color.FromArgb(29, 78, 216);
        static readonly Color C_VIOLET   = Color.FromArgb(124, 58, 237);
        static readonly Color C_VIOLET_H = Color.FromArgb(109, 40, 217);
        static readonly Color C_AMBER    = Color.FromArgb(217, 119, 6);
        static readonly Color C_AMBER_H  = Color.FromArgb(180, 83, 9);
        static readonly Color C_TEAL     = Color.FromArgb(13, 148, 136);
        static readonly Color C_TEAL_H   = Color.FromArgb(15, 118, 110);
        static readonly Color C_EMERALD  = Color.FromArgb(5, 150, 105);
        static readonly Color C_EMERALDH = Color.FromArgb(4, 120, 87);
        static readonly Color C_RED      = Color.FromArgb(220, 38, 38);
        static readonly Color C_RED_HV   = Color.FromArgb(185, 28, 28);
        static readonly Color C_BTN_SEC  = Color.FromArgb(51, 65, 85);
        static readonly Color C_BTN_SECH = Color.FromArgb(71, 85, 105);
        static readonly Color C_GREEN_BG = Color.FromArgb(6, 78, 59);
        static readonly Color C_GREEN_FG = Color.FromArgb(52, 211, 153);
        static readonly Color C_ERR_BG   = Color.FromArgb(127, 29, 29);
        static readonly Color C_ERR_FG   = Color.FromArgb(252, 165, 165);
        static readonly Color C_TERM_BG  = Color.FromArgb(2, 6, 23);

        // Controls
        Label lblMd5Badge, lblStatusDot, lblStatusText, lblTimerProcs, lblTelemetry;

        CheckBox chkAudio, chkKeepWindow;
        Button btnStartLive;

        ComboBox cmbPresent, cmbMode;
        TextBox txtSeeds;
        Button btnStart4Win;

        ComboBox cmbClimaxTarget;
        TextBox txtClimaxSeed;
        CheckBox chkClimaxAudio;
        Button btnStartClimax;

        Button btnOpenLiveHeat, btnOpenGallery, btnStartGpuViz;
        Button btnStopAll, btnRetile, btnVerify, btnOpenRuns, btnClearLog, btnBrowseGame;
        TextBox txtGameExe;
        RichTextBox rtbLog;

        // Runtime state
        Process activeRunner;
        Process gpuVizProc;
        Stopwatch runWatch = new Stopwatch();
        System.Windows.Forms.Timer uiTimer;
        bool stopRequested = false;
        readonly object procLock = new object();

        static readonly int[] PRESENT_VALUES = { 8, 4, 16, 1, 600 };
        static readonly int[] CLIMAX_STAGES  = { 6, 6, 5, 4, 2 };
        static readonly int[] CLIMAX_SPELLS  = { -1, 99, -1, -1, -1 };

        public MainForm()
        {
            Text = "东方妖妖梦 AI 演示控制台 · Phase B 双引擎";
            BackColor = C_BG;
            ForeColor = C_TEXT;
            Font = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Regular);
            ClientSize = new Size(744, 1054);
            MinimumSize = new Size(720, 950);
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;

            gameExePath = LoadGameExePath();
            try { if (!string.IsNullOrEmpty(gameExePath) && File.Exists(gameExePath)) Icon = Icon.ExtractAssociatedIcon(gameExePath); } catch { }
            PositionOnRightSide();
            BuildUI();

            uiTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            uiTimer.Tick += (s, e) => UpdateLiveCounters();
            uiTimer.Start();

            FormClosing += MainForm_FormClosing;
            Shown += (s, e) =>
            {
                VerifyEnvironment(true);
                AppendLog("控制台已就绪（DemoNative.dll 预编译加速模式）。支持 60fps 实机、4窗沙盒、高潮直达、AI 热力图与 RTX 3050 实时训练可视化。", Color.FromArgb(125, 211, 252));
            };
        }

        void PositionOnRightSide()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int x = wa.Right - Width - 28;
            int y = wa.Top + 28;
            if (x < wa.Left + 16) x = wa.Left + 16;
            if (y + Height > wa.Bottom - 16) y = Math.Max(wa.Top + 12, wa.Bottom - Height - 12);
            Location = new Point(x, y);
        }

        Panel MakeCard(int x, int y, int w, int h, Color bg)
        {
            var p = new Panel { Location = new Point(x, y), Size = new Size(w, h), BackColor = bg };
            p.Paint += (s, e) => { using (var pen = new Pen(C_BORDER, 1)) e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1); };
            return p;
        }

        Button MakeFlatButton(string text, int x, int y, int w, int h, Color bg, Color hover, float fontSize, bool bold)
        {
            var b = new Button
            {
                Text = text, Location = new Point(x, y), Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat, BackColor = bg, ForeColor = Color.White,
                Font = new Font("Microsoft YaHei UI", fontSize, bold ? FontStyle.Bold : FontStyle.Regular),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = hover;
            b.FlatAppearance.MouseDownBackColor = hover;
            return b;
        }

        void BuildUI()
        {
            int pad = 18;
            int contentW = ClientSize.Width - pad * 2; // 708

            // ===== Header =====
            var pnlHeader = new Panel
            {
                Location = new Point(0, 0), Size = new Size(ClientSize.Width, 74),
                BackColor = Color.FromArgb(18, 28, 49),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            pnlHeader.Paint += (s, e) => { using (var pen = new Pen(C_BORDER, 1)) e.Graphics.DrawLine(pen, 0, pnlHeader.Height - 1, pnlHeader.Width, pnlHeader.Height - 1); };
            Controls.Add(pnlHeader);

            var lblTitle = new Label
            {
                Text = "东方妖妖梦 AI 演示控制台", Location = new Point(pad, 10), AutoSize = true,
                Font = new Font("Microsoft YaHei UI", 14.5f, FontStyle.Bold), ForeColor = C_TEXT
            };
            var lblSub = new Label
            {
                Text = "Phase B 双引擎：PlannerV3(H=26) + ReachGrid(H=60) + ValNet v2(H=90) · Th07Bot.exe",
                Location = new Point(pad + 1, 44), AutoSize = true,
                Font = new Font("Microsoft YaHei UI", 8.5f), ForeColor = C_MUTED
            };
            lblMd5Badge = new Label
            {
                Text = "正在校验 MD5...", Location = new Point(ClientSize.Width - 214, 12), Size = new Size(196, 28),
                TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Bold),
                BackColor = C_BTN_SEC, ForeColor = C_TEXT, Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            pnlHeader.Controls.AddRange(new Control[] { lblTitle, lblSub, lblMd5Badge });

            // ===== Status & Telemetry Bar =====
            var cardStatus = MakeCard(pad, 84, contentW, 58, C_CARD_ALT);
            cardStatus.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(cardStatus);

            lblStatusDot = new Label { Text = "●", Location = new Point(12, 8), Size = new Size(20, 20), Font = new Font("Segoe UI", 10.5f, FontStyle.Bold), ForeColor = C_GREEN_FG };
            lblStatusText = new Label { Text = "当前状态：待机就绪", Location = new Point(34, 8), Size = new Size(420, 22), Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold), ForeColor = C_TEXT };
            lblTimerProcs = new Label
            {
                Text = "耗时 00:00  |  th07: 0  Bot: 0", Location = new Point(contentW - 244, 9), Size = new Size(232, 20),
                TextAlign = ContentAlignment.MiddleRight, Font = new Font("Consolas", 9.0f), ForeColor = C_MUTED,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            lblTelemetry = new Label
            {
                Text = "实时遥测：等待启动演示任务...", Location = new Point(14, 33), Size = new Size(contentW - 28, 19),
                Font = new Font("Consolas", 8.5f), ForeColor = Color.FromArgb(147, 197, 253),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            cardStatus.Controls.AddRange(new Control[] { lblStatusDot, lblStatusText, lblTimerProcs, lblTelemetry });

            // ===== Card 1: 60fps Live LNNNN =====
            var card1 = MakeCard(pad, 152, contentW, 124, C_CARD);
            card1.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(card1);

            var lblC1Title = new Label { Text = "01  演示 Phase B 零侵入 60fps 极限 LNNNN", Location = new Point(14, 10), AutoSize = true, Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold), ForeColor = Color.FromArgb(147, 197, 253) };
            var lblC1Desc = new Label { Text = "原版纯净 th07.exe 锁 60fps 运行 · 禁低速 + 禁开火 · 双引擎单帧决策 ~1.45 ms（左侧定位，可配 AI 热力图同屏）", Location = new Point(14, 33), Size = new Size(contentW - 28, 18), Font = new Font("Microsoft YaHei UI", 8.3f), ForeColor = C_MUTED };
            chkAudio = new CheckBox { Text = "开启 BGM 与音效（录屏推荐）", Location = new Point(16, 54), AutoSize = true, Checked = true, ForeColor = C_TEXT };
            chkKeepWindow = new CheckBox { Text = "通关后保留窗口并恢复键盘（保存 .rpy）", Location = new Point(256, 54), AutoSize = true, Checked = true, ForeColor = C_TEXT };
            btnStartLive = MakeFlatButton("▶  启动 Phase B 零侵入 60fps LNNNN 演示", 14, 80, contentW - 28, 34, C_BLUE, C_BLUE_HV, 9.8f, true);
            btnStartLive.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            btnStartLive.Click += (s, e) => LaunchLive60Fps();
            card1.Controls.AddRange(new Control[] { lblC1Title, lblC1Desc, chkAudio, chkKeepWindow, btnStartLive });

            // ===== Card 2: 4-Window Sandbox =====
            var card2 = MakeCard(pad, 286, contentW, 152, C_CARD);
            card2.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(card2);

            var lblC2Title = new Label { Text = "02  演示 4 窗口多开沙盒实时渲染", Location = new Point(14, 10), AutoSize = true, Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold), ForeColor = Color.FromArgb(196, 181, 253) };
            var lblC2Desc = new Label { Text = "4 颗独立 P-Core 并发锁种子运行 · 自动 2×2 整齐平铺至桌面左侧 · 合计 >3,000 FPS 高倍速并发渲染", Location = new Point(14, 32), Size = new Size(contentW - 28, 18), Font = new Font("Microsoft YaHei UI", 8.3f), ForeColor = C_MUTED };

            var lblPres = new Label { Text = "渲染频率:", Location = new Point(14, 57), AutoSize = true, ForeColor = C_MUTED };
            cmbPresent = new ComboBox { Location = new Point(80, 54), Size = new Size(256, 24), DropDownStyle = ComboBoxStyle.DropDownList, BackColor = C_BG, ForeColor = C_TEXT, FlatStyle = FlatStyle.Flat };
            cmbPresent.Items.AddRange(new object[] {
                "每 8 帧渲染 1 帧（推荐·丝滑极速）",
                "每 4 帧渲染 1 帧（超清流畅）",
                "每 16 帧渲染 1 帧（更高倍速）",
                "每 1 帧全渲染（无跳帧）",
                "每 600 帧渲染 1 帧（压测极限速）"
            });
            cmbPresent.SelectedIndex = 0;

            var lblMode = new Label { Text = "模式:", Location = new Point(350, 57), AutoSize = true, ForeColor = C_MUTED };
            cmbMode = new ComboBox { Location = new Point(390, 54), Size = new Size(304, 24), DropDownStyle = ComboBoxStyle.DropDownList, BackColor = C_BG, ForeColor = C_TEXT, FlatStyle = FlatStyle.Flat };
            cmbMode.Items.AddRange(new object[] { "Phase B 极限 LNNNN（禁低速+禁开火）", "标准 Lunatic LNN（开火+低速+收点）" });
            cmbMode.SelectedIndex = 0;

            var lblSeeds = new Label { Text = "4 局种子:", Location = new Point(14, 86), AutoSize = true, ForeColor = C_MUTED };
            txtSeeds = new TextBox { Text = "31001,31002,31004,31005", Location = new Point(80, 83), Size = new Size(256, 23), BackColor = C_BG, ForeColor = C_TEXT, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Consolas", 9.2f) };
            var lblSeedHint = new Label { Text = "默认 4 种子均经 20 局实测 0死0雷 通关", Location = new Point(350, 86), AutoSize = true, Font = new Font("Microsoft YaHei UI", 8.2f), ForeColor = C_MUTED };

            btnStart4Win = MakeFlatButton("▶  启动 4 窗口多开沙盒渲染演示", 14, 110, contentW - 28, 34, C_VIOLET, C_VIOLET_H, 9.8f, true);
            btnStart4Win.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            btnStart4Win.Click += (s, e) => Launch4WinSandbox();
            card2.Controls.AddRange(new Control[] { lblC2Title, lblC2Desc, lblPres, cmbPresent, lblMode, cmbMode, lblSeeds, txtSeeds, lblSeedHint, btnStart4Win });

            // ===== Card 3: Stage 6 Climax Fast-Forward -> Native 60fps =====
            var card3 = MakeCard(pad, 448, contentW, 130, C_CARD);
            card3.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(card3);

            var lblC3Title = new Label { Text = "03  高潮符卡直达（极速快进 → 自动热切 60fps 原声观赏）", Location = new Point(14, 10), AutoSize = true, Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold), ForeColor = Color.FromArgb(252, 211, 77) };
            var lblC3Desc = new Label { Text = "前面关卡沙盒 ~800 FPS 静音快进，到达目标关卡/符卡瞬间自动卸载沙盒恢复原版 60fps 与 BGM 供录屏", Location = new Point(14, 32), Size = new Size(contentW - 28, 18), Font = new Font("Microsoft YaHei UI", 8.3f), ForeColor = C_MUTED };

            var lblCT = new Label { Text = "直达目标:", Location = new Point(14, 58), AutoSize = true, ForeColor = C_MUTED };
            cmbClimaxTarget = new ComboBox { Location = new Point(80, 55), Size = new Size(292, 24), DropDownStyle = ComboBoxStyle.DropDownList, BackColor = C_BG, ForeColor = C_TEXT, FlatStyle = FlatStyle.Flat };
            cmbClimaxTarget.Items.AddRange(new object[] {
                "第 6 面开场 → 幽幽子终盘 (约2.5分钟快进)",
                "第 6 面 S6:sp99 蝴蝶螺旋符卡直达",
                "第 5 面开场 → 魂魄妖梦 (约1.8分钟快进)",
                "第 4 面开场 → 骚灵三姐妹 (约1.1分钟快进)",
                "第 2 面开场 → 快速验证热切 (~25秒测试)"
            });
            cmbClimaxTarget.SelectedIndex = 0;

            var lblCS = new Label { Text = "种子:", Location = new Point(384, 58), AutoSize = true, ForeColor = C_MUTED };
            txtClimaxSeed = new TextBox { Text = "31001", Location = new Point(422, 55), Size = new Size(76, 23), BackColor = C_BG, ForeColor = C_TEXT, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Consolas", 9.2f) };
            chkClimaxAudio = new CheckBox { Text = "到达后开启 BGM+音效", Location = new Point(510, 56), AutoSize = true, Checked = true, ForeColor = C_TEXT };

            btnStartClimax = MakeFlatButton("▶  启动高潮符卡直达（快进 → 自动切 60fps）", 14, 86, contentW - 28, 34, C_AMBER, C_AMBER_H, 9.8f, true);
            btnStartClimax.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            btnStartClimax.Click += (s, e) => LaunchClimaxJump();
            card3.Controls.AddRange(new Control[] { lblC3Title, lblC3Desc, lblCT, cmbClimaxTarget, lblCS, txtClimaxSeed, chkClimaxAudio, btnStartClimax });

            // ===== Row 4: Side-by-side Card 4 (AI Brain Heatmap + Gallery) & Card 5 (RTX 3050 Live GPU Train) =====
            int halfW = (contentW - 12) / 2; // 348
            var card4 = MakeCard(pad, 588, halfW, 134, C_CARD);
            Controls.Add(card4);
            var lblC4Title = new Label { Text = "04  AI 视角实时热力图 && 论文图库", Location = new Point(12, 10), AutoSize = true, Font = new Font("Microsoft YaHei UI", 10.0f, FontStyle.Bold), ForeColor = Color.FromArgb(94, 234, 212) };
            var lblC4Desc = new Label { Text = "独立副窗（可与游戏同屏）：实时推理渲染\nValNet v2 生存盆地，或浏览 8 张论文主图", Location = new Point(12, 32), Size = new Size(halfW - 24, 34), Font = new Font("Microsoft YaHei UI", 8.0f), ForeColor = C_MUTED };
            btnOpenLiveHeat = MakeFlatButton("▶ 实时 AI 盆地热力图", 12, 68, 174, 34, C_TEAL, C_TEAL_H, 9.0f, true);
            btnOpenLiveHeat.Click += (s, e) => LaunchAIBrainViewer(false);
            btnOpenGallery = MakeFlatButton("8 张论文图表画廊", 192, 68, 144, 34, C_BTN_SEC, C_BTN_SECH, 8.8f, true);
            btnOpenGallery.Click += (s, e) => LaunchAIBrainViewer(true);
            var lblC4Tip = new Label { Text = "自动居中于游戏窗口与本控制台之间", Location = new Point(12, 108), AutoSize = true, Font = new Font("Microsoft YaHei UI", 7.8f), ForeColor = C_MUTED };
            card4.Controls.AddRange(new Control[] { lblC4Title, lblC4Desc, btnOpenLiveHeat, btnOpenGallery, lblC4Tip });

            var card5 = MakeCard(pad + halfW + 12, 588, halfW, 134, C_CARD);
            Controls.Add(card5);
            var lblC5Title = new Label { Text = "05  RTX 3050 GPU 实时训练可视化", Location = new Point(12, 10), AutoSize = true, Font = new Font("Microsoft YaHei UI", 10.0f, FontStyle.Bold), ForeColor = Color.FromArgb(110, 231, 183) };
            var lblC5Desc = new Label { Text = "RTX 3050 CUDA 实时演练：Loss/AUC 曲线、\nS6:sp99 盆地预测演化与 GPU 负载监控", Location = new Point(12, 32), Size = new Size(halfW - 24, 34), Font = new Font("Microsoft YaHei UI", 8.0f), ForeColor = C_MUTED };
            btnStartGpuViz = MakeFlatButton("▶ 启动 RTX 3050 GPU 实时训练监视器", 12, 68, halfW - 24, 34, C_EMERALD, C_EMERALDH, 9.2f, true);
            btnStartGpuViz.Click += (s, e) => LaunchGpuTrainViz();
            var lblC5Tip = new Label { Text = "纯演练模式，绝不覆盖冻结模型 valnet_v2_basin.bin", Location = new Point(12, 108), AutoSize = true, Font = new Font("Microsoft YaHei UI", 7.8f), ForeColor = C_MUTED };
            card5.Controls.AddRange(new Control[] { lblC5Title, lblC5Desc, btnStartGpuViz, lblC5Tip });

            // ===== Control & Utilities Row =====
            btnStopAll = MakeFlatButton("■  停止游戏演示并清理进程", pad, 734, 246, 36, C_RED, C_RED_HV, 9.5f, true);
            btnStopAll.Click += (s, e) => StopAllDemos(true);

            btnRetile = MakeFlatButton("整理游戏窗口", pad + 258, 734, 142, 36, C_BTN_SEC, C_BTN_SECH, 9.0f, false);
            btnRetile.Click += (s, e) => RetileTh07Windows();

            btnVerify = MakeFlatButton("核验 MD5 状态", pad + 412, 734, 142, 36, C_BTN_SEC, C_BTN_SECH, 9.0f, false);
            btnVerify.Click += (s, e) => VerifyEnvironment(false);

            btnOpenRuns = MakeFlatButton("打开日志目录", pad + 566, 734, 142, 36, C_BTN_SEC, C_BTN_SECH, 9.0f, false);
            btnOpenRuns.Click += (s, e) => { if (Directory.Exists(RUNS_DIR)) Process.Start("explorer.exe", RUNS_DIR); };
            Controls.AddRange(new Control[] { btnStopAll, btnRetile, btnVerify, btnOpenRuns });

            // ===== Game Executable Path Picker =====
            var pnlGame = MakeCard(pad, 778, contentW, 42, C_CARD_ALT);
            pnlGame.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            var lblGame = new Label
            {
                Text = "原版 th07.exe:",
                Location = new Point(12, 12), AutoSize = true,
                Font = new Font("Microsoft YaHei UI", 8.5f), ForeColor = C_MUTED
            };
            txtGameExe = new TextBox
            {
                Text = gameExePath,
                Location = new Point(104, 9), Size = new Size(contentW - 224, 23),
                BackColor = C_BG, ForeColor = C_TEXT, BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 8.6f), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            txtGameExe.TextChanged += (s, e) => { gameExePath = txtGameExe.Text.Trim(); };
            btnBrowseGame = MakeFlatButton("浏览...", contentW - 110, 6, 98, 30, C_BTN_SEC, C_BTN_SECH, 8.6f, true);
            btnBrowseGame.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnBrowseGame.Click += (s, e) => BrowseGameExe();
            pnlGame.Controls.AddRange(new Control[] { lblGame, txtGameExe, btnBrowseGame });
            Controls.Add(pnlGame);

            // ===== Live Log Console =====
            var lblLogHeader = new Label { Text = "实时运行日志与遥测输出", Location = new Point(pad, 828), AutoSize = true, Font = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Bold), ForeColor = C_MUTED };
            btnClearLog = MakeFlatButton("清空日志", ClientSize.Width - pad - 82, 825, 82, 22, C_BTN_SEC, C_BTN_SECH, 8.0f, false);
            btnClearLog.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnClearLog.Click += (s, e) => rtbLog.Clear();

            rtbLog = new RichTextBox
            {
                Location = new Point(pad, 852), Size = new Size(contentW, ClientSize.Height - 868),
                BackColor = C_TERM_BG, ForeColor = Color.FromArgb(226, 232, 240),
                Font = new Font("Consolas", 8.6f), ReadOnly = true, BorderStyle = BorderStyle.FixedSingle,
                WordWrap = true, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };
            Controls.AddRange(new Control[] { lblLogHeader, btnClearLog, rtbLog });
        }

        void SetRunningUI(bool running, string labelText)
        {
            if (InvokeRequired) { BeginInvoke((Action)(() => SetRunningUI(running, labelText))); return; }
            btnStartLive.Enabled = !running;
            btnStart4Win.Enabled = !running;
            btnStartClimax.Enabled = !running;
            chkAudio.Enabled = !running;
            chkKeepWindow.Enabled = !running;
            cmbPresent.Enabled = !running;
            cmbMode.Enabled = !running;
            txtSeeds.Enabled = !running;
            cmbClimaxTarget.Enabled = !running;
            txtClimaxSeed.Enabled = !running;
            chkClimaxAudio.Enabled = !running;

            lblStatusDot.ForeColor = running ? Color.FromArgb(251, 191, 36) : C_GREEN_FG;
            lblStatusText.Text = running ? ("运行中：" + labelText) : ("当前状态：" + labelText);
        }

        void AppendLog(string line, Color? color = null)
        {
            if (IsDisposed) return;
            if (InvokeRequired) { BeginInvoke((Action)(() => AppendLog(line, color))); return; }
            if (rtbLog.Lines.Length > 550)
            {
                rtbLog.Clear();
                rtbLog.AppendText("[日志已自动轮转，完整日志保留在 runs\\]\r\n");
            }
            string ts = DateTime.Now.ToString("HH:mm:ss");
            rtbLog.SelectionStart = rtbLog.TextLength;
            rtbLog.SelectionLength = 0;
            rtbLog.SelectionColor = Color.FromArgb(100, 116, 139);
            rtbLog.AppendText("[" + ts + "] ");
            rtbLog.SelectionColor = color ?? Color.FromArgb(226, 232, 240);
            rtbLog.AppendText(line + "\r\n");
            rtbLog.ScrollToCaret();
        }

        void UpdateTelemetryFromLine(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            if (line.StartsWith("LIVE_STAT "))
            {
                string f = MatchGroup(line, @"f=(\d+)");
                string stg = MatchGroup(line, @"stage=(\d+)");
                string nb = MatchGroup(line, @"nb=(\d+)");
                string lives = MatchGroup(line, @"lives=(\d+)");
                string used = MatchGroup(line, @"used=(\d+)");
                string dth = MatchGroup(line, @"dth=(\d+)");
                string ms = MatchGroup(line, @"ms=([0-9.]+)");
                string msg = string.Format("实时遥测：Stage {0} | 帧 {1} | 弹幕 {2} | 残机 {3} | 死 {4} | 雷 {5} | 决策 {6}ms",
                    stg, f, nb, lives, dth, used, ms);
                BeginInvoke((Action)(() => lblTelemetry.Text = msg));
            }
            else if (line.StartsWith("FF_STAT "))
            {
                BeginInvoke((Action)(() => lblTelemetry.Text = "快进直达中：" + line.Substring(8)));
            }
            else if (line.StartsWith("CLIMAX_TARGET_REACHED"))
            {
                BeginInvoke((Action)(() => lblTelemetry.Text = "★ 已到达高潮目标！正在无缝切回原版 60fps 与原声..."));
            }
            else if (line.StartsWith("SBX_DASH "))
            {
                BeginInvoke((Action)(() => lblTelemetry.Text = "沙盒遥测：" + line.Substring(9)));
            }
            else if (line.StartsWith("SANDBOX_SUMMARY ") || line.StartsWith("SUMMARY DONE "))
            {
                BeginInvoke((Action)(() => lblTelemetry.Text = "完成摘要：" + line));
            }
        }

        static string MatchGroup(string text, string pattern)
        {
            var m = Regex.Match(text, pattern);
            return m.Success ? m.Groups[1].Value : "?";
        }

        void UpdateLiveCounters()
        {
            int nGame = Process.GetProcessesByName("th07").Length;
            int nBot = Process.GetProcessesByName("Th07Bot").Length;
            string elapsed = runWatch.IsRunning
                ? string.Format("{0:00}:{1:00}", (int)runWatch.Elapsed.TotalMinutes, runWatch.Elapsed.Seconds)
                : "00:00";
            lblTimerProcs.Text = string.Format("耗时 {0}  |  th07: {1}  Bot: {2}", elapsed, nGame, nBot);
        }

        void BrowseGameExe()
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "选择原版纯净 th07.exe (PCB 1.00b)";
                dlg.Filter = "th07.exe|th07.exe|Executable (*.exe)|*.exe";
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    gameExePath = dlg.FileName;
                    txtGameExe.Text = gameExePath;
                    SaveGameExePath(gameExePath);
                    VerifyEnvironment(false);
                }
            }
        }

        bool VerifyEnvironment(bool quiet)
        {
            string md5 = "";
            bool ok = false;
            try
            {
                if (!string.IsNullOrEmpty(gameExePath) && File.Exists(gameExePath))
                {
                    using (var md5Alg = MD5.Create())
                    using (var fs = File.OpenRead(gameExePath))
                    {
                        md5 = BitConverter.ToString(md5Alg.ComputeHash(fs)).Replace("-", "").ToUpperInvariant();
                        ok = (md5 == EXPECTED_MD5);
                    }
                }
            }
            catch (Exception ex) { md5 = "ERR:" + ex.Message; }

            if (ok) { lblMd5Badge.Text = "✓ 原版 MD5 零侵入通过"; lblMd5Badge.BackColor = C_GREEN_BG; lblMd5Badge.ForeColor = C_GREEN_FG; }
            else if (string.IsNullOrEmpty(gameExePath)) { lblMd5Badge.Text = "请选择 th07.exe"; lblMd5Badge.BackColor = C_BTN_SEC; lblMd5Badge.ForeColor = C_TEXT; }
            else { lblMd5Badge.Text = "✕ MD5 校验异常！"; lblMd5Badge.BackColor = C_ERR_BG; lblMd5Badge.ForeColor = C_ERR_FG; }

            if (!quiet)
            {
                int nGame = Process.GetProcessesByName("th07").Length;
                int nBot = Process.GetProcessesByName("Th07Bot").Length;
                AppendLog(string.Format("环境核验：th07.exe MD5={0} (MATCH={1}) | 活跃进程 th07={2}, Th07Bot={3}",
                    string.IsNullOrEmpty(md5) ? "UNSET" : md5, ok, nGame, nBot), ok ? C_GREEN_FG : C_ERR_FG);
            }
            return ok;
        }

        void LaunchLive60Fps()
        {
            if (!File.Exists(SCRIPT_LIVE) || !VerifyEnvironment(false)) return;
            var args = new StringBuilder();
            args.AppendFormat("-NoProfile -ExecutionPolicy Bypass -File \"{0}\" -GameExe \"{1}\"", SCRIPT_LIVE, gameExePath);
            if (!chkAudio.Checked) args.Append(" -Mute");
            if (!chkKeepWindow.Checked) args.Append(" -KillOnExit");
            StartPowerShellDemo("Phase B 零侵入 60fps LNNNN", args.ToString());
        }

        void Launch4WinSandbox()
        {
            if (!File.Exists(SCRIPT_4WIN) || !VerifyEnvironment(false)) return;
            string seedsRaw = txtSeeds.Text.Trim();
            if (!Regex.IsMatch(seedsRaw, @"^\d+(\s*,\s*\d+)*$"))
            {
                MessageBox.Show("种子格式不正确，请输入英文逗号分隔的整数，例如：31001,31002,31004,31005", "输入检查", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            int presentVal = PRESENT_VALUES[Math.Max(0, Math.Min(PRESENT_VALUES.Length - 1, cmbPresent.SelectedIndex))];
            string modeVal = (cmbMode.SelectedIndex == 1) ? "Std_Dual_LNN" : "PhaseB_LNNNN";
            string args = string.Format("-NoProfile -ExecutionPolicy Bypass -File \"{0}\" -GameExe \"{1}\" -Seeds \"{2}\" -PresentEvery {3} -Mode {4}",
                SCRIPT_4WIN, gameExePath, seedsRaw.Replace(" ", ""), presentVal, modeVal);
            StartPowerShellDemo(string.Format("4 窗口沙盒渲染 ({0}, Render 1/{1})", modeVal, presentVal), args);
        }

        void LaunchClimaxJump()
        {
            if (!File.Exists(SCRIPT_CLIMAX) || !VerifyEnvironment(false)) return;
            int seedVal;
            if (!int.TryParse(txtClimaxSeed.Text.Trim(), out seedVal) || seedVal < 1)
            {
                MessageBox.Show("请输入有效的正整数种子（例如 31001）。", "输入检查", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            int idx = Math.Max(0, Math.Min(CLIMAX_STAGES.Length - 1, cmbClimaxTarget.SelectedIndex));
            int stg = CLIMAX_STAGES[idx];
            int sp = CLIMAX_SPELLS[idx];
            var sb = new StringBuilder();
            sb.AppendFormat("-NoProfile -ExecutionPolicy Bypass -File \"{0}\" -GameExe \"{1}\" -TargetStage {2} -TargetSpell {3} -Seed {4}",
                SCRIPT_CLIMAX, gameExePath, stg, sp, seedVal);
            if (!chkClimaxAudio.Checked) sb.Append(" -Mute");
            string label = sp >= 0 ? string.Format("高潮直达 S{0}:sp{1} → 60fps", stg, sp) : string.Format("高潮直达 第{0}面 → 60fps", stg);
            StartPowerShellDemo(label, sb.ToString());
        }

        void LaunchAIBrainViewer(bool openGallery)
        {
            if (!File.Exists(VIEWER_EXE))
            {
                MessageBox.Show("未找到 " + VIEWER_EXE + "，请先运行 scripts\\build.ps1。", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = VIEWER_EXE,
                    Arguments = openGallery ? "--gallery" : "",
                    WorkingDirectory = REPO_ROOT,
                    UseShellExecute = true
                };
                Process.Start(psi);
                AppendLog(openGallery ? "已打开「终版论文高清图表画廊」(8 张主图)。" : "已打开「实时 AI 生存盆地热力图」副窗（自动零侵入只读连接 th07.exe）。", Color.FromArgb(94, 234, 212));
            }
            catch (Exception ex) { AppendLog("启动 AIBrainViewer 失败：" + ex.Message, C_ERR_FG); }
        }

        void LaunchGpuTrainViz()
        {
            if (!File.Exists(GPU_VIZ_PY))
            {
                MessageBox.Show("未找到 " + GPU_VIZ_PY, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            string pyExe = ResolvePythonExe();
            try
            {
                if (gpuVizProc != null && !gpuVizProc.HasExited)
                {
                    AppendLog("GPU 训练监视器窗口已在运行中。", Color.FromArgb(251, 191, 36));
                    return;
                }
                var psi = new ProcessStartInfo
                {
                    FileName = pyExe,
                    Arguments = "\"" + GPU_VIZ_PY + "\" 8",
                    WorkingDirectory = REPO_ROOT,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                gpuVizProc = Process.Start(psi);
                AppendLog("已启动「GPU 神经网络实时训练可视化监视器」（只读演练，不修改冻结权重）。", C_GREEN_FG);
            }
            catch (Exception ex) { AppendLog("启动 GPU 训练可视化失败：" + ex.Message + "（可设置 TH07_PYTHON 环境变量）", C_ERR_FG); }
        }

        void StartPowerShellDemo(string modeLabel, string psArgs)
        {
            lock (procLock)
            {
                if (activeRunner != null && !activeRunner.HasExited)
                {
                    AppendLog("已有游戏演示正在运行，请先点击红色停止按钮。", Color.FromArgb(251, 191, 36));
                    return;
                }
                stopRequested = false;
            }

            SetRunningUI(true, modeLabel);
            lblTelemetry.Text = "实时遥测：正在启动原版 th07.exe 与 Phase B 双引擎...";
            AppendLog("============================================================", C_MUTED);
            AppendLog("开始启动演示：" + modeLabel, Color.FromArgb(96, 165, 250));
            runWatch.Restart();

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = psArgs,
                WorkingDirectory = REPO_ROOT,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
            p.OutputDataReceived += (s, e) =>
            {
                if (e.Data == null) return;
                UpdateTelemetryFromLine(e.Data);
                Color col = Color.FromArgb(226, 232, 240);
                if (e.Data.StartsWith("MD5_OK") || e.Data.Contains("MATCH=True") || e.Data.StartsWith("SUMMARY CLEARED") || e.Data.StartsWith("CLIMAX_TARGET_REACHED") || e.Data.StartsWith("SANDBOX_DETACHED=True"))
                    col = C_GREEN_FG;
                else if (e.Data.StartsWith("LIVE_STAT") || e.Data.StartsWith("SBX_DASH") || e.Data.StartsWith("FF_STAT"))
                    col = Color.FromArgb(147, 197, 253);
                else if (e.Data.Contains("FAIL") || e.Data.Contains("MISMATCH") || e.Data.Contains("WARN"))
                    col = Color.FromArgb(251, 191, 36);
                AppendLog(e.Data, col);
            };
            p.ErrorDataReceived += (s, e) =>
            {
                if (e.Data == null) return;
                AppendLog("[STDERR] " + e.Data, C_ERR_FG);
            };
            p.Exited += (s, e) =>
            {
                int code = -1;
                try { code = p.ExitCode; } catch { }
                runWatch.Stop();
                lock (procLock) { activeRunner = null; }
                bool wasStopped = stopRequested;
                string doneMsg = wasStopped ? "已手动停止并清理" : (code == 0 ? "演示正常结束（待机就绪）" : ("演示异常退出 ExitCode=" + code));
                SetRunningUI(false, doneMsg);
                AppendLog("任务结束：" + doneMsg, wasStopped ? Color.FromArgb(251, 191, 36) : (code == 0 ? C_GREEN_FG : C_ERR_FG));
                BeginInvoke((Action)(() => VerifyEnvironment(true)));
            };

            try
            {
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                lock (procLock) { activeRunner = p; }
            }
            catch (Exception ex)
            {
                runWatch.Stop();
                SetRunningUI(false, "启动失败");
                AppendLog("启动 PowerShell 失败：" + ex.Message, C_ERR_FG);
            }
        }

        void StopAllDemos(bool logToUi)
        {
            stopRequested = true;
            lock (procLock)
            {
                if (activeRunner != null)
                {
                    try { if (!activeRunner.HasExited) activeRunner.Kill(); } catch { }
                    activeRunner = null;
                }
            }
            int killed = 0;
            foreach (string name in CLEANUP_PROCS)
            {
                foreach (var proc in Process.GetProcessesByName(name))
                {
                    try { proc.Kill(); killed++; } catch { }
                }
            }
            runWatch.Stop();
            if (logToUi && !IsDisposed)
            {
                SetRunningUI(false, "已停止并清理全部游戏进程");
                lblTelemetry.Text = "实时遥测：所有游戏与 Bot 进程已清空。";
                AppendLog(string.Format("已执行一键清理：终止 {0} 个游戏/Bot 进程。", killed), Color.FromArgb(251, 191, 36));
                VerifyEnvironment(false);
            }
        }

        void RetileTh07Windows()
        {
            var procs = new List<Process>(Process.GetProcessesByName("th07"));
            procs.Sort((a, b) => a.Id.CompareTo(b.Id));
            if (procs.Count == 0) { AppendLog("当前没有运行中的 th07.exe 窗口。", C_MUTED); return; }
            if (procs.Count == 1)
            {
                IntPtr h = procs[0].MainWindowHandle;
                if (h != IntPtr.Zero)
                {
                    Win32.ShowWindow(h, 9);
                    Win32.SetWindowPos(h, IntPtr.Zero, 48, 120, 0, 0, 0x0001 | 0x0040);
                    AppendLog("已将单窗口 th07.exe 归位至 (48, 120)。", C_GREEN_FG);
                }
                return;
            }
            int ox = 24, oy = 24, gap = 14;
            for (int i = 0; i < procs.Count; i++)
            {
                IntPtr h = procs[i].MainWindowHandle;
                if (h == IntPtr.Zero) continue;
                Win32.ShowWindow(h, 9);
                Win32.RECT rc;
                Win32.GetWindowRect(h, out rc);
                int w = rc.Right - rc.Left, ht = rc.Bottom - rc.Top;
                if (w < 400) w = 646; if (ht < 300) ht = 509;
                int x = ox + (i % 2) * (w + gap);
                int y = oy + (i / 2) * (ht + gap);
                Win32.SetWindowPos(h, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0010 | 0x0040);
            }
            AppendLog(string.Format("已重新将 {0} 个 th07.exe 窗口按 2×2 网格整齐排列。", procs.Count), C_GREEN_FG);
        }

        void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            bool running = false;
            lock (procLock) { running = (activeRunner != null && !activeRunner.HasExited); }
            if (running)
            {
                var r = MessageBox.Show(
                    "当前仍有演示任务正在运行。关闭控制台将一并终止游戏与 Bot 进程，确认退出？",
                    "退出确认", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r != DialogResult.Yes) { e.Cancel = true; return; }
                StopAllDemos(false);
            }
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            try { Win32.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
