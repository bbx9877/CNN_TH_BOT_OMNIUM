# Parallel Sandbox Sweep Report: val89_v2basin_s4

- Bot: `BotItems89.exe` | Workers: 4 (Masks: `0x3,0xC,0x30,0xC0`) | Seeds: 4
- Config: Lag=0, Pv3Fast=1, PinMult=0, PresentEvery=600, CurveStat=0, Salog=0
- ExtraArgs: `--plannerv3 --lexcurve2 --nofocus --nofire --valnet models\valnet_v2_basin.bin --valnetstride 2 --valnetw 1.0 --valnetwall 0.50 --valnetalt 0.0`
- **Aggregate**: LNN=**2/4 (50.0%)** | 0-Death 1CC=4/4 | Clear=4/4 | Bombs=**2** (db1=2, db0=0)
- **Scoring**: MeanScore=**28,229,338** | Median=27,907,949 | Min=27,054,781 | Max=30,260,872 | MeanGraze=**4,075** (Median=4,124)
- **Throughput**: Wall=**364.6s** | TotalFrames=801,281 | AggregateEffectiveFPS=**2,197** | MeanWorkerFPS=594
- **Hotspots**: S5:sp75:db1x2

| Seed | Result | Stg | Deaths | Lives | Bombs(db1/db0) | Score | Graze | Collect | FPS | Wall(s) | PV3(ms) | Calc(ms) | Read(ms) | Rescue | Hotspots |
|---|---|---|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| 40001 | LNN | 6 | 0 | 4 | 0(0/0) | 27,907,949 | 3,985 | 3.2% | 557 | 359.9 | 0.753 | 0.218 | 0.204 | 48 | - |
| 40002 | 0-death 1CC | 6 | 0 | 4 | 1(1/0) | 27,054,781 | 4,138 | 3.3% | 602 | 332.9 | 0.701 | 0.196 | 0.193 | 12 | S5:sp75:db1 |
| 40003 | LNN | 6 | 0 | 4 | 0(0/0) | 27,693,751 | 4,052 | 3.3% | 604 | 332.1 | 0.701 | 0.195 | 0.193 | 10 | - |
| 40004 | 0-death 1CC | 6 | 0 | 5 | 1(1/0) | 30,260,872 | 4,124 | 3.2% | 613 | 327.3 | 0.692 | 0.184 | 0.191 | 3 | S5:sp75:db1 |
