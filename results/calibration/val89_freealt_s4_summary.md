# Parallel Sandbox Sweep Report: val89_freealt_s4

- Bot: `BotItems89.exe` | Workers: 4 (Masks: `0x3,0xC,0x30,0xC0`) | Seeds: 4
- Config: Lag=0, Pv3Fast=1, PinMult=0, PresentEvery=600, CurveStat=0, Salog=0
- ExtraArgs: `--plannerv3 --lexcurve2 --nofocus --nofire --valnet models\valnet_v1.bin --valnetstride 2 --valnetw 1.0 --valnetwall 1.0 --valnetalt 0.0`
- **Aggregate**: LNN=**1/4 (25.0%)** | 0-Death 1CC=4/4 | Clear=4/4 | Bombs=**5** (db1=0, db0=5)
- **Scoring**: MeanScore=**26,494,741** | Median=26,520,515 | Min=25,774,592 | Max=27,328,619 | MeanGraze=**4,239** (Median=4,271)
- **Throughput**: Wall=**342.3s** | TotalFrames=801,295 | AggregateEffectiveFPS=**2,341** | MeanWorkerFPS=622
- **Hotspots**: S6:sp99:db0x3, S6:sp103:db0x1, S5:stg:db0x1

| Seed | Result | Stg | Deaths | Lives | Bombs(db1/db0) | Score | Graze | Collect | FPS | Wall(s) | PV3(ms) | Calc(ms) | Read(ms) | Rescue | Hotspots |
|---|---|---|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| 40001 | 0-death 1CC | 6 | 0 | 4 | 2(0/2) | 26,355,238 | 4,368 | 3.6% | 593 | 338.2 | 0.688 | 0.207 | 0.198 | 54 | S5:stg:db0, S6:sp99:db0 |
| 40002 | LNN | 6 | 0 | 4 | 0(0/0) | 27,328,619 | 4,271 | 3.5% | 623 | 321.9 | 0.665 | 0.193 | 0.190 | 10 | - |
| 40003 | 0-death 1CC | 6 | 0 | 4 | 2(0/2) | 25,774,592 | 4,053 | 3.7% | 636 | 315.4 | 0.649 | 0.188 | 0.188 | 18 | S6:sp99:db0, S6:sp99:db0 |
| 40004 | 0-death 1CC | 6 | 0 | 4 | 1(0/1) | 26,520,515 | 4,264 | 3.6% | 635 | 316 | 0.659 | 0.182 | 0.187 | 13 | S6:sp103:db0 |
