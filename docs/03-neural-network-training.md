# 03 · 神经网络设计与训练原理（ValNet v2 Basin-Net）

本文完整阐述本项目中神经网络模块的设计动机、输入张量、**前向生存盆地（Forward Viability Basin）自监督标注原理**、网络结构、损失函数与训练技巧、Conv+BN 融合部署，以及泛化验证与纯 NN 负基准对照。

---

## 1. 为什么不用纯端到端神经网络直接玩游戏？

在动手设计 `ValNet` 前，我们先构建了一个容量更大的纯 NN 行为克隆负基准 **`BCNetV1`**（`22,793` 参数，比 `ValNet v2` 多 **44%**；见 [BCNet.cs](../src/bot/BCNet.cs) 与 [train_bc_policy.py](../src/training/train_bc_policy.py)）。

| 模型 | 参数量 | 离线验证指标 | `31001–31020` 实战 LNNNN | 平均存活 |
| :--- | ---: | :--- | :---: | :--- |
| **`BCNetV1`**（纯 NN 直接输出 9 方向） | 22,793 | Top-1 `45.27%` / Top-3 `75.26%` | **0/20 (0.0%)** | `5,379 帧`（≈90s，全死于 S1） |
| **`ValNet v2`**（值函数 + `PlannerV3` 护盾） | 15,859 | `AUC_trap = 0.9308` / `MAE = 0.0982` | **14/20 (70.0%)**（加 RG 后 **18/20**） | **20/20 0 死 1CC** |

![纯 NN 训练曲线](figures/bc_training_curves.png)

**本质原因**：弹幕避障是**极度零容错的长时序控制**。纯策略网络只要单步出现 `1%` 的方向误差（例如选错 1 帧撞上 `0.825 px` 判定箱），就会立刻触发 **复合误差（Compounding Error）** 与 **协变量偏移（Covariate Shift）**，在约 90 秒内必然阵亡。  
因此，正确范式是：**让符号规划器（`PlannerV3`）守住零碰撞硬底线，让神经网络退居“远期空间价值函数（Value Map）”角色，回答“哪个区域未来 1～1.5 秒更宽敞、更不易陷入死局”。**

---

## 2. 通用 12 通道时空输入张量（`ValNetFeatures.cs`）

为了确保**训练与线上推理零分布偏移（Zero Train-Serving Skew）**，在线推理与离线标注**逐字节共享同一份代码** [ValNetFeatures.cs](../src/bot/ValNetFeatures.cs)。

整张 `384 × 448` 版面被离散为 **`24 × 28` 网格（每格 `16 px`）**，输出 `[12, 28, 24]` 张量（共 `8,064` 个浮点数）：

| 通道 | 含义 | 值域 / 变换 | 反量化公式（PyTorch） |
| :---: | :--- | :--- | :--- |
| `0` | 当前时刻 `k = 0` 子弹占据密度 | 双线性 soft splat，饱和压缩 $v / (v + 2)$ | `u8 / 255` |
| `1` | 预测时刻 `k = +16` 子弹占据密度 | 同上（曲线弹走 `Curve2`，其余线性） | `u8 / 255` |
| `2` | 预测时刻 `k = +32` 子弹占据密度 | 同上 | `u8 / 255` |
| `3` | 预测时刻 `k = +56` 子弹占据密度 | 同上 | `u8 / 255` |
| `4` | `k = 0` 局部加权平均子弹速度 `vx / 5.0` | 分母 `wVel + 0.5` 防噪，截断 `[-1, 1]` | `u8 / 127.5 - 1` |
| `5` | `k = 0` 局部加权平均子弹速度 `vy / 5.0` | 同上 | `u8 / 127.5 - 1` |
| `6` | `k = 0` 敌机 / Boss / 残影占据场 | 截断 `[0, 1]`（软预警 0.5，致死 1.0） | `u8 / 255` |
| `7` | 预测时刻 `k = +26` 敌机 / Boss 占据场 | 基于 `EnmSimPath` | `u8 / 255` |
| `8` | 激光占据场（`k = 0, 8, 16, 24` 叠加） | OBB 光栅化，权重 `0.35`/快照，截断 `[0, 1]` | `u8 / 255` |
| `9` | 静态归一化坐标 `X` | `(cx - 192) / 192 ∈ [-1, 1]` | `u8 / 127.5 - 1` |
| `10` | 静态归一化坐标 `Y` | `(cy - 224) / 224 ∈ [-1, 1]` | `u8 / 127.5 - 1` |
| `11` | 静态归一化最近边界距离 | `minDistToWall / 184 ∈ [0, 1]` | `u8 / 255` |

> **严格零特化原则**：12 个通道中**不含关卡号、不含符卡 ID、不含帧计数器、不含残机/分数**，模型完全基于纯物理密度、速度场与几何边界做判断，理论上可直接跨作迁移至其他 STG。

---

## 3. 核心突破：从“后向二值可达性”到“前向生存盆地体积”

在第一版 `ValNet v1` 中，标注目标使用的是**后向二值存活标记**（从 `t+86` 倒推回 `t+26`，只要该格在未来还剩 **1 个像素** 活路就打 `S = 1.0`）。这导致一个致命缺陷：一个只剩 15 个细格的濒死角落口袋也会拿到满分的误导信号，诱发贴边滞留。

![v1 vs v2 盆地机理对比](figures/basin_probe.png)

在 **`ValNet v2 Basin-Net`**（[HindsightLabelerBasin.cs](../src/training/HindsightLabelerBasin.cs)）中，我们将标签重构为**真实未来帧上的前向连通生存盆地体积（Forward Viability Basin Volume）**：

- 录制 28 局训练种子的完整轨迹（`TREC v1`，`RecBin.cs`）；
- 在 `48×56`（`8 px/格`）高精 64 位位板上，从决策终点 **`t+26`** 的**每一个** `16×16` 粗格出发，沿**真实发生**的未来帧前向传播 45 个双帧步（`t+26 → t+116`，共 90 帧），同时预计算 `BackwardAliveMask(t+116 → t+86)` 以剔除“到 `t+86` 虽活着但很快死胡同化”的无效格点；
- 输出 3 个连续几何半径监督通道：
  1. **通道 0 `V_basin36`**：$\min\!\left(1,\ \sqrt{\mathrm{bits}_{36} / 700}\right)$（短中期 `+36f` 生存盆地半径）
  2. **通道 1 `V_basin60`**：$\min\!\left(1,\ \sqrt{\mathrm{PopCount}(R_{30} \cap \mathrm{BackAlive}_{86\to116}) / 1350}\right)$（中期 `+60f` 非死胡同有效盆地）
  3. **通道 2 `V_bottleneck90`**：$\min\!\left(V_{\text{basin36}},\ V_{\text{basin60}},\ \min\!\left(1,\ \sqrt{\mathrm{bits}_{90} / 1600}\right)\right)$（全程 `90f` 瓶颈半径——同时捕获瞬时挤压与远期墙角坍缩）

这套离线多线程标注器在 CPU 上仅耗时 **167 秒** 即可为 **126,000 帧生成 8,470 万个（`126,000 × 672`）精确空间格点监督目标**。

---

## 4. 网络架构：`MobileUNetV1`（15,859 参数 / 58.5 KB）

为了让网络在纯 CPU 上单帧推理控制在 `~1.2 ms` 以内，[train_valnet.py](../src/training/train_valnet.py) 设计了超轻量化 3 尺度深度可分离 U-Net（`(c0, c1, c2, d1, d0) = (16, 32, 48, 24, 16)`）：

```text
Input [12, 28, 24]
 ├─ Encoder 0 (28×24): PW(12→16) → DW(3×3) ──────────────────────┐ (skip s0)
 │   └─ AvgPool2d(2)                                              │
 ├─ Encoder 1 (14×12): PW(16→32) → DW(3×3) → PW(32→32) ─────┐    │ (skip s1)
 │   └─ AvgPool2d(2)                                         │    │
 ├─ Bottleneck (7×6):  PW(32→48) → DW → PW → DW → PW        │    │
 │   └─ Squeeze-and-Excitation: GAP → FC(48→24) → ReLU → FC(24→48) → σ (100% 全版面感受野)
 ├─ Upsample(2) + Concat(s1) → Decoder 1 (14×12): PW(80→24) → DW(3×3)
 ├─ Upsample(2) + Concat(s0) → Decoder 0 (28×24): PW(40→16) → DW(3×3)
 └─ Head Conv1×1(16→3) → Logits [3, 28, 24]  (推理时接 Sigmoid)
```

- **深度可分离卷积（PW+DW）** 大幅削减乘加计算量（仅 ~1.7M MACs）；
- **全局 SE 注意力瓶颈** 使 `7×6` 瓶颈层具备 100% 全版面感受野，能够感知“左侧被堵死 → 右侧大开”的全局拓扑约束；
- **跳跃连接** 同时保留 `16 px` 精细弹幕缝隙定位能力。

---

## 5. 训练策略、数据增强与损失函数

### 5.1 严格无泄露数据划分与危机重采样
- **训练集（28 局，`40005–40032`）**：24 局常规 LNNNN 轨迹 + **4 局 `--nobomb` 深度危机轨迹**（专门暴露极限逼死边界态），采样总计 **126,000 帧（8,470 万格点目标）**。
- **验证集（4 局，`40001–40004`）**：独立于训练种子，用于选优早停与超参验证。
- **测试集（完全封存，零接触）**：`31001–31020`（20 局匹配消融）与 `32001–32020`（20 局终极盲测）。

### 5.2 GPU 向量化左右镜像对称增强
STG 版面物理具有严格的左右对称性。训练时对每个 Batch 中 `50%` 的样本在线执行水平翻转（`torch.flip(..., dims=[3])`），并同步取反两个有向通道：
- `ch4`（子弹水平速度 `vx`）取反；
- `ch9`（归一化水平坐标 `normX`）取反；
- 监督标签 `Y` 同步水平翻转。

这免费将有效几何样本量翻倍，且显著消除左右偏好。

### 5.3 双重难例加权复合损失
在有效活动区掩码 `play_mask`（行 `1..26`、列 `1..22`）内构造空间与样本双重权重：

$$w = \text{play\_mask} \cdot \underbrace{\begin{cases}2.5 & y_2 < 0.60\\1.0 & \text{otherwise}\end{cases}}_{\text{濒死/萎缩格点加权}} \cdot \underbrace{\begin{cases}1.8 & \text{isCrisis} = 1\\1.0 & \text{otherwise}\end{cases}}_{\text{危机帧加权}}$$

令 $p = \sigma(\text{logits})$，最终损失结合了 Smooth-L1（$\beta = 0.04$，稳定回归盆地半径）与 BCE-with-logits（锐化陷阱边界梯度）：

$$\mathcal{L} = 1.5\,\text{SL1}(p_0, y_0) + 3.0\,\text{SL1}(p_1, y_1) + 3.5\,\text{SL1}(p_2, y_2) + 0.6\,\text{BCE}(z_1, y_1) + 0.8\,\text{BCE}(z_2, y_2)$$

### 5.4 优化器与收敛现象
- **优化器**：`AdamW`（`lr = 2.5e-3`，`weight_decay = 1e-4`）+ `CosineAnnealingLR` + CUDA AMP `FP16` 混合精度。
- **训练规模**：`24` epochs × `batch 384`，每 epoch ~10.7 s，共 260.8 s（GPU 工程细节与逐 epoch 原始日志见 [05 · GPU 训练指南](05-gpu-training-guide.md)）。
- **训练结果**（RTX 3050 Laptop 4GB）：**`valLoss = 1.5172 < trLoss = 1.5364`**（验证误差低于训练误差，因验证集无增强且危机占比略低，充分说明零过拟合），**`AUC_trap = 0.9308`**、**`MAE = 0.0982`**。

![ValNet v2 训练曲线](figures/valnet_v2_training_curves.png)

![ValNet v2 热力图对比](figures/valnet_v2_heatmaps.png)

---

## 6. Conv+BN 融合导出与零分配 C# 推理

为了在无 Python/ONNX 运行时的轻量 C# 进程里实现极速推理，[train_valnet.py](../src/training/train_valnet.py) 在训练结束后执行 **Conv2D + BatchNorm2d 权重算子融合**：

$$W_{\text{fused}} = W \cdot \frac{\gamma}{\sqrt{\sigma^2 + \epsilon}}, \qquad b_{\text{fused}} = (b - \mu) \cdot \frac{\gamma}{\sqrt{\sigma^2 + \epsilon}} + \beta$$

导出为极简自定义二进制格式 **`VNET v1`**（`59,892 B ≈ 58.5 KB`，文件头 `b"VNET"` + 9 个 `int32` 维度 + 连续 `float32` 融合权重）。

在 [ValNet.cs](../src/bot/ValNet.cs) 中：
- 启动时一次性分配全部中间特征缓冲，**热路径零 GC 堆分配**；
- 每 `valNetStride = 2` 帧执行一次完整前向推理（均摊 **`~0.60–0.65 ms/帧`**）；
- 对 `PlannerV3` 中的任意候选终点 `(x, y)`，以 `O(1)` 双线性插值查询 `sFut = ch1` 与 `aFut = ch2` 并计算非线性陷阱惩罚（`trapRisk = 1 - sFut`）：
  $$\text{Score}_{\text{VN}}(x, y) = w_{\text{VN}} \cdot \Big(65\,a_{\text{fut}} - \big(75\,r + 150\,r^2\big)\Big)$$
- **数值一致性校验**：`Th07Bot.exe --valnettest` 对比 PyTorch 参考向量，实测 **`maxAbsDiff = 2.41e-6`**（远低于 `1e-4` 阈值）。

---

## 7. 泛化能力铁证：`Leave-Stage-6-Out` 与跨体制迁移

1. **留 6 面零样本测试（`ValNet_NoStg6`）**：在 `train_valnet.py` 中传入 `--exclude-stage 6`，完全剔除第 6 面数据（仅用 1–5 面 101,009 帧训练）。即使从未见过幽幽子第 6 面任何弹幕，它在未见第 6 面上的陷阱检测 AUC 仍达 **`ZS_AUC = 0.8175`**；关闭 `ReachGrid` 仅挂此模型在 `31001–31020` 上仍取得 **`13/20 (65.0%)` LNNNN**（超过纯物理 `H=60 ReachGrid` 的 `55%`），`S6:sp99` 雷数从 `11` 降至 `7 (-36.4%)`。

![留 6 面零样本泛化曲线](figures/nostg6_training_curves.png)

2. **跨体制零样本迁移（LNNNN → 标准 Lunatic）**：只用禁开火/禁低速数据训练得到的 `ValNet v2` 直接放到允许开火、低速与收道具的标准 Lunatic 模式（`30001–30012`）下，无需重训即可将 LNN 通过率从纯符号 `8/12 (66.7%)` 提升至 **`11/12 (91.7%)`**，急救次数骤降 **`84%`**（`37 → 6`）。
