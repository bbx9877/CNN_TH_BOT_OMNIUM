# 04 · 锁步沙盒、评测协议、物理校准与复现指南

本文记录大规模离线评测沙盒原理、无泄露随机种子划分、Phase B 的 3 次关键物理校准过程，以及从零复现数据采集、训练与评测的完整命令。

---

## 1. 锁步超帧率沙盒（`src/sandbox/`）

在真机 60fps 下打完一局 LNNNN 约需 **55.6 分钟**，靠人眼或 60fps 跑 400 局消融实验需要超过两周。因此本项目构建了 **1:1 逻辑锁步超帧率沙盒**：

- **`Th07Shm.h`**：定义字节级对齐（`pack(4)`）的共享内存结构体 `Th07SandboxShm`，包含帧快照、子弹、曲线弹命令参数、敌机及其残影历史、旋转激光、道具及输入掩码。
- **`Th07Sandbox.cpp`（32 位 x86 DLL）**：在进程内存中（绝不改写磁盘上的 `th07.exe`）接管输入邮箱与帧呈现循环：
  - 按 `sbxPresentEvery` 跳帧渲染（`0` = 无头纯算极限速，`8` = 演示用丝滑 4 窗渲染）；
  - 可选静音（`skipSound = 1`），并在 `demo_climax_jump.ps1` 中支持 **到达目标关卡/符卡后原子热卸载（`DetachSandboxToNative60`）**，无缝恢复原版 60fps 与 BGM/SE；
  - 每次游戏帧计算完后与 64 位 `Th07Bot.exe` 通过 `req/ack` 事件严格 1:1 同步，**绝不漏帧、绝不撕裂**。
- **`FastBoot.cs`**：确定性菜单自动起局器，通过真实读取 `MainMenu.menuState` 状态机启动至 Lunatic 第 1 面。
- **P-Core 绑核**：`DemoNative.GetPCoreMasks()` 自动识别大小核拓扑，将每个沙盒实例（游戏 + Bot 成对）绑定至独立性能核并关闭 Windows EcoQoS 节能限频。

---

## 2. 严格无泄露随机种子协议

累计完成逾 **3,700 万帧** 离线实测，严格遵循训练/验证/测试三分离：

| 种子区间 | 局数 (`N`) | 用途 | 是否参与训练 |
| :--- | ---: | :--- | :---: |
| `40005–40028` | 24 | 常规 LNNNN 轨迹采集（~480 万帧） | 是 |
| `40029–40032` | 4 | `--nobomb` 深度危机轨迹采集（~80 万帧） | 是 |
| `40001–40004` | 4 | 离线验证集与超参筛选 | 否 |
| `31001–31020` | 20 | **匹配 20 局 7 档核心消融评测集**（400.6 万帧/组） | 否（零接触） |
| `32001–32020` | 20 | **未开封 20 局终极盲测集**（定型后一次性开封） | 否（严格封存） |
| `30001–30012` | 12 | 标准 Lunatic LNN 回归与跨体制零样本迁移 | 否（零接触） |

---

## 3. Phase B 三次关键排错与物理校准复盘

在把 `ReachGrid` 与 `ValNet v2` 融合为双引擎的过程中，通过日志复盘定位并解决了 3 个具象物理问题（均为**通用几何/安全机制修复**，不含任何符卡特化）：

1. **校准 #1：收紧位板安全膨胀 `rgPad`（`3.2 px → 1.5 px`）**
   - 初版 `rgPad=3.2` 在 `8 px` 网格上把 `S6:sp99` 大型蝴蝶弹过度膨胀为连成一片的“假砖墙”，单局误报 ~18,000 次 `deadQ` 假死胡同，4 局验证集仅 `2/4 (50%)`。
   - 依据零隧穿条件 `2.4 + 0.825 + 1.5 = 4.725 > 4.0` 收紧至 `rgPad=1.5` 后，`deadQ` 骤降 70%，验证集立即跃升至 **`4/4 (100%, 0 雷)`**。
2. **校准 #2：恢复墙角斥力并与 Boss 高度约束解耦（`valnetwall: 0.50 → 1.10`）**
   - 沿用 Phase A 的 `--valnetwall 0.50` 时，20 局匹配集出现 9 雷（`15/20`），复盘发现其中 **8 颗雷死于极端墙角（`x=376, y=427..432`）**。
   - 将 `--valnetwall` 恢复为 `1.10`（保持 `--valnetalt 0.60` 独立）后，20 局总雷数立即由 **`9 → 5`**。
3. **校准 #3：修复密弹波下上半区防刷弹护盾被意外屏蔽**
   - 复盘剩余 5 雷发现其中 3 颗（第 4/5 面）发生在自机位于上半区 `y=16/66/180`、同屏弹数 `711..1004` 时。原因是 `PlannerV3` 原先仅在 `nearMin >= 5.5` 时才激活上边界斥力，导致密弹波下 AI 为追逐更高远期盆地分而贴脸撞向敌机刷弹点。
   - 将 `!collect` 下的上边界防刷弹屏障移入结构安全层后，**1–5 面全部 20 局清零保命雷**，匹配集跃升至 **`18/20 (90.0%, 2 雷)`**，随后未开封盲测集亦稳稳复现 **`18/20 (90.0%, 2 雷)`**。

---

## 4. 从零复现指南

### 步骤 1：编译与自检
```powershell
powershell -ExecutionPolicy Bypass -File scripts\build.ps1 -BuildSandbox
powershell -ExecutionPolicy Bypass -File scripts\verify.ps1
```

### 步骤 2：采集训练轨迹（`.trec`）
```powershell
$game = "你的\th07.exe\路径"
# 常规 24 局（约 10–15 分钟，4 核并发）
powershell -ExecutionPolicy Bypass -File scripts\run_parallel_eval.ps1 `
    -GameExe $game -Tag rec_trA -Seeds (40005..40028) -Workers 4 `
    -RecDir data\raw -RecStride 2 -ExtraArgs "--plannerv3 --lexcurve2 --nofocus --nofire"

# 深度危机 4 局（--nobomb）
powershell -ExecutionPolicy Bypass -File scripts\run_parallel_eval.ps1 `
    -GameExe $game -Tag rec_trNB -Seeds (40029..40032) -Workers 4 `
    -RecDir data\raw -RecStride 2 -ExtraArgs "--plannerv3 --lexcurve2 --nofocus --nofire --nobomb"

# 验证集 4 局
powershell -ExecutionPolicy Bypass -File scripts\run_parallel_eval.ps1 `
    -GameExe $game -Tag rec_val -Seeds (40001..40004) -Workers 4 `
    -RecDir data\raw_val -RecStride 2 -ExtraArgs "--plannerv3 --lexcurve2 --nofocus --nofire"
```

### 步骤 3：离线生成前向生存盆地数据集
`HindsightLabelerBasin.exe` 参数格式为 `<outPrefix> <maxPerFile> <trec1> [trec2 ...]`（注意 `maxPerFile` 为**每个 `.trec` 文件**的采样上限，而非目录）：
```powershell
$trFiles = Get-ChildItem data\raw\*.trec | Select-Object -ExpandProperty FullName
& bin\HindsightLabelerBasin.exe data\train_basin_s28 4500 $trFiles

$vaFiles = Get-ChildItem data\raw_val\*.trec | Select-Object -ExpandProperty FullName
& bin\HindsightLabelerBasin.exe data\val_basin_s4 4000 $vaFiles
```

### 步骤 4：PyTorch GPU 训练 `ValNet v2` 与 `BCNet`

> 环境安装（**必须先装 CUDA 版 torch**）、GPU 工程原理、`BCNet` 训练命令和原始训练日志见 [05 · GPU 训练指南](05-gpu-training-guide.md)。

```powershell
pip install torch --index-url https://download.pytorch.org/whl/cu126
pip install -r src\training\requirements.txt

# 冠军模型 ValNet v2 Basin-Net（原始实验为 24 epochs）
python src\training\train_valnet.py `
    --train data\train_basin_s28 --val data\val_basin_s4 `
    --out-model models\valnet_v2_basin.bin --out-pt models\valnet_v2_basin.pt `
    --fig-dir figures\v2_basin --mode basin --epochs 24 --batch 384

# 留 6 面零样本消融
python src\training\train_valnet.py `
    --train data\train_basin_s28 --val data\val_basin_s4 `
    --out-model models\valnet_v2_nostg6.bin --out-pt models\valnet_v2_nostg6.pt `
    --fig-dir figures\v2_nostg6 --mode basin --exclude-stage 6 --epochs 20 --batch 384

# BCNet 纯 NN 负基准（命令见 docs/05 第 4 节）

# 重绘 3 张终版总图
python src\training\make_final_figures.py --out-dir figures
```

### 步骤 5：复现冠军 20 局评测（匹配集 / 盲测集）
```powershell
powershell -ExecutionPolicy Bypass -File scripts\run_parallel_eval.ps1 `
    -GameExe $game -Tag phaseB_blind -Seeds (32001..32020) -Workers 4
```

### 步骤 6：复现真机 60fps 零侵入运行
```powershell
powershell -ExecutionPolicy Bypass -File src\demo\scripts\demo_60fps_live.ps1 -GameExe $game
```
