# Parallel Sandbox Sweep Report: val90_dual_s4

- Bot: `BotItems90.exe` | Workers: 4 (Masks: `0x3,0xC,0x30,0xC0`) | Seeds: 4
- Config: Lag=0, Pv3Fast=1, PinMult=0, PresentEvery=600, CurveStat=0, Salog=0
- ExtraArgs: `--plannerv3 --lexcurve2 --nofocus --nofire --reachgrid --rgstride 2 --rgw 0.70 --rgpad 3.2 --valnet models\valnet_v2_basin.bin --valnetstride 2 --valnetw 0.80 --valnetwall 0.50 --valnetalt 0.60`
- **Aggregate**: LNN=**2/4 (50.0%)** | 0-Death 1CC=4/4 | Clear=4/4 | Bombs=**2** (db1=0, db0=2)
- **Scoring**: MeanScore=**28,090,752** | Median=27,577,948 | Min=26,969,173 | Max=30,826,502 | MeanGraze=**4,028** (Median=4,050)
- **Throughput**: Wall=**401.3s** | TotalFrames=801,329 | AggregateEffectiveFPS=**1,997** | MeanWorkerFPS=525
- **Hotspots**: S6:sp99:db0x2

| Seed | Result | Stg | Deaths | Lives | Bombs(db1/db0) | Score | Graze | Collect | FPS | Wall(s) | PV3(ms) | Calc(ms) | Read(ms) | Rescue | Hotspots |
|---|---|---|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| 40001 | LNN | 6 | 0 | 4 | 0(0/0) | 27,577,948 | 3,948 | 3.3% | 505 | 397.3 | 0.745 | 0.204 | 0.332 | 13 | - |
| 40002 | 0-death 1CC | 6 | 0 | 4 | 1(0/1) | 26,969,173 | 3,970 | 3.3% | 527 | 380.5 | 0.712 | 0.193 | 0.323 | 4 | S6:sp99:db0 |
| 40003 | 0-death 1CC | 6 | 0 | 4 | 1(0/1) | 26,989,386 | 4,143 | 3.3% | 534 | 375.4 | 0.704 | 0.189 | 0.320 | 17 | S6:sp99:db0 |
| 40004 | LNN | 6 | 0 | 5 | 0(0/0) | 30,826,502 | 4,050 | 3.2% | 535 | 375.1 | 0.711 | 0.180 | 0.319 | 6 | - |
