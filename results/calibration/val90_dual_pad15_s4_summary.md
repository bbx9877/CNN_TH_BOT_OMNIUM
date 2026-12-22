# Parallel Sandbox Sweep Report: val90_dual_pad15_s4

- Bot: `BotItems90.exe` | Workers: 4 (Masks: `0x3,0xC,0x30,0xC0`) | Seeds: 4
- Config: Lag=0, Pv3Fast=1, PinMult=0, PresentEvery=600, CurveStat=0, Salog=0
- ExtraArgs: `--plannerv3 --lexcurve2 --nofocus --nofire --reachgrid --rgstride 2 --rgw 0.50 --rgpad 1.5 --valnet models\valnet_v2_basin.bin --valnetstride 2 --valnetw 1.0 --valnetwall 0.50 --valnetalt 0.60`
- **Aggregate**: LNN=**4/4 (100.0%)** | 0-Death 1CC=4/4 | Clear=4/4 | Bombs=**0** (db1=0, db0=0)
- **Scoring**: MeanScore=**29,074,784** | Median=30,713,757 | Min=27,380,423 | Max=30,785,105 | MeanGraze=**4,102** (Median=4,212)
- **Throughput**: Wall=**400.7s** | TotalFrames=801,301 | AggregateEffectiveFPS=**2,000** | MeanWorkerFPS=532
- **Hotspots**: NONE

| Seed | Result | Stg | Deaths | Lives | Bombs(db1/db0) | Score | Graze | Collect | FPS | Wall(s) | PV3(ms) | Calc(ms) | Read(ms) | Rescue | Hotspots |
|---|---|---|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| 40001 | LNN | 6 | 0 | 5 | 0(0/0) | 30,713,757 | 4,212 | 3.2% | 505 | 396.8 | 0.743 | 0.206 | 0.333 | 0 | - |
| 40002 | LNN | 6 | 0 | 4 | 0(0/0) | 27,419,852 | 3,869 | 3.4% | 537 | 373.1 | 0.701 | 0.189 | 0.319 | 1 | - |
| 40003 | LNN | 6 | 0 | 5 | 0(0/0) | 30,785,105 | 4,293 | 3.3% | 539 | 372.4 | 0.700 | 0.187 | 0.318 | 1 | - |
| 40004 | LNN | 6 | 0 | 4 | 0(0/0) | 27,380,423 | 4,032 | 3.3% | 545 | 367.8 | 0.687 | 0.179 | 0.318 | 4 | - |
