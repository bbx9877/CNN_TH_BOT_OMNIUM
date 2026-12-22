# Parallel Sandbox Sweep Report: val89_add_s4

- Bot: `BotItems89.exe` | Workers: 4 (Masks: `0x3,0xC,0x30,0xC0`) | Seeds: 4
- Config: Lag=0, Pv3Fast=1, PinMult=0, PresentEvery=600, CurveStat=0, Salog=0
- ExtraArgs: `--plannerv3 --lexcurve2 --nofocus --nofire --valnet models\valnet_v1.bin --valnetstride 2 --valnetw 1.2 --valnetwall 1.0`
- **Aggregate**: LNN=**0/4 (0.0%)** | 0-Death 1CC=4/4 | Clear=4/4 | Bombs=**6** (db1=0, db0=6)
- **Scoring**: MeanScore=**26,002,051** | Median=26,040,994 | Min=25,537,065 | Max=26,668,005 | MeanGraze=**4,004** (Median=4,070)
- **Throughput**: Wall=**340.7s** | TotalFrames=801,331 | AggregateEffectiveFPS=**2,352** | MeanWorkerFPS=634
- **Hotspots**: S6:sp99:db0x6

| Seed | Result | Stg | Deaths | Lives | Bombs(db1/db0) | Score | Graze | Collect | FPS | Wall(s) | PV3(ms) | Calc(ms) | Read(ms) | Rescue | Hotspots |
|---|---|---|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| 40001 | 0-death 1CC | 6 | 0 | 4 | 2(0/2) | 25,537,065 | 4,070 | 3.6% | 596 | 336.5 | 0.682 | 0.208 | 0.197 | 6 | S6:sp99:db0, S6:sp99:db0 |
| 40002 | 0-death 1CC | 6 | 0 | 4 | 1(0/1) | 26,668,005 | 3,802 | 3.2% | 640 | 313.3 | 0.639 | 0.188 | 0.188 | 3 | S6:sp99:db0 |
| 40003 | 0-death 1CC | 6 | 0 | 4 | 1(0/1) | 26,040,994 | 3,887 | 3.6% | 648 | 309.9 | 0.625 | 0.186 | 0.188 | 30 | S6:sp99:db0 |
| 40004 | 0-death 1CC | 6 | 0 | 4 | 2(0/2) | 25,762,140 | 4,257 | 3.5% | 650 | 308.2 | 0.631 | 0.177 | 0.186 | 9 | S6:sp99:db0, S6:sp99:db0 |
