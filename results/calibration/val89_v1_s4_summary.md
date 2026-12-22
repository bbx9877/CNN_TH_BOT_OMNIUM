# Parallel Sandbox Sweep Report: val89_v1_s4

- Bot: `BotItems89.exe` | Workers: 4 (Masks: `0x3,0xC,0x30,0xC0`) | Seeds: 4
- Config: Lag=0, Pv3Fast=1, PinMult=0, PresentEvery=600, CurveStat=0, Salog=0
- ExtraArgs: `--plannerv3 --lexcurve2 --nofocus --nofire --valnet models\valnet_v1.bin --valnetstride 2 --valnetw 1.0 --valnetwall 0.20`
- **Aggregate**: LNN=**2/4 (50.0%)** | 0-Death 1CC=4/4 | Clear=4/4 | Bombs=**3** (db1=0, db0=3)
- **Scoring**: MeanScore=**26,493,231** | Median=26,673,972 | Min=25,962,627 | Max=26,767,561 | MeanGraze=**3,834** (Median=3,862)
- **Throughput**: Wall=**338.8s** | TotalFrames=801,302 | AggregateEffectiveFPS=**2,365** | MeanWorkerFPS=629
- **Hotspots**: S6:sp99:db0x2, S5:stg:db0x1

| Seed | Result | Stg | Deaths | Lives | Bombs(db1/db0) | Score | Graze | Collect | FPS | Wall(s) | PV3(ms) | Calc(ms) | Read(ms) | Rescue | Hotspots |
|---|---|---|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| 40001 | LNN | 6 | 0 | 4 | 0(0/0) | 26,673,972 | 3,648 | 3.5% | 600 | 334.6 | 0.663 | 0.211 | 0.200 | 8 | - |
| 40002 | 0-death 1CC | 6 | 0 | 4 | 1(0/1) | 26,568,763 | 3,720 | 3.5% | 631 | 318.2 | 0.638 | 0.193 | 0.192 | 67 | S5:stg:db0 |
| 40003 | LNN | 6 | 0 | 4 | 0(0/0) | 26,767,561 | 4,106 | 3.6% | 639 | 313.7 | 0.636 | 0.190 | 0.189 | 36 | - |
| 40004 | 0-death 1CC | 6 | 0 | 4 | 2(0/2) | 25,962,627 | 3,862 | 3.2% | 646 | 310.8 | 0.631 | 0.180 | 0.189 | 6 | S6:sp99:db0, S6:sp99:db0 |
