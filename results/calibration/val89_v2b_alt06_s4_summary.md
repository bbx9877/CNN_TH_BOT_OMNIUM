# Parallel Sandbox Sweep Report: val89_v2b_alt06_s4

- Bot: `BotItems89.exe` | Workers: 4 (Masks: `0x3,0xC,0x30,0xC0`) | Seeds: 4
- Config: Lag=0, Pv3Fast=1, PinMult=0, PresentEvery=600, CurveStat=0, Salog=0
- ExtraArgs: `--plannerv3 --lexcurve2 --nofocus --nofire --valnet models\valnet_v2_basin.bin --valnetstride 2 --valnetw 1.0 --valnetwall 0.50 --valnetalt 0.60`
- **Aggregate**: LNN=**2/4 (50.0%)** | 0-Death 1CC=4/4 | Clear=4/4 | Bombs=**2** (db1=1, db0=1)
- **Scoring**: MeanScore=**27,974,309** | Median=27,318,921 | Min=26,748,645 | Max=30,909,580 | MeanGraze=**4,100** (Median=4,183)
- **Throughput**: Wall=**351.5s** | TotalFrames=801,314 | AggregateEffectiveFPS=**2,280** | MeanWorkerFPS=614
- **Hotspots**: S6:sp99:db0x1, S5:sp83:db1x1

| Seed | Result | Stg | Deaths | Lives | Bombs(db1/db0) | Score | Graze | Collect | FPS | Wall(s) | PV3(ms) | Calc(ms) | Read(ms) | Rescue | Hotspots |
|---|---|---|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| 40001 | 0-death 1CC | 6 | 0 | 4 | 1(0/1) | 26,920,090 | 3,760 | 3.2% | 578 | 347.4 | 0.713 | 0.213 | 0.201 | 6 | S6:sp99:db0 |
| 40002 | LNN | 6 | 0 | 5 | 0(0/0) | 30,909,580 | 4,404 | 3.3% | 622 | 322.6 | 0.676 | 0.191 | 0.189 | 8 | - |
| 40003 | LNN | 6 | 0 | 4 | 0(0/0) | 27,318,921 | 4,183 | 3.2% | 625 | 320.7 | 0.672 | 0.189 | 0.189 | 0 | - |
| 40004 | 0-death 1CC | 6 | 0 | 4 | 1(1/0) | 26,748,645 | 4,053 | 3.3% | 632 | 317.6 | 0.667 | 0.178 | 0.188 | 1 | S5:sp83:db1 |
