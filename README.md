# TH07 Neuro-Symbolic AI：双引擎神经-符号实时弹幕避障系统

面向《东方妖妖梦 ~ Perfect Cherry Blossom》（1.00b, **Lunatic**）的**零关卡脚本、零侵入、全程实时演算**双引擎神经-符号 AI。  
在最严苛的 **LNNNN（无死 + 无雷 + 无低速 + 无开火）** 极限规则下，跨 **44 局独立保留随机种子（881.4 万帧 ≈ 40.8 小时连续高强度通关）** 达成：

- **40 / 44 (90.9%) 完美 LNNNN**（验证集 4/4、匹配集 18/20、未开封盲测集 18/20）
- **44 / 44 (100.0%) 0 死 1CC**（第 1–5 面全部 44 局 **0 死 0 雷**，全程仅触发 4 颗主动预测雷且 `db1=0`）
- **CPU 单帧决策耗时 ~1.45 ms**（含读取内存 ~1.80 ms，仅占 60 Hz `16.67 ms` 帧预算的 **10.8%**）
- **零过拟合与通用泛化**：轻量化神经价值网络 `ValNet v2 Basin-Net` 仅 **15,859 参数（58.5 KB）**，**不含任何关卡号、符卡号或帧号**；留出第 6 面零样本测试（`Leave-Stage-6-Out`）仍达 **65.0% (13/20)**，零样本迁移至标准 Lunatic 达 **91.7% (11/12)**

> **为什么这个 AI 看起来有“灵性”？**  
> 短视的贪心/反应式 RL 只看几帧内哪儿离弹远，往往不断退向墙角被迫“极限神穿”；而本系统的**精确物理视野达 `H=26 + 60 = 86` 帧（≈ 1.43 s），叠加 `ValNet v2` 远期生存盆地前瞻可达 `t+116`（≈ 1.93 s）**，最大化的是未来可活动的安全盆地面积。面对连续扩散的环形大玉时，它会自发选择**穿进环中再与外层环同步外移**，为内层弹幕扩散争取时间——这完全源于几何与物理约束下的最优解趋同，**没有蒸馏人类录像，也没有对任何符卡或弹型写死走位规则**。

---

## 系统架构一览

![双引擎神经-符号架构总图](figures/fig3_system_architecture.png)

系统严格遵守 **“安全优先于评分”** 的三视界字典序架构：

1. **短程硬安全护盾 — `PlannerV3`（`H=26` 帧 ≈ 0.43 s）**：精确直线/命令曲线弹道（`Curve2`, `k<=112`）+ 二阶旋转激光（`Laser2`）+ 敌机残影（`EnmSimPath`）下的多阶段联合 `(方向 × 速度)` 束搜索与 RHEA 移位缓存，兜住零碰撞底线。
2. **中程物理盆地引擎 — `ReachGrid`（`H=60` 帧，覆盖 `k=27..86`）**：**零训练参数**的在线 `48×56`（8 px/格）64 位位板可达集引擎，用 30 步双帧扫掠和交替八边形膨胀精确计算在场弹幕留下的连通生存面积（`basin30/basin60/dead60`）。
3. **远期神经价值场 — `ValNet v2 Basin-Net`（`H=90` 帧，58.5 KB）**：`MobileUNetV1`（带全局 Squeeze-and-Excitation 注意力），接收 12 通道通用局部物理时空张量，一次性输出整张版面的前向生存盆地热力图，规划器以 `O(1)` 双线性插值查询任意终点价值。

---

## 核心实验结果

### 1. 匹配 20 局 7 档消融阶梯（`31001–31020`，每组约 400.6 万帧）

| 实验组 | 核心配置 | LNNNN 通过率 | 0 死 1CC | 总雷数 (`db1/db0`) | `S6:sp99` 雷数 | `ICS` 绝境次数 | `Rescue` 急救 (0急救局) |
| :--- | :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| 1. 纯 NN 模仿学习负基准 | `BCNet 22.8k`（去符号护盾） | **0/20 (0.0%)** | 0/20 *(全死于 S1)* | — | — | — | — |
| 2. 符号 + 手工势能场 | `H=26` + 密度势能 | **6/20 (30.0%)** | 18/20 | 28 (2/26) | 10 | — | 550 *(0/20)* |
| 3. 纯符号短程基线 | `PlannerV3 H=26` | **9/20 (45.0%)** | 20/20 | 19 (3/16) | 11 | 2,358 | 356 *(0/20)* |
| 4. 纯符号双视界 | `H=26 + H=60 ReachGrid` | **11/20 (55.0%)** | 19/20 | 13 (1/12) | 8 | 2,025 | 179 *(0/20)* |
| 5. 零样本留 6 面泛化 | 仅 1–5 面训 `ValNet_NoStg6` | **13/20 (65.0%)** | **20/20** | 9 (0/9) | 7 | 1,390 | 178 *(1/20)* |
| 6. Phase A 神经-符号 | `H=26 + ValNet v2` | **14/20 (70.0%)** | **20/20** | 8 (2/6) | 3 | 838 | 226 *(3/20)* |
| 7. **Phase B 双引擎完全体** | **`H=26 + H=60 RG + ValNet v2`** | **18/20 (90.0%)** | **20/20** | **2 (0/2, -89.5%)** | **2** | **573 (-75.7%)** | **42 *(11/20, -88.2%)*** |

> **超加性协同效应**：单独加 `ReachGrid` 提升 `+10 pp`（45%→55%），单独加 `ValNet v2` 提升 `+25 pp`（45%→70%），二者融合却跃升 **`+45 pp`（45%→90%）**，总雷数骤降 **89.5%**。

![7档消融阶梯](figures/fig1_ablation_ladder.png)

### 2. 未开封 20 局终极盲测（`32001–32020`，参数定型后一次性开封）

| 实验组 | LNNNN 通过率 | 0 死 1CC | 总雷数 (`db1/db0`) | `ICS` 绝境次数 | `Rescue` 急救 (0急救局) |
| :--- | :---: | :---: | :---: | :---: | :---: |
| 纯符号 `H=26` 基线 | 8/20 (40.0%) | 18/20 | 25 (2/23) | 2,496 | 364 *(0/20)* |
| Phase A (`ValNet v2`) | 16/20 (80.0%) | 20/20 | 4 (0/4) | 742 | 124 *(5/20)* |
| **Phase B 双引擎** | **18/20 (90.0%, +50 pp)** | **20/20** | **2 (0/2, -92.0%)** | **627 (-74.9%)** | **40 *(14/20, -89.0%)*** |

![匹配与盲测对比](figures/fig2_matched_vs_blind.png)

### 3. 跨体制迁移与真机 60fps 验证

- **标准 Lunatic 12 局零样本迁移**（`30001–30012`，允许低速/开火/收点）：仅在 LNNNN 下训练的 `ValNet v2` 双引擎直接迁移至标准模式达成 **11/12 (91.7%) LNN、12/12 满残 8 命 0 死、总雷数 `5→1 (-80%)`、急救次数 `37→6 (-84%)`**。
- **真机 60fps 零侵入验收**（原版纯净 `th07.exe`，日志节选见 [`results/live_60fps/`](results/live_60fps/)）：
  - **Phase B 双引擎 LNNNN**：`200,579 帧`（55.7 分钟）、**0 死 0 雷、低速 0.0%、不开火**，单帧决策均值 `1.60 ms`；
  - 标准 Lunatic LNN：`129,891 帧`、0 死 0 雷、满残 8 命、86,265,861 分、0 丢帧。

---

## 仓库目录结构

```text
th07-neurosymbolic-ai/
├── README.md                              # 项目总览与快速开始
├── LICENSE                                # MIT 开源协议
├── configs/
│   ├── lunatic.cfg                        # 窗口化静音配置文件 (56 B)
│   └── lunatic_audio.cfg                  # 窗口化含 BGM/SE 配置文件 (56 B)
├── docs/
│   ├── 01-system-architecture.md          # 双引擎三视界架构、2 帧延迟与性能预算详解
│   ├── 02-physics-and-symbolic-planner.md # 精确物理建模、Curve2、Laser2、PlannerV3 与 ReachGrid
│   ├── 03-neural-network-training.md      # 神经网络完整原理：特征张量、前向盆地标注、MobileUNetV1 与部署
│   ├── 04-sandbox-and-evaluation.md       # 锁帧沙盒原理、无泄露评测协议、3 次物理校准与复现指南
│   └── 05-gpu-training-guide.md           # GPU 训练：CUDA 环境、数据流水线、AMP/uint8/镜像增强工程原理与原始日志
├── figures/                               # 8 张高清实验主图与训练曲线
├── models/                                # 轻量化融合权重与 PyTorch↔C# 数值对齐向量 (~620 KB)
├── results/                               # 评测汇总、GPU 训练原始日志、真机 60fps 日志节选、校准过程（见 results/README.md）
├── scripts/
│   ├── build.ps1                          # 一键编译全部 C# 组件（可选 -BuildSandbox 编译 x86 沙盒 DLL）
│   ├── verify.ps1                         # 自动化校验：36/36 单测、NN 数值对齐、PS1/PY 语法检查
│   └── run_parallel_eval.ps1              # 多核 P-Core 并发锁种子沙盒评测脚本
└── src/
    ├── bot/                               # 模块化 C# 双引擎核心（15 个精简源文件，无历史废代码）
    │   ├── BotTypes.cs                    # TH07 1.00b 内存布局、结构体与全局配置
    │   ├── Th07Memory.cs                  # 零侵入内存读取与 EnmSimPath 敌机轨迹仿真
    │   ├── InputDriver.cs                 # 按键/邮箱输入驱动与 2 帧命令延迟历史环
    │   ├── GoalAndMovement.cs             # 道具估值、POC 目标、净空与 LexStep 运动学
    │   ├── Program.cs                     # 精简 CLI 与主帧循环
    │   ├── Curve2.cs / Laser2.cs          # 命令曲线弹与二阶旋转激光精确预测
    │   ├── PlannerV3.cs                   # H=26 多阶段束搜索、RHEA、ICS 与 CBF 屏障
    │   ├── ReachGrid.cs                   # H=60 零参数 64 位物理盆地位板引擎
    │   ├── ValNetFeatures.cs / ValNet.cs  # 12 通道通用特征与零分配 CPU 神经推理
    │   ├── BCNet.cs                       # 纯 NN 模仿学习负基准（0/20 对照）
    │   ├── RecBin.cs                      # TREC v1 二进制轨迹录制器
    │   ├── SandboxClient.cs               # 64 位 C# 共享内存锁步客户端
    │   └── PhysicsTest.cs                 # 36 项离线物理/几何/位板/特征单元测试
    ├── sandbox/                           # 32 位 x86 锁步超帧率沙盒（Th07Shm.h / .cpp / SbxInject / FastBoot）
    ├── training/                          # 数据标注（HindsightLabelerBasin.cs）、PyTorch 训练与绘图脚本
    └── demo/                              # 图形化演示控制台、实时 AI 热力图查看器与 GPU 训练监视器
```

---

## 快速开始

### 环境要求
- Windows 10/11（64 位）
- .NET Framework 4.x（自带 64 位 `csc.exe`，无需额外安装 SDK）
- *(可选，仅沙盒快进需要)* Visual Studio 2022 C++ Build Tools（x86）
- *(可选，仅训练/绘图需要)* Python 3.10+、**CUDA 版 PyTorch**（`pip install torch --index-url https://download.pytorch.org/whl/cu126`）及 `src/training/requirements.txt`，详见 [docs/05](docs/05-gpu-training-guide.md)
- **自备**原版纯净《东方妖妖梦 1.00b》`th07.exe`（`MD5 = 0126AFCE1E805370D36C3482445E98DA`）

### 1. 一键编译与离线自检（无需游戏本体）

```powershell
# 编译 C# 全部模块（加 -BuildSandbox 可同时用 MSVC 编译 x86 沙盒 DLL）
powershell -ExecutionPolicy Bypass -File scripts\build.ps1 -BuildSandbox

# 运行 36 项物理单测 + ValNet/BCNet C#↔PyTorch 数值对齐 + 脚本语法检查
powershell -ExecutionPolicy Bypass -File scripts\verify.ps1
```

### 2. 启动真机 60fps 零侵入 LNNNN

```powershell
$env:TH07_EXE = "你的\th07.exe\路径"
powershell -ExecutionPolicy Bypass -File src\demo\scripts\demo_60fps_live.ps1
```

### 3. 启动图形化演示控制台

直接运行编译生成的 `bin\DemoControlPanel.exe`，在底部选择原版 `th07.exe` 路径即可一键体验：
- Phase B 零侵入 60fps LNNNN 实机演示
- 4 窗口 P-Core 并发沙盒渲染
- 高潮关卡/符卡极速快进 → 热切换回原版 60fps 原声观赏
- 实时 AI 生存盆地热力图副窗（`AIBrainViewer.exe`）与 8 张论文图表画廊
- GPU 实时训练可视化监视器（需先按 [复现指南](docs/04-sandbox-and-evaluation.md) 生成数据集）

### 4. 多核锁种子沙盒评测

```powershell
powershell -ExecutionPolicy Bypass -File scripts\run_parallel_eval.ps1 `
    -GameExe "你的\th07.exe\路径" -Tag test_phaseB -Seeds 31001,31002,31004,31005 -Workers 4
```

---

## 技术原理文档导航

| 文档 | 内容摘要 |
| :--- | :--- |
| [01 · 系统总体架构](docs/01-system-architecture.md) | 零侵入真机与锁步沙盒双模式、TH07 2 帧输入延迟模型、三视界超加性协同、CPU 帧预算拆分 |
| [02 · 物理建模与符号规划](docs/02-physics-and-symbolic-planner.md) | 精确碰撞箱、`Curve2` / `Laser2` / `EnmSimPath`、`PlannerV3` 束搜索与 `ReachGrid` 64 位位板零隧穿证明 |
| [03 · 神经网络设计与训练原理](docs/03-neural-network-training.md) | 12 通道通用张量、**前向生存盆地标注**、`MobileUNetV1`、复合加权损失、镜像增强、Conv+BN 融合部署与泛化证据 |
| [04 · 评测沙盒、校准与复现](docs/04-sandbox-and-evaluation.md) | 锁步沙盒实现、严格无泄露种子划分、Phase B 三次关键物理校准复盘及从零复现命令 |
| [05 · GPU 训练指南](docs/05-gpu-training-guide.md) | CUDA 版 PyTorch 安装、CPU 标注→GPU 训练数据流、uint8 反量化/AMP/GPU 镜像增强等工程设计、全部训练命令与逐 epoch 原始日志 |
| [实验原始材料索引](results/README.md) | 评测汇总表、GPU 训练日志、真机 60fps 日志节选、校准与数据采集过程 |

---

## 版权与声明

本仓库仅包含项目自研算法源码、训练脚本、轻量级模型权重与实验统计材料，**不包含**《东方妖妖梦》原版可执行文件（`th07.exe`）及任何游戏版权资源。真机运行时对游戏本体严格保持只读零侵入（`MD5 = 0126AFCE1E805370D36C3482445E98DA`）。本项目代码基于 [MIT License](LICENSE) 开源。
