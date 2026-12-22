# Parallel Sandbox Sweep Report: val90_rg_pad15_s4

- Bot: `BotItems90.exe` | Workers: 4 (Masks: `0x3,0xC,0x30,0xC0`) | Seeds: 4
- Config: Lag=0, Pv3Fast=1, PinMult=0, PresentEvery=600, CurveStat=0, Salog=0
- ExtraArgs: `--plannerv3 --lexcurve2 --nofocus --nofire --reachgrid --rgstride 2 --rgw 1.0 --rgpad 1.5 --rgwall 0.50 --rgalt 0.60`
- **Aggregate**: LNN=**2/4 (50.0%)** | 0-Death 1CC=4/4 | Clear=4/4 | Bombs=**2** (db1=0, db0=2)
- **Scoring**: MeanScore=**26,948,419** | Median=26,878,534 | Min=26,780,500 | Max=27,314,019 | MeanGraze=**4,252** (Median=4,326)
- **Throughput**: Wall=**265.9s** | TotalFrames=801,294 | AggregateEffectiveFPS=**3,014** | MeanWorkerFPS=802
- **Hotspots**: S6:sp99:db0x1, S5:sp75:db0x1

| Seed | Result | Stg | Deaths | Lives | Bombs(db1/db0) | Score | Graze | Collect | FPS | Wall(s) | PV3(ms) | Calc(ms) | Read(ms) | Rescue | Hotspots |
|---|---|---|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| 40001 | LNN | 6 | 0 | 4 | 0(0/0) | 27,314,019 | 4,326 | 3.2% | 767 | 261.6 | 0.669 | 0.191 | 0.328 | 1 | - |
| 40002 | 0-death 1CC | 6 | 0 | 4 | 1(0/1) | 26,780,500 | 4,092 | 3.2% | 814 | 246.5 | 0.628 | 0.178 | 0.314 | 10 | S6:sp99:db0 |
| 40003 | LNN | 6 | 0 | 4 | 0(0/0) | 26,878,534 | 4,350 | 3.6% | 810 | 247.7 | 0.636 | 0.177 | 0.314 | 8 | - |
| 40004 | 0-death 1CC | 6 | 0 | 4 | 1(0/1) | 26,820,624 | 4,242 | 3.4% | 815 | 246.1 | 0.642 | 0.169 | 0.312 | 8 | S5:sp75:db0 |
