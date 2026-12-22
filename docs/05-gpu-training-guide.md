# 05 · GPU 训练：环境、数据流水线、工程原理与真实日志

[03 号文档](03-neural-network-training.md) 讲**训练什么**（标签、网络、损失），本文讲**怎么在 GPU 上把它跑起来**：环境怎么装、数据怎么从游戏流到显卡、代码里每个 GPU 相关设计的原因，以及原始训练日志在哪里。

---

## 1. 原始训练环境

| 项 | 值 |
| :--- | :--- |
| GPU | NVIDIA GeForce RTX 3050 Laptop GPU，**4 GB** 显存（驱动 621.40） |
| Python / PyTorch | Python 3.11 + PyTorch `2.9.1+cu126`（CUDA 12.6 wheel） |
| CPU 侧 | 标注器 `HindsightLabelerBasin.exe`（C#，.NET Framework 4.x，64 位） |
| 依赖 | `numpy`、`scikit-learn`（AUC）、`matplotlib`（曲线/热力图） |

### 1.1 安装 CUDA 版 PyTorch（重要）

Windows 上直接 `pip install torch` 装到的**通常是 CPU 版**。这时训练脚本不会报错，但会静默跑在 CPU 上（日志第一行显示 `device=cpu`），速度慢几十倍。正确装法是：先从 PyTorch 官方 CUDA 源装 torch，再装其余依赖：

```powershell
python -m venv .venv
.venv\Scripts\activate
# 1) 先装 CUDA 版 torch（cu126 对应 CUDA 12.6；按你的驱动可换 cu121 / cu124 / cu128）
pip install torch --index-url https://download.pytorch.org/whl/cu126
# 2) 再装其余依赖
pip install -r src\training\requirements.txt
# 3) 自检：必须打印 True 和显卡名
python -c "import torch; print(torch.__version__, torch.cuda.is_available(), torch.cuda.get_device_name(0))"
```

> 驱动版本只要**不低于** wheel 对应的 CUDA 版本即可（`nvidia-smi` 右上角显示驱动支持的最高 CUDA 版本），不需要单独安装 CUDA Toolkit，wheel 自带运行时。

没有 NVIDIA 显卡也能跑：脚本会自动回退 CPU（AMP 与 GradScaler 会自动关闭），只是慢。

---

## 2. 端到端数据流

```mermaid
flowchart LR
    A["Th07Bot.exe 沙盒对局<br/>--rec 录制 TREC v1"] --> B["*.trec 原始轨迹<br/>每 2 帧一个快照"]
    B --> C["HindsightLabelerBasin.exe<br/>CPU 多线程 + 64 位位板"]
    C --> D["prefix_X.u8 输入 12×28×24<br/>prefix_Y.u8 标签 3×28×24<br/>prefix_M.bin 元数据"]
    D --> E["train_valnet.py<br/>uint8 整块读入内存"]
    E --> F["GPU：反量化 + 镜像增强<br/>AMP FP16 前向/反向"]
    F --> G["best .pt"]
    G --> H["Conv+BN 融合<br/>导出 VNET .bin + parity"]
    H --> I["C# ValNet.cs CPU 推理<br/>--valnettest 校验"]
```

为什么分成 **CPU 标注** 和 **GPU 训练** 两段：
- 标注是**位板洪泛（bit-parallel flood fill）**：大量 64 位 `AND/OR/SHIFT` 和 `PopCount`，分支多、并行粒度是“每帧 672 个起点”。这类活 CPU 多核 + 位运算就很快（126,000 帧仅 **167.1 s**），搬到 GPU 反而要重写且收益不大。
- 训练是**稠密卷积**，正是 GPU 擅长的。
- 两段之间只交换一种紧凑格式（`uint8` 张量），互不依赖语言和运行时。

### 2.1 数据集文件格式

| 文件 | 形状 / 类型 | 每样本字节 | 126k 帧总量 |
| :--- | :--- | ---: | ---: |
| `_X.u8` | `[N, 12, 28, 24]` `uint8` | 8,064 | 1.016 GB |
| `_Y.u8` | `[N, 3, 28, 24]` `uint8`（`y/255` 即 `[0,1]` 标签） | 2,016 | 254 MB |
| `_M.bin` | `[N]` 结构体（seed/stage/fs/px/py/spellIdx/bestDir/isCrisis/…，32 B） | 32 | 4.0 MB |
| `_info.txt` | 样本数、危机帧数、标签均值、耗时 | — | — |

`_M.bin` 的字段与 `train_valnet.py` 中的 `META_DTYPE` 一一对应；`bestDir` 是 `PlannerV3` 当帧实际选的方向，给 `BCNet` 当模仿学习标签；`isCrisis` 用于危机帧加权；`stage` 用于 `--exclude-stage` 留一关实验。

---

## 3. 训练代码中的 GPU 工程设计（逐条说明）

以下均对应 [train_valnet.py](../src/training/train_valnet.py) 与 [train_bc_policy.py](../src/training/train_bc_policy.py) 中的真实代码。

### 3.1 uint8 存储 + GPU 上反量化
- 输入和标签都以 `uint8` 存盘、读内存、走 PCIe，**体积是 float32 的 1/4**：每个 384 样本的 batch 只传 3.9 MB，不是 15.5 MB。
- 到了显卡上才用一次逐通道仿射变成浮点：`x = x_u8.float() * scale + bias`（`dequantize_x_batch`）。`scale/bias` 是 `[1,12,1,1]` 的常量张量，各通道的反量化公式见 [03 号文档第 2 节](03-neural-network-training.md)。
- 量化误差最大 `1/255 ≈ 0.004`（有符号通道为 `1/127.5`），远小于标签自身的噪声。C# 端在线推理用的是**同一份**特征代码 `ValNetFeatures.cs` 的浮点结果，`--valnettest` 校验 `maxAbsDiff=2.41e-6`，说明训练/部署之间没有偏差。

### 3.2 不用 `DataLoader`：整块进内存 + 向量化花式索引
- `MemDataset` 先用 `np.memmap` 打开文件；如果 `X+Y < 3.5 GB` 就整块复制进 RAM（126k 帧约 1.27 GB），否则保持 memmap 按需读盘。
- 每个 batch 只是一次 NumPy 花式索引 `train_ds.X[perm[s:s+B]]`，然后 `torch.from_numpy(...)`。
- 原因：Windows 上 `DataLoader(num_workers>0)` 走 `spawn`，每个 worker 都要重新 import torch、序列化数据集，启动慢且占内存；而这个数据集小到能全放进内存，单线程切片已经比 GPU 算得快，不需要多进程。

### 3.3 `non_blocking=True` 异步拷贝
`.to(device, non_blocking=True)` 让主机到显卡的拷贝尽量和上一步的 GPU 计算重叠。数据量本身很小（见 3.1），这一项只是锦上添花。

### 3.4 GPU 上做镜像增强
STG 版面左右对称，所以每个 batch 随机选 50% 样本，在**显卡上**做：
```python
xf = torch.flip(x[flip_mask], dims=[3])  # 宽度方向翻转
xf[:, 4] = -xf[:, 4]                     # 子弹水平速度 vx 取反
xf[:, 9] = -xf[:, 9]                     # 归一化横坐标 normX 取反
y[flip_mask] = torch.flip(y[flip_mask], dims=[3])
```
`BCNet` 额外把自机横坐标改成 `px → 384 - px`，并用 `FLIP_DIR` 把动作标签左右互换（L↔R、UL↔UR、DL↔DR）。整个增强不经过 CPU，也不需要预先生成翻转副本，有效样本量直接翻倍。

### 3.5 AMP 混合精度
```python
scaler = torch.amp.GradScaler("cuda", enabled=(device.type == "cuda"))
with torch.amp.autocast("cuda", enabled=(device.type == "cuda")):
    logits = model(x); loss = compute_loss(...)
scaler.scale(loss).backward(); scaler.step(opt); scaler.update()
```
- 卷积在 FP16 下跑，Ampere 架构（RTX 30 系）的 Tensor Core 能直接加速，激活显存也减半。
- `GradScaler` 做**动态损失缩放**：先把 loss 放大再反向，避免 FP16 梯度下溢成 0；如果出现 inf/nan 就跳过这一步并缩小倍率。
- `sigmoid`、`BCE-with-logits`、`smooth_l1` 这些对精度敏感的算子由 autocast 自动保留 FP32。
- 没有 CUDA 时两者都 `enabled=False`，同一份代码直接在 CPU 上跑。

### 3.6 为什么 4 GB 显存绰绰有余
模型只有 15,859 个参数（BCNet 22,793 个），优化器状态不到 1 MB；显存主要花在 batch 激活上，`[384, 16, 28, 24]` 量级的特征图在 FP16 下每层只有几 MB。所以 `--batch 384` 在 4 GB 卡上远远没到上限。我们没有专门测峰值显存，可以用 `torch.cuda.max_memory_allocated()` 或者 [GPU 训练监视器](../src/demo/live_gpu_train_viz.py) 里的 `nvidia-smi` 读数自己看。

### 3.7 优化器、调度、选优与可复现
- `AdamW(lr=2.5e-3, weight_decay=1e-4)` + `CosineAnnealingLR(T_max=epochs, eta_min=0.05·lr)`。
- 每个 epoch 结束在验证集上评估一次，**只在 `valLoss` 创新低时**保存 `.pt`（日志里标 `*BEST*`），训练结束后重新加载最优权重再导出。
- `torch.manual_seed(42)`、`np.random.seed(42)`、`default_rng(42)` 固定了打乱顺序和初始化。cuDNN 的卷积算法选择没有锁死，所以不同机器上数值会有极小差异，不影响结论。

### 3.8 导出：Conv+BN 融合与数值对齐文件
- `export_vnet_bin` / `export_bcnt_bin` 把每个 `Conv2d + BatchNorm2d` 折叠成一个带偏置的卷积（公式见 03 号文档第 6 节），写成 `VNET` / `BCNT` 小端 float32 二进制。C# 端不需要实现 BN，也不依赖任何推理运行时。
- 同时导出 `*_parity.bin`：4 个验证样本的**浮点输入 + PyTorch 输出**。`Th07Bot.exe --valnettest` / `--bctest` 读入后用 C# 重算并比较最大绝对误差，`scripts/verify.ps1` 会自动跑这一步。

---

## 4. 完整命令（与原始实验一致）

数据集生成见 [04 号文档步骤 2–3](04-sandbox-and-evaluation.md)。以下命令中的 epoch 数与原始日志一致：

```powershell
# ValNet v2 Basin-Net（冠军模型，24 epochs）
python src\training\train_valnet.py --mode basin `
    --train data\train_basin_s28 --val data\val_basin_s4 `
    --out-model models\valnet_v2_basin.bin --out-pt models\valnet_v2_basin.pt `
    --fig-dir figures\v2_basin --epochs 24 --batch 384

# Leave-Stage-6-Out 零样本对照（20 epochs）
python src\training\train_valnet.py --mode basin --exclude-stage 6 `
    --train data\train_basin_s28 --val data\val_basin_s4 `
    --out-model models\valnet_v2_nostg6.bin --out-pt models\valnet_v2_nostg6.pt `
    --fig-dir figures\v2_nostg6 --epochs 20 --batch 384

# ValNet v1（后向二值可达性，对照；需用旧版标注器生成的 v1 数据集，24 epochs）
python src\training\train_valnet.py --mode v1 `
    --train data\train_s28 --val data\val_s4 `
    --out-model models\valnet_v1.bin --out-pt models\valnet_v1.pt `
    --fig-dir figures\v1 --epochs 24 --batch 384

# BCNetV1 纯 NN 模仿学习负基准（复用 basin 数据集里的 bestDir 标签，20 epochs）
cd src\training
python train_bc_policy.py `
    --train ..\..\data\train_basin_s28 --val ..\..\data\val_basin_s4 `
    --out-model ..\..\models\bcnet_v1.bin --out-pt ..\..\models\bcnet_v1.pt `
    --fig-dir ..\..\figures\bc_baseline --epochs 20 --batch 384
cd ..\..

# 训练完立刻做 C#↔PyTorch 数值对齐
powershell -ExecutionPolicy Bypass -File scripts\build.ps1
powershell -ExecutionPolicy Bypass -File scripts\verify.ps1
```

> `train_bc_policy.py` 用 `from train_valnet import ...` 复用反量化和 `ConvBNReLU`，所以要在 `src\training` 目录下运行（或者把该目录加进 `PYTHONPATH`）。
>
> v1 数据集由早期的 `HindsightLabeler`（后向二值标签）生成。仓库只保留了 v2 的 `HindsightLabelerBasin.cs`，v1 只作为历史对照写在这里，复现主结论不需要它。

### 4.1 实时 GPU 训练可视化（演示用）
```powershell
python src\demo\live_gpu_train_viz.py 8 --batch 256 `
    --train-prefix data\train_basin_s28 --val-prefix data\val_basin_s4
```
它在 GPU 上**从零重训一个临时 ValNet v2**（不会覆盖 `models/` 里的冻结权重），实时画 loss / AUC / MAE 曲线、一帧 `S6:sp99` 验证样本的预测热力图逐步“长出来”的过程，以及 `nvidia-smi` 读到的显卡利用率、显存、温度和每秒训练帧数。也可以从 `DemoControlPanel.exe` 一键启动。

---

## 5. 真实训练结果与原始日志

全部原始 stdout 收录在 [`results/training_logs/`](../results/training_logs/)（只把绝对路径改成了仓库相对路径，其余未改动）：

| 日志 | 内容 | 设备 | 训练样本 | epochs | 每 epoch | 总耗时 | 最优验证指标 | C# 对齐 `maxAbsDiff` |
| :--- | :--- | :--- | ---: | ---: | ---: | ---: | :--- | ---: |
| [00_valnet_smoke_test_gpu.log](../results/training_logs/00_valnet_smoke_test_gpu.log) | 流水线冒烟测试 | cuda | 12,000 | — | — | 17.0 s | `valLoss=1.3101` | 2.98e-7 |
| [01_valnet_v1_backward_reach_gpu.log](../results/training_logs/01_valnet_v1_backward_reach_gpu.log) | ValNet v1（后向二值） | cuda | 140,000 | 24 | ~11.4 s | 277.4 s | `AUC_trap=0.9864` `MAE_A=0.0834` | 4.41e-6 |
| [02_basin_labeling_cpu_and_valnet_v2_gpu.log](../results/training_logs/02_basin_labeling_cpu_and_valnet_v2_gpu.log) | **CPU 标注 + ValNet v2 冠军** | CPU→cuda | 126,000 | 24 | ~10.7 s | 167.1 s 标注 + 260.8 s 训练 | `valLoss=1.5172 < trLoss=1.5364`，`AUC_trap=0.9308` `MAE_A=0.0982` | 2.41e-6 |
| [03_valnet_v2_nostg6_leave_stage6_out_gpu.log](../results/training_logs/03_valnet_v2_nostg6_leave_stage6_out_gpu.log) | 留第 6 面 | cuda | 101,009 | 20 | ~10.8 s | 229.7 s | 1–5 面 `AUC=0.9340`；未见第 6 面 `ZS_AUC=0.8175` | 4.35e-6 |
| [04_bcnet_v1_pure_nn_baseline_gpu.log](../results/training_logs/04_bcnet_v1_pure_nn_baseline_gpu.log) | BCNetV1 纯 NN 基线 | cuda | 126,000 | 20 | ~9.6 s | 195.7 s | `Top-1=45.27%` `Top-3=75.26%` | 2.38e-6 |

> 每 epoch 的时间包含一次完整的验证集评估。v1 与 v2 的 `AUC_trap` 不能直接比大小：两者的标签定义不同（v1 是后向二值标签，阳性判定更宽松），v2 的价值体现在实战对局结果上（见 README 消融阶梯）。

标注器的统计（样本数、危机帧数、标签均值、耗时）在 [`results/training_logs/dataset_*_info.txt`](../results/training_logs/)。生成训练轨迹的 28 局录制汇总在 [`results/data_collection/`](../results/data_collection/)。

**结论**：在一块 4 GB 笔记本显卡上，从标注到冠军模型导出全程约 **7 分钟**（167 s + 261 s）。真正的时间瓶颈在沙盒采集对局和评测，不在 GPU 训练。
