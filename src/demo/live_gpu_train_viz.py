import argparse
import os
import queue
import subprocess
import sys
import threading
import time
import tkinter as tk
from tkinter import ttk

import matplotlib
matplotlib.use("TkAgg")
import matplotlib.pyplot as plt
from matplotlib.backends.backend_tkagg import FigureCanvasTkAgg
import matplotlib.gridspec as gridspec
import numpy as np

# Configure crisp dark-theme Chinese font for Matplotlib
plt.rcParams["font.sans-serif"] = ["Microsoft YaHei", "SimHei", "DejaVu Sans"]
plt.rcParams["axes.unicode_minus"] = False

C_IN, C_OUT, GRID_H, GRID_W = 12, 3, 28, 24
AREA = GRID_H * GRID_W
IN_LEN = C_IN * AREA
OUT_LEN = C_OUT * AREA

META_DTYPE = np.dtype([
    ("seed", "<i4"), ("stage", "<i4"), ("fs", "<i4"),
    ("px", "<f4"), ("py", "<f4"),
    ("spellIdx", "<i2"), ("flags", "<u2"),
    ("bestDir", "u1"), ("pv3Surv", "u1"), ("pv3Viab", "u1"), ("isCrisis", "u1"),
    ("crisisDist", "<i2"), ("minFutS1000", "<i2"),
])

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
DEFAULT_TRAIN_PREFIX = os.path.join(REPO_ROOT, "data", "train_basin_s28")
DEFAULT_VAL_PREFIX   = os.path.join(REPO_ROOT, "data", "val_basin_s4")


def query_nvidia_smi():
    try:
        out = subprocess.check_output(
            ["nvidia-smi", "--query-gpu=name,utilization.gpu,memory.used,memory.total,temperature.gpu",
             "--format=csv,noheader,nounits"],
            creationflags=0x08000000, timeout=1.5
        ).decode("utf-8", errors="ignore").strip().splitlines()[0]
        parts = [p.strip() for p in out.split(",")]
        return {
            "name": parts[0],
            "util": float(parts[1]),
            "mem_used": float(parts[2]),
            "mem_tot": float(parts[3]),
            "temp": float(parts[4]),
        }
    except Exception:
        return None


class LiveGpuTrainApp:
    def __init__(self, root: tk.Tk, epochs: int = 8, batch_size: int = 256,
                 train_prefix: str = DEFAULT_TRAIN_PREFIX, val_prefix: str = DEFAULT_VAL_PREFIX):
        self.root = root
        self.epochs = epochs
        self.batch_size = batch_size
        self.train_prefix = train_prefix
        self.val_prefix = val_prefix
        self.stop_event = threading.Event()
        self.pause_event = threading.Event()
        self.reset_event = threading.Event()
        self.msg_q = queue.Queue(maxsize=4)

        self.root.title("东方妖妖梦 ValNet v2 · RTX 3050 GPU 神经网络实时训练可视化")
        self.root.configure(bg="#0F172A")
        self.root.geometry("1340x820+40+40")
        self.root.minsize(1120, 720)

        self._build_header()
        self._build_plots()

        self.worker = threading.Thread(target=self._train_worker, daemon=True)
        self.worker.start()

        self.root.protocol("WM_DELETE_WINDOW", self._on_close)
        self.root.after(120, self._poll_queue)

    def _build_header(self):
        hdr = tk.Frame(self.root, bg="#121C31", height=64)
        hdr.pack(fill="x", side="top")
        hdr.pack_propagate(False)

        left = tk.Frame(hdr, bg="#121C31")
        left.pack(side="left", padx=18, pady=8)
        tk.Label(
            left, text="ValNet v2 (MobileUNetV1 · 15,859 参数) — RTX 3050 GPU 实时训练监视器",
            font=("Microsoft YaHei UI", 13, "bold"), fg="#F8FAFC", bg="#121C31"
        ).pack(anchor="w")
        self.lbl_status = tk.Label(
            left, text="正在初始化 PyTorch CUDA (RTX 3050) 并映射 126,000 帧生存盆地数据集（只读演练，不覆盖冻结权重）...",
            font=("Microsoft YaHei UI", 9), fg="#93C5FD", bg="#121C31"
        )
        self.lbl_status.pack(anchor="w")

        right = tk.Frame(hdr, bg="#121C31")
        right.pack(side="right", padx=16)

        self.btn_pause = tk.Button(
            right, text="⏸ 暂停训练", command=self._toggle_pause,
            bg="#334155", fg="white", activebackground="#475569", activeforeground="white",
            relief="flat", font=("Microsoft YaHei UI", 9, "bold"), padx=12, pady=6, cursor="hand2"
        )
        self.btn_pause.pack(side="left", padx=4)

        self.btn_reset = tk.Button(
            right, text="↻ 重新从零演示", command=self._trigger_reset,
            bg="#2563EB", fg="white", activebackground="#1D4ED8", activeforeground="white",
            relief="flat", font=("Microsoft YaHei UI", 9, "bold"), padx=12, pady=6, cursor="hand2"
        )
        self.btn_reset.pack(side="left", padx=4)

        tk.Button(
            right, text="■ 停止关闭", command=self._on_close,
            bg="#DC2626", fg="white", activebackground="#B91C1C", activeforeground="white",
            relief="flat", font=("Microsoft YaHei UI", 9, "bold"), padx=12, pady=6, cursor="hand2"
        ).pack(side="left", padx=4)

        # Progress bar strip
        pbar_fr = tk.Frame(self.root, bg="#0F172A")
        pbar_fr.pack(fill="x", padx=18, pady=(6, 0))
        style = ttk.Style()
        style.theme_use("clam")
        style.configure("Blue.Horizontal.TProgressbar", troughcolor="#1E293B", background="#3B82F6", bordercolor="#334155")
        self.pbar = ttk.Progressbar(pbar_fr, style="Blue.Horizontal.TProgressbar", mode="determinate", maximum=100)
        self.pbar.pack(fill="x", side="left", expand=True)
        self.lbl_prog = tk.Label(pbar_fr, text="  0.0%  |  Epoch 0/0", font=("Consolas", 10, "bold"), fg="#E2E8F0", bg="#0F172A")
        self.lbl_prog.pack(side="right")

    def _build_plots(self):
        self.fig = plt.Figure(figsize=(13.0, 7.1), dpi=100, facecolor="#0F172A")
        gs = gridspec.GridSpec(2, 2, figure=self.fig, height_ratios=[1.0, 1.15], width_ratios=[1.05, 1.0],
                               hspace=0.34, wspace=0.22, left=0.06, right=0.97, top=0.93, bottom=0.07)

        # 1. Top-left: Loss curve
        self.ax_loss = self.fig.add_subplot(gs[0, 0])
        self._style_ax(self.ax_loss, "实时训练 & 验证损失 (Basin SmoothL1 + BCE)", "GPU 更新步数 (Step)", "Loss")
        self.ln_tr_loss, = self.ax_loss.plot([], [], color="#60A5FA", lw=1.8, label="Train Loss (滑动均值)")
        self.ln_va_loss, = self.ax_loss.plot([], [], color="#34D399", lw=2.2, marker="o", ms=3.5, label="Val Loss (未见4局)")
        self.ax_loss.legend(loc="upper right", facecolor="#1E293B", edgecolor="#334155", labelcolor="#F8FAFC", fontsize=8.5)

        # 2. Top-right: Val MAE & AUC_trap
        self.ax_met = self.fig.add_subplot(gs[0, 1])
        self._style_ax(self.ax_met, "实时验证指标：陷阱辨识 AUC_trap ↑ & 误差 MAE ↓", "GPU 更新步数 (Step)", "指标数值")
        self.ln_auc, = self.ax_met.plot([], [], color="#F59E0B", lw=2.2, marker="s", ms=3.5, label="AUC_trap (陷阱检测 ↑)")
        self.ln_mae, = self.ax_met.plot([], [], color="#F472B6", lw=2.0, marker="^", ms=3.5, label="MAE_Bot90 (预测误差 ↓)")
        self.ax_met.set_ylim(0.0, 1.02)
        self.ax_met.legend(loc="center right", facecolor="#1E293B", edgecolor="#334155", labelcolor="#F8FAFC", fontsize=8.5)

        # 3. Bottom-left: 3-column live prediction evolution on a real S6:sp99 validation frame!
        sub_gs = gridspec.GridSpecFromSubplotSpec(1, 3, subplot_spec=gs[1, 0], wspace=0.10)
        self.ax_in = self.fig.add_subplot(sub_gs[0, 0])
        self.ax_gt = self.fig.add_subplot(sub_gs[0, 1])
        self.ax_pr = self.fig.add_subplot(sub_gs[0, 2])
        zero_img = np.zeros((GRID_H, GRID_W), dtype=np.float32)
        self.im_in = self.ax_in.imshow(zero_img, cmap="magma", vmin=0, vmax=1, aspect="auto", interpolation="bilinear")
        self.im_gt = self.ax_gt.imshow(zero_img, cmap="RdYlGn", vmin=0, vmax=1, aspect="auto", interpolation="bilinear")
        self.im_pr = self.ax_pr.imshow(zero_img, cmap="RdYlGn", vmin=0, vmax=1, aspect="auto", interpolation="bilinear")
        for ax, t in [(self.ax_in, "输入：弹幕密度场"), (self.ax_gt, "真实前向生存盆地"), (self.ax_pr, "GPU 实时预测演化")]:
            ax.set_facecolor("#020617")
            ax.set_title(t, color="#E2E8F0", fontsize=9.5, fontweight="bold", pad=5)
            ax.set_xticks([]); ax.set_yticks([])
            for sp in ax.spines.values(): sp.set_color("#334155")

        # 4. Bottom-right: Live RTX 3050 GPU Utilization & Throughput monitor
        self.ax_gpu = self.fig.add_subplot(gs[1, 1])
        self._style_ax(self.ax_gpu, "NVIDIA RTX 3050 实时硬件监控 (GPU 利用率 & 吞吐)", "采样序号", "GPU 利用率 (%)")
        self.ax_gpu.set_ylim(0, 108)
        self.ln_gpu, = self.ax_gpu.plot([], [], color="#A78BFA", lw=2.2, label="GPU Util (%)")
        self.fill_gpu = None
        self.txt_gpu_hud = self.ax_gpu.text(
            0.03, 0.94, "等待 CUDA 预热...", transform=self.ax_gpu.transAxes,
            va="top", ha="left", color="#F8FAFC", fontsize=9.2, family="Microsoft YaHei",
            bbox=dict(boxstyle="round,pad=0.4", facecolor="#1E293B", edgecolor="#475569", alpha=0.92)
        )

        self.canvas = FigureCanvasTkAgg(self.fig, master=self.root)
        self.canvas.get_tk_widget().pack(fill="both", expand=True, padx=10, pady=(4, 10))
        self.canvas.draw()

    @staticmethod
    def _style_ax(ax, title, xlabel, ylabel):
        ax.set_facecolor("#0B1220")
        ax.set_title(title, color="#F8FAFC", fontsize=10, fontweight="bold", pad=7)
        ax.set_xlabel(xlabel, color="#94A3B8", fontsize=8.5)
        ax.set_ylabel(ylabel, color="#94A3B8", fontsize=8.5)
        ax.tick_params(colors="#94A3B8", labelsize=8.2)
        ax.grid(True, color="#1E293B", linestyle="--", linewidth=0.7)
        for sp in ax.spines.values():
            sp.set_color("#334155")

    def _toggle_pause(self):
        if self.pause_event.is_set():
            self.pause_event.clear()
            self.btn_pause.config(text="⏸ 暂停训练", bg="#334155")
        else:
            self.pause_event.set()
            self.btn_pause.config(text="▶ 继续训练", bg="#059669")

    def _trigger_reset(self):
        self.pause_event.clear()
        self.btn_pause.config(text="⏸ 暂停训练", bg="#334155")
        self.reset_event.set()

    def _on_close(self):
        self.stop_event.set()
        try:
            self.root.destroy()
        except Exception:
            pass

    def _emit(self, payload):
        try:
            if self.msg_q.full():
                try:
                    self.msg_q.get_nowait()
                except queue.Empty:
                    pass
            self.msg_q.put_nowait(payload)
        except Exception:
            pass

    def _train_worker(self):
        try:
            import torch
            import torch.nn as nn
            import torch.nn.functional as F
            from sklearn.metrics import roc_auc_score
        except Exception as e:
            self._emit({"error": f"PyTorch 导入失败: {e}"})
            return

        device = torch.device("cuda" if torch.cuda.is_available() else "cpu")
        gpu_name = torch.cuda.get_device_name(0) if device.type == "cuda" else "CPU"
        self._emit({"status": f"CUDA 已就绪 ({gpu_name})，正在映射训练/验证数据集..."})

        for pfx in (self.train_prefix, self.val_prefix):
            for suf in ("_X.u8", "_Y.u8", "_M.bin"):
                if not os.path.exists(pfx + suf):
                    self._emit({
                        "error": (
                            f"未找到数据集文件: {pfx + suf}\n"
                            "请先按 docs/04-sandbox-and-evaluation.md 使用 RecBin + HindsightLabelerBasin 生成数据，"
                            "或通过 --train-prefix / --val-prefix 指定已有数据集路径。"
                        )
                    })
                    return

        # Zero-copy memmap so startup is instant (<0.2s)
        tr_x = np.memmap(self.train_prefix + "_X.u8", dtype=np.uint8, mode="r")
        tr_n = tr_x.size // IN_LEN
        tr_x = tr_x.reshape(tr_n, C_IN, GRID_H, GRID_W)
        tr_y = np.memmap(self.train_prefix + "_Y.u8", dtype=np.uint8, mode="r").reshape(tr_n, C_OUT, GRID_H, GRID_W)
        tr_m = np.fromfile(self.train_prefix + "_M.bin", dtype=META_DTYPE)
        tr_crisis = tr_m["isCrisis"].astype(np.uint8)

        va_x = np.memmap(self.val_prefix + "_X.u8", dtype=np.uint8, mode="r")
        va_n = va_x.size // IN_LEN
        va_x = va_x.reshape(va_n, C_IN, GRID_H, GRID_W)
        va_y = np.memmap(self.val_prefix + "_Y.u8", dtype=np.uint8, mode="r").reshape(va_n, C_OUT, GRID_H, GRID_W)
        va_m = np.fromfile(self.val_prefix + "_M.bin", dtype=META_DTYPE)

        # Pick an iconic high-density Stage 6 sp99 validation frame for live prediction evolution!
        sp99_idx = np.flatnonzero((va_m["stage"] == 6) & (va_m["spellIdx"] == 99))
        if len(sp99_idx) > 0:
            # Choose frame with highest contrast (rich mix of safe basin & danger trap)
            sub = sp99_idx[::max(1, len(sp99_idx) // 40)]
            stds = [float(va_y[i, 2, 1:27, 1:23].std()) for i in sub]
            probe_idx = int(sub[int(np.argmax(stds))])
        else:
            probe_idx = min(1000, va_n - 1)
        probe_stg = int(va_m[probe_idx]["stage"])
        probe_sp = int(va_m[probe_idx]["spellIdx"])

        # Pre-sample a fixed fast validation subset (2,048 frames) for smooth real-time curve updates
        rng = np.random.default_rng(42)
        val_sub_idx = rng.choice(va_n, size=min(2048, va_n), replace=False)
        val_sub_x = torch.from_numpy(np.array(va_x[val_sub_idx], copy=True)).to(device)
        val_sub_y = torch.from_numpy(np.array(va_y[val_sub_idx], copy=True)).to(device).float() / 255.0
        val_sub_c = torch.from_numpy(va_m["isCrisis"][val_sub_idx].astype(np.uint8)).to(device)

        scale = torch.tensor(
            [1/255, 1/255, 1/255, 1/255, 1/127.5, 1/127.5,
             1/255, 1/255, 1/255, 1/127.5, 1/127.5, 1/255],
            dtype=torch.float32, device=device
        ).view(1, C_IN, 1, 1)
        bias = torch.tensor(
            [0, 0, 0, 0, -1, -1, 0, 0, 0, -1, -1, 0],
            dtype=torch.float32, device=device
        ).view(1, C_IN, 1, 1)
        play_mask = torch.zeros((1, 1, GRID_H, GRID_W), dtype=torch.float32, device=device)
        play_mask[:, :, 1:27, 1:23] = 1.0
        mask_np = play_mask[0, 0].cpu().numpy() > 0.5

        probe_x_t = torch.from_numpy(np.array(va_x[probe_idx:probe_idx+1], copy=True)).to(device)
        probe_x_f = probe_x_t.float() * scale + bias
        probe_in_img = np.clip(0.65 * (va_x[probe_idx, 0] / 255.0) + 0.55 * (va_x[probe_idx, 3] / 255.0), 0.0, 1.0)
        probe_gt_img = va_y[probe_idx, 2].astype(np.float32) / 255.0

        class ConvBNReLU(nn.Module):
            def __init__(self, ci, co, k, pad=0, groups=1):
                super().__init__()
                self.conv = nn.Conv2d(ci, co, k, padding=pad, groups=groups, bias=True)
                self.bn = nn.BatchNorm2d(co)
            def forward(self, x):
                return F.relu(self.bn(self.conv(x)), inplace=True)

        class MobileUNetV1(nn.Module):
            def __init__(self, c0=16, c1=32, c2=48, d1=24, d0=16):
                super().__init__()
                self.enc0_pw = ConvBNReLU(C_IN, c0, 1)
                self.enc0_dw = ConvBNReLU(c0, c0, 3, pad=1, groups=c0)
                self.enc1_pw1 = ConvBNReLU(c0, c1, 1)
                self.enc1_dw = ConvBNReLU(c1, c1, 3, pad=1, groups=c1)
                self.enc1_pw2 = ConvBNReLU(c1, c1, 1)
                self.enc2_pw1 = ConvBNReLU(c1, c2, 1)
                self.enc2_dw1 = ConvBNReLU(c2, c2, 3, pad=1, groups=c2)
                self.enc2_pw2 = ConvBNReLU(c2, c2, 1)
                self.enc2_dw2 = ConvBNReLU(c2, c2, 3, pad=1, groups=c2)
                self.enc2_pw3 = ConvBNReLU(c2, c2, 1)
                self.se_fc1 = nn.Linear(c2, 24)
                self.se_fc2 = nn.Linear(24, c2)
                self.dec1_pw = ConvBNReLU(c2 + c1, d1, 1)
                self.dec1_dw = ConvBNReLU(d1, d1, 3, pad=1, groups=d1)
                self.dec0_pw = ConvBNReLU(d1 + c0, d0, 1)
                self.dec0_dw = ConvBNReLU(d0, d0, 3, pad=1, groups=d0)
                self.head = nn.Conv2d(d0, C_OUT, 1, bias=True)
            def forward(self, x):
                s0 = self.enc0_dw(self.enc0_pw(x))
                p1 = F.avg_pool2d(s0, 2)
                s1 = self.enc1_pw2(self.enc1_dw(self.enc1_pw1(p1)))
                p2 = F.avg_pool2d(s1, 2)
                b = self.enc2_pw3(self.enc2_dw2(self.enc2_pw2(self.enc2_dw1(self.enc2_pw1(p2)))))
                g = torch.sigmoid(self.se_fc2(F.relu(self.se_fc1(b.mean(dim=(2, 3))), inplace=True)))
                b = b * g.unsqueeze(-1).unsqueeze(-1)
                u1 = self.dec1_dw(self.dec1_pw(torch.cat([F.interpolate(b, scale_factor=2, mode="nearest"), s1], dim=1)))
                u0 = self.dec0_dw(self.dec0_pw(torch.cat([F.interpolate(u1, scale_factor=2, mode="nearest"), s0], dim=1)))
                return self.head(u0)

        def basin_loss(logits, y_true, is_c):
            y0, y1, y2 = y_true[:, 0:1], y_true[:, 1:2], y_true[:, 2:3]
            hw = torch.where(y2 < 0.60, 2.5, 1.0)
            sw = torch.where(is_c > 0, 1.8, 1.0).view(-1, 1, 1, 1)
            w = play_mask * hw * sw
            ws = w.sum().clamp_min(1.0)
            p = torch.sigmoid(logits)
            l0 = (F.smooth_l1_loss(p[:, 0:1], y0, beta=0.04, reduction="none") * w).sum() / ws
            l1 = (F.smooth_l1_loss(p[:, 1:2], y1, beta=0.04, reduction="none") * w).sum() / ws
            l2 = (F.smooth_l1_loss(p[:, 2:3], y2, beta=0.04, reduction="none") * w).sum() / ws
            b1 = (F.binary_cross_entropy_with_logits(logits[:, 1:2], y1, reduction="none") * w).sum() / ws
            b2 = (F.binary_cross_entropy_with_logits(logits[:, 2:3], y2, reduction="none") * w).sum() / ws
            return 1.5 * l0 + 3.0 * l1 + 3.5 * l2 + 0.6 * b1 + 0.8 * b2

        while not self.stop_event.is_set():
            self.reset_event.clear()
            model = MobileUNetV1().to(device)
            opt = torch.optim.AdamW(model.parameters(), lr=3e-3, weight_decay=1e-4)
            steps_per_ep = max(1, tr_n // self.batch_size)
            tot_steps = steps_per_ep * self.epochs
            sched = torch.optim.lr_scheduler.CosineAnnealingLR(opt, T_max=tot_steps, eta_min=1e-4)
            scaler = torch.amp.GradScaler("cuda", enabled=(device.type == "cuda"))

            tr_steps, tr_losses = [], []
            va_steps, va_losses, va_aucs, va_maes = [], [], [], []
            gpu_hist = []
            step = 0
            ema_loss = None
            t_last_ui = 0.0
            samples_since = 0
            t_rate0 = time.perf_counter()

            # Emit Step 0 initial random prediction so user sees the full transformation!
            with torch.no_grad():
                model.eval()
                pr0 = torch.sigmoid(model(probe_x_f))[0, 2].cpu().numpy()
                val_logits = model(val_sub_x.float() * scale + bias)
                vl0 = float(basin_loss(val_logits, val_sub_y, val_sub_c).item())
                vp0 = torch.sigmoid(val_logits[:, 2]).cpu().numpy()[:, mask_np].ravel()
                vt0 = val_sub_y[:, 2].cpu().numpy()[:, mask_np].ravel()
                mae0 = float(np.abs(vp0 - vt0).mean())
                auc0 = float(roc_auc_score((vt0 < 0.40).astype(np.int32), 1.0 - vp0))
                va_steps.append(0); va_losses.append(vl0); va_maes.append(mae0); va_aucs.append(auc0)
                self._emit({
                    "status": f"正在 {gpu_name} 上从零训练 ValNet v2（演示样本: Stage {probe_stg} sp{probe_sp}）...",
                    "tr_steps": [0], "tr_losses": [vl0],
                    "va_steps": list(va_steps), "va_losses": list(va_losses),
                    "va_aucs": list(va_aucs), "va_maes": list(va_maes),
                    "in_img": probe_in_img, "gt_img": probe_gt_img, "pr_img": pr0,
                    "gpu": query_nvidia_smi(), "gpu_hist": gpu_hist,
                    "epoch": 0, "epochs": self.epochs, "pct": 0.0,
                    "sps": 0.0, "step": 0, "probe_lbl": f"S{probe_stg}:sp{probe_sp}"
                })

            for ep in range(1, self.epochs + 1):
                if self.stop_event.is_set() or self.reset_event.is_set():
                    break
                perm = rng.permutation(tr_n)
                for b0 in range(0, tr_n - self.batch_size + 1, self.batch_size):
                    while self.pause_event.is_set() and not self.stop_event.is_set() and not self.reset_event.is_set():
                        time.sleep(0.1)
                    if self.stop_event.is_set() or self.reset_event.is_set():
                        break

                    idx = perm[b0:b0 + self.batch_size]
                    xb = torch.from_numpy(np.array(tr_x[idx], copy=True)).to(device, non_blocking=True)
                    yb = torch.from_numpy(np.array(tr_y[idx], copy=True)).to(device, non_blocking=True).float() / 255.0
                    cb = torch.from_numpy(tr_crisis[idx]).to(device, non_blocking=True)

                    xf = xb.float() * scale + bias
                    # Exact 50% horizontal mirror augmentation
                    if rng.random() < 0.5:
                        xf = torch.flip(xf, dims=[3])
                        xf[:, 4] = -xf[:, 4]
                        xf[:, 9] = -xf[:, 9]
                        yb = torch.flip(yb, dims=[3])

                    model.train()
                    opt.zero_grad(set_to_none=True)
                    with torch.amp.autocast("cuda", enabled=(device.type == "cuda")):
                        logits = model(xf)
                        loss = basin_loss(logits, yb, cb)
                    scaler.scale(loss).backward()
                    scaler.step(opt)
                    scaler.update()
                    sched.step()

                    lv = float(loss.item())
                    ema_loss = lv if ema_loss is None else (0.88 * ema_loss + 0.12 * lv)
                    step += 1
                    samples_since += self.batch_size

                    now = time.perf_counter()
                    if (step <= 25 and step % 4 == 0) or (now - t_last_ui >= 0.45):
                        t_last_ui = now
                        dt = max(1e-3, now - t_rate0)
                        sps = samples_since / dt
                        samples_since = 0
                        t_rate0 = now
                        tr_steps.append(step)
                        tr_losses.append(ema_loss)

                        with torch.no_grad():
                            model.eval()
                            pr_img = torch.sigmoid(model(probe_x_f))[0, 2].cpu().numpy()
                            # Fast validation eval every ~3 updates
                            if len(tr_steps) % 2 == 0 or step <= 20:
                                vl_logits = model(val_sub_x.float() * scale + bias)
                                vl = float(basin_loss(vl_logits, val_sub_y, val_sub_c).item())
                                vp = torch.sigmoid(vl_logits[:, 2]).cpu().numpy()[:, mask_np].ravel()
                                vt = val_sub_y[:, 2].cpu().numpy()[:, mask_np].ravel()
                                mae = float(np.abs(vp - vt).mean())
                                auc = float(roc_auc_score((vt < 0.40).astype(np.int32), 1.0 - vp))
                                va_steps.append(step); va_losses.append(vl)
                                va_maes.append(mae); va_aucs.append(auc)

                        ginfo = query_nvidia_smi()
                        if ginfo:
                            gpu_hist.append(ginfo["util"])
                            if len(gpu_hist) > 80:
                                gpu_hist = gpu_hist[-80:]

                        pct = min(100.0, 100.0 * step / tot_steps)
                        self._emit({
                            "status": f"GPU 实时训练中 | {gpu_name} | Epoch {ep}/{self.epochs} Step {step}/{tot_steps} | lr={sched.get_last_lr()[0]:.5f} | 吞吐 {sps:,.0f} 帧/秒",
                            "tr_steps": list(tr_steps), "tr_losses": list(tr_losses),
                            "va_steps": list(va_steps), "va_losses": list(va_losses),
                            "va_aucs": list(va_aucs), "va_maes": list(va_maes),
                            "in_img": probe_in_img, "gt_img": probe_gt_img, "pr_img": pr_img,
                            "gpu": ginfo, "gpu_hist": list(gpu_hist),
                            "epoch": ep, "epochs": self.epochs, "pct": pct,
                            "sps": sps, "step": step, "probe_lbl": f"S{probe_stg}:sp{probe_sp}"
                        })

            if self.reset_event.is_set():
                continue

            if not self.stop_event.is_set():
                self._emit({"status": f"演示训练已完成 ({self.epochs} Epochs)！点击右上角「重新从零演示」可随时重播。"})
                while not self.stop_event.is_set() and not self.reset_event.is_set():
                    time.sleep(0.2)

    def _poll_queue(self):
        if self.stop_event.is_set():
            return
        try:
            msg = self.msg_q.get_nowait()
        except queue.Empty:
            self.root.after(120, self._poll_queue)
            return

        if "error" in msg:
            self.lbl_status.config(text=msg["error"], fg="#FCA5A5")
            return
        if "status" in msg:
            self.lbl_status.config(text=msg["status"], fg="#34D399" if "已完成" in msg["status"] else "#93C5FD")
        if "pct" in msg:
            self.pbar["value"] = msg["pct"]
            self.lbl_prog.config(text=f"  {msg['pct']:5.1f}%  |  Epoch {msg['epoch']}/{msg['epochs']}  Step {msg['step']}")

        if "tr_steps" in msg:
            self.ln_tr_loss.set_data(msg["tr_steps"], msg["tr_losses"])
            self.ln_va_loss.set_data(msg["va_steps"], msg["va_losses"])
            self.ax_loss.relim(); self.ax_loss.autoscale_view()

            self.ln_auc.set_data(msg["va_steps"], msg["va_aucs"])
            self.ln_mae.set_data(msg["va_steps"], msg["va_maes"])
            self.ax_met.relim(); self.ax_met.autoscale_view(scaley=False)
            self.ax_met.set_ylim(0.0, 1.02)

            self.im_in.set_data(msg["in_img"])
            self.im_gt.set_data(msg["gt_img"])
            self.im_pr.set_data(msg["pr_img"])
            self.ax_pr.set_title(f"GPU 实时预测 (Step {msg['step']} · {msg['probe_lbl']})", color="#34D399", fontsize=9.5, fontweight="bold", pad=5)

            gh = msg.get("gpu_hist") or []
            if gh:
                xs = list(range(len(gh)))
                self.ln_gpu.set_data(xs, gh)
                if self.fill_gpu is not None:
                    try:
                        self.fill_gpu.remove()
                    except Exception:
                        pass
                self.fill_gpu = self.ax_gpu.fill_between(xs, 0, gh, color="#8B5CF6", alpha=0.22)
                self.ax_gpu.set_xlim(0, max(10, len(gh)))

            g = msg.get("gpu")
            if g:
                cur_auc = msg["va_aucs"][-1] if msg["va_aucs"] else 0.0
                cur_mae = msg["va_maes"][-1] if msg["va_maes"] else 0.0
                hud = (
                    f"GPU  : {g['name']}\n"
                    f"负载 : {g['util']:5.1f}%   温度: {g['temp']:.0f} °C\n"
                    f"显存 : {g['mem_used']:.0f} / {g['mem_tot']:.0f} MiB\n"
                    f"吞吐 : {msg['sps']:,.0f} 帧/秒  (AMP FP16)\n"
                    f"精度 : AUC_trap={cur_auc:.4f}  MAE={cur_mae:.4f}"
                )
                self.txt_gpu_hud.set_text(hud)

            self.canvas.draw_idle()

        self.root.after(120, self._poll_queue)


def main():
    ap = argparse.ArgumentParser(description="Live GPU Training Visualizer for ValNet v2 (read-only demo).")
    ap.add_argument("epochs", nargs="?", type=int, default=8, help="Number of epochs to run.")
    ap.add_argument("--batch", type=int, default=256, help="Mini-batch size.")
    ap.add_argument("--train-prefix", default=DEFAULT_TRAIN_PREFIX, help="Training dataset prefix.")
    ap.add_argument("--val-prefix", default=DEFAULT_VAL_PREFIX, help="Validation dataset prefix.")
    args = ap.parse_args()
    root = tk.Tk()
    LiveGpuTrainApp(root, epochs=args.epochs, batch_size=args.batch,
                    train_prefix=args.train_prefix, val_prefix=args.val_prefix)
    root.mainloop()


if __name__ == "__main__":
    main()
