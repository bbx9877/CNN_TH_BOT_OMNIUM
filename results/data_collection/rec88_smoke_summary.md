# Parallel Sandbox Sweep Report: rec88_smoke

- Bot: `BotItems88.exe` | Workers: 4 (Masks: `0x3,0xC,0x30,0xC0`) | Seeds: 4
- Config: Lag=0, Pv3Fast=1, PinMult=0, PresentEvery=600, CurveStat=0, Salog=0
- ExtraArgs: `--plannerv3 --lexcurve2 --nofocus --nofire`
- **Aggregate**: LNN=**2/4 (50.0%)** | 0-Death 1CC=4/4 | Clear=4/4 | Bombs=**2** (db1=0, db0=2)
- **Scoring**: MeanScore=**27,438,698** | Median=27,760,053 | Min=26,935,022 | Max=28,035,831 | MeanGraze=**4,556** (Median=4,577)
- **Throughput**: Wall=**219.0s** | TotalFrames=801,269 | AggregateEffectiveFPS=**3,658** | MeanWorkerFPS=984
- **Hotspots**: S6:sp99:db0x2

| Seed | Result | Stg | Deaths | Lives | Bombs(db1/db0) | Score | Graze | Collect | FPS | Wall(s) | PV3(ms) | Calc(ms) | Read(ms) | Rescue | Hotspots |
|---|---|---|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| 40001 | LNN | 6 | 0 | 4 | 0(0/0) | 28,035,831 | 4,611 | 3.3% | 940 | 213.6 | 0.656 | 0.185 | 0.192 | 5 | - |
| 40002 | LNN | 6 | 0 | 4 | 0(0/0) | 27,760,053 | 4,545 | 3.3% | 1003 | 200.4 | 0.615 | 0.172 | 0.183 | 25 | - |
| 40003 | 0-death 1CC | 6 | 0 | 4 | 1(0/1) | 27,023,885 | 4,577 | 3.5% | 991 | 202.7 | 0.628 | 0.171 | 0.183 | 17 | S6:sp99:db0 |
| 40004 | 0-death 1CC | 6 | 0 | 4 | 1(0/1) | 26,935,022 | 4,493 | 3.5% | 1001 | 200.6 | 0.625 | 0.166 | 0.182 | 78 | S6:sp99:db0 |
