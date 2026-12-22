# 实验原始汇总报告索引

本目录归档了支撑主文档 [README.md](../README.md) 及 `docs/` 中全部定量结论的原始材料。绝对路径已统一改写为仓库相对路径（如 `models\valnet_v2_basin.bin`），其余内容未改动。

| 子目录 | 内容 |
| :--- | :--- |
| 顶层 `*_summary.md` | 17 份核心评测汇总（消融阶梯、盲测、跨体制迁移、早期探针） |
| [`training_logs/`](training_logs/) | **GPU 训练原始 stdout**（逐 epoch loss/AUC/MAE、耗时、C# 数值对齐结果）+ 标注器数据集统计 |
| [`live_60fps/`](live_60fps/) | **原版 th07.exe 真机 60fps 零侵入运行**的日志节选（完整原始日志每份 180–270 KB，不入库） |
| [`calibration/`](calibration/) | 验证集调参与 Phase B 三次物理校准的逐步汇总（对应 `docs/04` 第 3 节） |
| [`data_collection/`](data_collection/) | 训练轨迹录制对局（28 局训练 + 4 局验证）的汇总 |

> 沙盒全部逐局原始 `.log`（单局 270–430 KB，累计数百 MB）和 `.trec` 轨迹、`.u8` 数据集（GB 级）不入库，可按 `docs/04` 重新生成。

## 1. 匹配 20 局 7 档消融阶梯（`31001–31020`, 每组约 400.6 万帧）

| 文件 | 配置说明 | LNNNN 通过率 | 总雷数 |
| :--- | :--- | :---: | :---: |
| [phaseB_bc_only_s20_summary.md](phaseB_bc_only_s20_summary.md) | 纯 NN 模仿学习负基准 (`BCNet 22.8k`, 无符号护盾) | `0/20 (0.0%)` | — *(全死于 S1)* |
| [verify88_lnnnn_s20_summary.md](verify88_lnnnn_s20_summary.md) | `H=26` + 手工密度势能场 | `6/20 (30.0%)` | `28 (2/26)` |
| [diag87_lnnnn_s20_summary.md](diag87_lnnnn_s20_summary.md) | 纯符号 `PlannerV3 H=26` 基线 | `9/20 (45.0%)` | `19 (3/16)` |
| [phaseB_rg_only_s20_summary.md](phaseB_rg_only_s20_summary.md) | 纯符号双视界 (`H=26 + ReachGrid H=60`) | `11/20 (55.0%)` | `13 (1/12)` |
| [phaseB_nostg6_s20_summary.md](phaseB_nostg6_s20_summary.md) | 零样本 `Leave-Stage-6-Out` (`ValNet_NoStg6`) | `13/20 (65.0%)` | `9 (0/9)` |
| [phaseA_v2basin_s20_summary.md](phaseA_v2basin_s20_summary.md) | Phase A (`H=26 + ValNet v2 Basin-Net`) | `14/20 (70.0%)` | `8 (2/6)` |
| [phaseB_dual_v2_s20_summary.md](phaseB_dual_v2_s20_summary.md) | **Phase B 冻结冠军 (`H=26 + RG + ValNet v2`)** | **`18/20 (90.0%)`** | **`2 (0/2)`** |

## 2. 未开封 20 局终极盲测集（`32001–32020`, 定型后一次性开封）

| 文件 | 配置说明 | LNNNN 通过率 | 总雷数 |
| :--- | :--- | :---: | :---: |
| [blind_v87_base_s20_summary.md](blind_v87_base_s20_summary.md) | 纯符号 `H=26` 基线 | `8/20 (40.0%)` | `25 (2/23)` |
| [blind_phaseA_vn_s20_summary.md](blind_phaseA_vn_s20_summary.md) | Phase A (`H=26 + ValNet v2`) | `16/20 (80.0%)` | `4 (0/4)` |
| [blind_phaseB_dual_s20_summary.md](blind_phaseB_dual_s20_summary.md) | **Phase B 冻结冠军 (`H=26 + RG + ValNet v2`)** | **`18/20 (90.0%)`** | **`2 (0/2)`** |

## 3. 验证集与标准 Lunatic 跨体制迁移

| 文件 | 配置说明 | 结果 |
| :--- | :--- | :--- |
| [val90_dual_w11_s4_summary.md](val90_dual_w11_s4_summary.md) | 4 局验证集（`40001–40004`）双引擎定型 | `4/4 (100.0%, 0 雷)` |
| [sbx86c_parity_s12_summary.md](sbx86c_parity_s12_summary.md) | 经典纯符号 `BotItems86` 标准 Lunatic 12 局 | `12/12 (100.0%, 0 雷)` |
| [reg90_std_base_s12_summary.md](reg90_std_base_s12_summary.md) | `BotItems90` 关 NN/RG 标准 Lunatic 12 局 | `8/12 (66.7%, 5 雷)` |
| [reg90_std_dual_s12_summary.md](reg90_std_dual_s12_summary.md) | **`BotItems90` 双引擎零样本迁移标准 Lunatic 12 局** | **`11/12 (91.7%, 1 雷, 急救 -84%)`** |

## 4. GPU 训练原始日志（`training_logs/`）

| 文件 | 内容 |
| :--- | :--- |
| [00_valnet_smoke_test_gpu.log](training_logs/00_valnet_smoke_test_gpu.log) | 1.2 万帧流水线冒烟测试（17 s） |
| [01_valnet_v1_backward_reach_gpu.log](training_logs/01_valnet_v1_backward_reach_gpu.log) | ValNet v1 后向二值标签对照，24 epochs |
| [02_basin_labeling_cpu_and_valnet_v2_gpu.log](training_logs/02_basin_labeling_cpu_and_valnet_v2_gpu.log) | **CPU 前向盆地标注（32 局，167.1 s）+ ValNet v2 冠军训练（24 epochs，260.8 s）+ C# 对齐** |
| [03_valnet_v2_nostg6_leave_stage6_out_gpu.log](training_logs/03_valnet_v2_nostg6_leave_stage6_out_gpu.log) | Leave-Stage-6-Out，带每 epoch 零样本 `ZS_AUC` |
| [04_bcnet_v1_pure_nn_baseline_gpu.log](training_logs/04_bcnet_v1_pure_nn_baseline_gpu.log) | BCNetV1 纯 NN 模仿学习，Top-1/Top-3 |
| `dataset_*_info.txt` | 各数据集样本数、危机帧数、标签均值、标注耗时 |

逐条解读见 [docs/05 · GPU 训练指南](../docs/05-gpu-training-guide.md)。

## 5. 真机 60fps 零侵入运行（`live_60fps/`）

| 文件 | 模式 | 结果 |
| :--- | :--- | :--- |
| [live60_phaseB_lnnnn_20261219_excerpt.log](live_60fps/live60_phaseB_lnnnn_20261219_excerpt.log) | **Phase B 双引擎 LNNNN**（`--nofocus --nofire`，演示视频录制局） | 200,579 帧（55.7 min）、**0 死 0 雷**、低速 0.0%、分数 30,685,486、擦弹 4,432、丢帧 4、决策均值 1.60 ms/帧 |
| [live60_standard_lnn_20261216_excerpt.log](live_60fps/live60_standard_lnn_20261216_excerpt.log) | 纯符号标准 Lunatic LNN（允许低速/开火） | 129,891 帧、0 死 0 雷、满残 8 命、分数 86,265,861、丢帧 0 |

## 6. 校准与数据采集过程（`calibration/`、`data_collection/`）

| 文件 | 说明 |
| :--- | :--- |
| `calibration/val89_*_s4_summary.md` | Phase A：v1 vs v2 标签、价值项组合、`valnetalt` 在 4 局验证集上的对比 |
| `calibration/val90_rg_only_s4` / `val90_dual_s4` → `val90_rg_pad15_s4` / `val90_dual_pad15_s4` | **校准 #1**：`rgPad 3.2 → 1.5`，验证集 `2/4 → 4/4` |
| `calibration/phaseB_dual_s20` → `phaseB_dual_w11_s20` | **校准 #2**：`valnetwall 0.50 → 1.10`，20 局总雷数 `9 → 5`（校准 #3 后的结果即顶层 `phaseB_dual_v2_s20`） |
| `calibration/phaseB_bc_only_s4_summary.md` | BCNet 纯 NN 基线 4 局预跑 |
| `calibration/reg90_std_lnn_s12_summary.md` | 标准 Lunatic 12 局回归预跑 |
| `data_collection/rec88_trA` / `rec88_trNB` / `rec88_smoke` | 训练集 24 局 + `--nobomb` 危机 4 局 + 验证集 4 局的轨迹录制对局 |

## 7. 早期极限约束探针（4 局，`v87`）

| 文件 | 约束条件 |
| :--- | :--- |
| [probe87_nofocus_s4_summary.md](probe87_nofocus_s4_summary.md) | 仅禁低速（`--nofocus`） |
| [probe87_nofire_s4_summary.md](probe87_nofire_s4_summary.md) | 仅禁开火（`--nofire`） |
| [probe87_ultimate_s4_summary.md](probe87_ultimate_s4_summary.md) | 双禁极限 LNNNN（`--nofocus --nofire`） |
