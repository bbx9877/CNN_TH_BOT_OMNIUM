# Parallel Sandbox Sweep Report: val90_rg_only_s4

- Bot: `BotItems90.exe` | Workers: 4 (Masks: `0x3,0xC,0x30,0xC0`) | Seeds: 4
- Config: Lag=0, Pv3Fast=1, PinMult=0, PresentEvery=600, CurveStat=0, Salog=0
- ExtraArgs: `--plannerv3 --lexcurve2 --nofocus --nofire --reachgrid --rgstride 2 --rgw 1.0 --rgpad 3.2 --rgwall 0.50 --rgalt 0.60`
- **Aggregate**: LNN=**2/4 (50.0%)** | 0-Death 1CC=4/4 | Clear=4/4 | Bombs=**2** (db1=0, db0=2)
- **Scoring**: MeanScore=**26,991,657** | Median=27,228,376 | Min=26,183,798 | Max=27,334,746 | MeanGraze=**4,276** (Median=4,184)
- **Throughput**: Wall=**270.7s** | TotalFrames=801,302 | AggregateEffectiveFPS=**2,960** | MeanWorkerFPS=790
- **Hotspots**: S6:sp99:db0x2

| Seed | Result | Stg | Deaths | Lives | Bombs(db1/db0) | Score | Graze | Collect | FPS | Wall(s) | PV3(ms) | Calc(ms) | Read(ms) | Rescue | Hotspots |
|---|---|---|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| 40001 | 0-death 1CC | 6 | 0 | 4 | 1(0/1) | 27,228,376 | 4,179 | 3.3% | 754 | 266.2 | 0.684 | 0.192 | 0.328 | 5 | S6:sp99:db0 |
| 40002 | LNN | 6 | 0 | 4 | 0(0/0) | 27,219,709 | 4,566 | 3.4% | 798 | 251.6 | 0.644 | 0.180 | 0.315 | 2 | - |
| 40003 | 0-death 1CC | 6 | 0 | 4 | 1(0/1) | 26,183,798 | 4,184 | 3.6% | 797 | 251.5 | 0.641 | 0.180 | 0.318 | 15 | S6:sp99:db0 |
| 40004 | LNN | 6 | 0 | 4 | 0(0/0) | 27,334,746 | 4,177 | 3.6% | 812 | 247 | 0.636 | 0.171 | 0.313 | 21 | - |
