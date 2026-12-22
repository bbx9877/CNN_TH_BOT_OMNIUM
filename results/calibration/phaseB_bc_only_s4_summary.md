# Parallel Sandbox Sweep Report: phaseB_bc_only_s4

- Bot: `BotItems90.exe` | Workers: 4 (Masks: `0x3,0xC,0x30,0xC0`) | Seeds: 4
- Config: Lag=0, Pv3Fast=1, PinMult=0, PresentEvery=600, CurveStat=0, Salog=0
- ExtraArgs: `--plannerv3 --lexcurve2 --nofocus --nofire --nobomb --bconly models\bcnet_v1.bin`
- **Aggregate**: LNN=**0/4 (0.0%)** | 0-Death 1CC=0/4 | Clear=0/4 | Bombs=**0** (db1=0, db0=0)
- **Scoring**: MeanScore=**26,244** | Median=31,672 | Min=19,562 | Max=34,131 | MeanGraze=**112** (Median=139)
- **Throughput**: Wall=**24.7s** | TotalFrames=23,272 | AggregateEffectiveFPS=**941** | MeanWorkerFPS=872
- **Hotspots**: S1:DEATH@2129x2, S1:DEATH@6503x1, S1:DEATH@7211x1, S1:DEATH@4823x1, S1:DEATH@2072x1, S1:DEATH@2118x1, S1:DEATH@4876x1

| Seed | Result | Stg | Deaths | Lives | Bombs(db1/db0) | Score | Graze | Collect | FPS | Wall(s) | PV3(ms) | Calc(ms) | Read(ms) | Rescue | Hotspots |
|---|---|---|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| 31001 | FAIL(S1) | 1 | 2 | 0 | 0(0/0) | 34,131 | 151 | 4.4% | 800 | 12 | ? | 0.120 | 0.049 | ? | S1:DEATH@2129, S1:DEATH@6503 |
| 31002 | FAIL(S1) | 1 | 2 | 0 | 0(0/0) | 19,562 | 78 | 5.6% | 881 | 8.5 | ? | 0.088 | 0.052 | ? | S1:DEATH@2129, S1:DEATH@4823 |
| 31003 | FAIL(S1) | 1 | 2 | 0 | 0(0/0) | 19,611 | 79 | 5.6% | 863 | 5.9 | ? | 0.094 | 0.052 | ? | S1:DEATH@2072, S1:DEATH@4876 |
| 31004 | FAIL(S1) | 1 | 2 | 0 | 0(0/0) | 31,672 | 139 | 3.6% | 943 | 7.9 | ? | 0.087 | 0.032 | ? | S1:DEATH@2118, S1:DEATH@7211 |
