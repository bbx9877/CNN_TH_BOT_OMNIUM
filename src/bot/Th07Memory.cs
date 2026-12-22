using System;
using System.Diagnostics;

// ---------------------------------------------------------------------------------------
// Th07Memory.cs: Zero-intrusion ReadProcessMemory readers for live TH07 1.00b processes,
// plus the exact Enemy trajectory simulator (EnmSimPath) shared with ReachGrid & RecBin.
// ---------------------------------------------------------------------------------------
partial class Bot
{
    static bool ReadBytes(uint addr, byte[] buf, int n)
    {
        IntPtr rd;
        return ReadProcessMemory(hProc, (IntPtr)(int)addr, buf, n, out rd) && (int)rd == n;
    }

    static float ReadF32(uint addr)
    {
        if (!ReadBytes(addr, statBuf, 4)) return float.NaN;
        return BitConverter.ToSingle(statBuf, 0);
    }

    static uint ReadU32(uint addr)
    {
        if (!ReadBytes(addr, statBuf, 4)) return 0;
        return BitConverter.ToUInt32(statBuf, 0);
    }

    static byte ReadU8(uint addr)
    {
        if (!ReadBytes(addr, statBuf, 1)) return 0;
        return statBuf[0];
    }

    // Keep g_GameWindow.isAppActive = 1 in RAM so unfocused windows keep simulating
    // without stealing desktop focus or patching th07.exe on disk.
    static void KeepActiveTick()
    {
        if (keepActiveAddr == 0) return;
        IntPtr rd, wr;
        if (ReadProcessMemory(hProc, (IntPtr)keepActiveAddr, kaRead, 4, out rd)
            && (int)rd == 4 && BitConverter.ToInt32(kaRead, 0) == 0)
            kaFixes++;
        kaBuf[0] = 1; kaBuf[1] = 0; kaBuf[2] = 0; kaBuf[3] = 0;
        WriteProcessMemory(hProc, (IntPtr)keepActiveAddr, kaBuf, 4, out wr);
        kaWrites++;
    }

    static bool BossPtrPlausible(uint p)
    {
        return p >= 0x00010000u && p < 0x7FFF0000u && (p & 3u) == 0u;
    }

    static bool BossCoordOk(float x, float y)
    {
        if (float.IsNaN(x) || float.IsNaN(y) || float.IsInfinity(x) || float.IsInfinity(y)) return false;
        return x > -400f && x < 800f && y > -200f && y < 900f;
    }

    static int SpellFrames(int thresh, int cur) { return thresh - cur; }

    static float BmEffective(float bombs)
    {
        if (noBombK <= 1f || bombs > 0f) return bottomMargin;
        return bottomMargin * noBombK;
    }

    static GameState ReadState()
    {
        GameState s = new GameState();
        s.px = ReadF32(G_PLAYER + OFF_PLAYER_POS);
        s.py = ReadF32(G_PLAYER + OFF_PLAYER_POS + 4);
        uint globals = ReadU32(G_GAMEMANAGER + OFF_GM_GLOBALS);
        s.stage = (int)ReadU32(G_GAMEMANAGER + OFF_GM_STAGE);
        s.framesThisStage = (int)ReadU32(G_GAMEMANAGER + OFF_GM_FRAMES);
        s.difficulty = (int)ReadU32(G_GAMEMANAGER + OFF_GM_DIFFICULTY);
        s.playerState = (sbyte)ReadU8(G_PLAYER + OFF_PL_STATE);
        s.respawnTimer = (int)ReadU32(G_PLAYER + OFF_PL_RESPAWN);

        isBombingNow = ReadU32(G_PLAYER + OFF_PL_BOMBING) != 0;
        if (isBombingNow)
        {
            float bmx = ReadF32(G_PLAYER + OFF_PL_BOMB_HMUL);
            float bmy = ReadF32(G_PLAYER + OFF_PL_BOMB_VMUL);
            bombMulX = (bmx >= 0.05f && bmx <= 4.0f) ? bmx : 1f;
            bombMulY = (bmy >= 0.05f && bmy <= 4.0f) ? bmy : 1f;
        }
        else { bombMulX = 1f; bombMulY = 1f; }

        s.borderState = (sbyte)ReadU8(G_PLAYER + OFF_PL_BORDER_STATE);
        s.borderInvuln = (int)ReadU32(G_PLAYER + OFF_PL_BORDER_INVULN);

        if (globals != 0)
        {
            s.score = (int)ReadU32(globals + OFF_ZG_SCORE);
            s.graze = (int)ReadU32(globals + OFF_ZG_GRAZE);
            s.retries = ReadU8(globals + OFF_ZG_RETRIES);
            s.deaths = ReadF32(globals + OFF_ZG_DEATHS);
            s.lives = ReadF32(globals + OFF_ZG_LIVES);
            s.bombs = ReadF32(globals + OFF_ZG_BOMBS);
            s.bombsUsed = ReadF32(globals + OFF_ZG_BOMBS_USED);
            s.power = ReadF32(globals + OFF_ZG_POWER);
        }

        s.spellIdx = (int)ReadU32(G_ENEMYMANAGER + OFF_EM_SPELL_IDX);
        s.spellSec = (int)ReadU32(G_GUI + OFF_GUI_SPELL_SEC);
        s.spellActive = ReadU8(G_ENEMYMANAGER + OFF_EM_SPELL_ACTIVE) != 0;
        uint boss = ReadU32(G_ENEMYMANAGER + OFF_EM_BOSS0);
        if (BossPtrPlausible(boss))
        {
            float bx = ReadF32(boss + OFF_EN_POS);
            float by = ReadF32(boss + OFF_EN_POS + 4);
            if (BossCoordOk(bx, by))
            {
                s.bossOk = true;
                s.bossX = bx; s.bossY = by;
                s.bossLife = (int)ReadU32(boss + OFF_EN_LIFE);
                s.bossMaxLife = (int)ReadU32(boss + OFF_EN_MAXLIFE);
                s.spellFrames = SpellFrames((int)ReadU32(boss + OFF_EN_TMR_THRESH),
                                            (int)ReadU32(boss + OFF_EN_TMR_CUR));
            }
        }
        return s;
    }

    static void ReadShtData()
    {
        uint sht = ReadU32(G_PLAYER + OFF_SHOOTER);
        if (sht == 0) return;
        // Player.cpp:2433 uses hitboxRadius / 2 as the player's square killbox half-width.
        float v = ReadF32(sht + OFF_SHT_HITR);
        if (!float.IsNaN(v) && v > 0.1f && v < 16f) pHalfLive = v * 0.5f;
        pHalf = (playerHalf >= 0f) ? playerHalf : pHalfLive;

        v = ReadF32(sht + OFF_SHT_POCY);
        if (!float.IsNaN(v) && v > 0f && v < 448f) pocY = v;
        v = ReadF32(sht + 0x24);
        if (!float.IsNaN(v) && v > 0.5f && v < 16f) playerSpeed = v;
        v = ReadF32(sht + 0x28);
        if (!float.IsNaN(v) && v > 0.2f && v < 16f) focusSpeed = v;
        v = ReadF32(sht + 0x2C);
        if (!float.IsNaN(v) && v > 0.2f && v < 16f) speedDiagonal = v;
        v = ReadF32(sht + 0x30);
        if (!float.IsNaN(v) && v > 0.1f && v < 16f) speedDiagonalFocus = v;
    }

    static void Extrapolate()
    {
        for (int i = 0; i < nBullets; i++)
        {
            if (spawnVel >= 2)
            {
                bullets[i].x += bullets[i].vx * bullets[i].vmul;
                bullets[i].y += bullets[i].vy * bullets[i].vmul;
                if (bullets[i].sp > 0)
                {
                    bullets[i].sp--;
                    if (bullets[i].sp == 0) bullets[i].vmul = 1.0f;
                }
            }
            else
            {
                bullets[i].x += bullets[i].vx;
                bullets[i].y += bullets[i].vy;
            }
        }
        for (int i = 0; i < nItems; i++) { items[i].x += items[i].vx; items[i].y += items[i].vy; }
        for (int i = 0; i < nEnemies; i++) { enemies[i].x += enemies[i].vx; enemies[i].y += enemies[i].vy; }
    }

    // Full bullet-table read (~0.31 ms). Always reads all 1025 slots because freed low slots
    // are reused, so live bullets are NOT guaranteed to occupy a contiguous prefix.
    static int ReadBullets()
    {
        IntPtr rd;
        long t0 = Stopwatch.GetTimestamp();
        int slots = MAX_BULLETS + 1;
        int wantBytes = slots * BULLET_STRIDE;
        if (!ReadProcessMemory(hProc, (IntPtr)(int)ADDR_BULLETS, bulletBuf, wantBytes, out rd))
        {
            nBullets = 0;
            return 0;
        }

        int n = 0;
        nAim = 0;
        nCurve = 0;
        for (int i = 0; i < slots; i++)
        {
            int o = i * BULLET_STRIDE;
            ushort st = BitConverter.ToUInt16(bulletBuf, o + OFF_STATE);
            // state 0 = inactive, state 5 = harmless dissolve animation, state >= 6 = sentinel.
            if (st == 0 || st >= 5) continue;

            float x = BitConverter.ToSingle(bulletBuf, o + OFF_POS);
            float y = BitConverter.ToSingle(bulletBuf, o + OFF_POS + 4);
            if (float.IsNaN(x) || float.IsNaN(y)) continue;

            Blt b;
            b.x = x; b.y = y;
            b.vx = BitConverter.ToSingle(bulletBuf, o + OFF_VEL);
            b.vy = BitConverter.ToSingle(bulletBuf, o + OFF_VEL + 4);
            float gx = BitConverter.ToSingle(bulletBuf, o + OFF_GRAZE);
            float gy = BitConverter.ToSingle(bulletBuf, o + OFF_GRAZE + 4);
            if (float.IsNaN(gx) || gx <= 0f || gx > 128f) gx = 8f;
            if (float.IsNaN(gy) || gy <= 0f || gy > 128f) gy = gx;
            b.hw = gx * 0.5f;
            b.hh = gy * 0.5f;

            // Two-stage spawning bullet speed: read remaining frames from the active spawn AnmVm.
            b.vmul = 1f;
            b.sp = 0;
            if (spawnVel >= 1 && (st == 2 || st == 3 || st == 4))
            {
                b.vmul = (st == 2) ? 0.5f : (st == 3) ? 0.4f : 0.3333f;
                if (spawnVel >= 2)
                {
                    int vmOff = (st == 2) ? 0x24C : (st == 3) ? 0x498 : 0x6E4;
                    int elapsed = BitConverter.ToInt32(bulletBuf, o + vmOff + 0x38);
                    byte bh = bulletBuf[o + OFF_BULLET_H];
                    int totalDur = (bh >= 32) ? 16 : ((st == 2) ? 8 : (st == 3) ? 10 : 12);
                    int rem = totalDur - elapsed;
                    if (rem < 1) rem = 1;
                    if (rem > totalDur) rem = totalDur;
                    b.sp = rem;
                }
            }

            b.ex = BitConverter.ToUInt16(bulletBuf, o + OFF_EXFLAGS);
            b.st = st;
            b.slot = i;
            b.cid = -1;
            b.grazed = bulletBuf[o + OFF_GRAZED];
            if ((b.ex & 0x80) != 0) nAim++;

            // Pad any exFlags behavior not covered by Curve2's exact command simulator.
            bool c2ok = lexCurve2 && (b.ex & C2MASK) != 0 && (b.ex & ~C2MASK) == 0;
            if (b.ex != 0 && !c2ok) { b.hw += 3f; b.hh += 3f; }
            bullets[n++] = b;
        }
        nBullets = n;
        if (lexCurve2) C2Build();
        tReadTicks += Stopwatch.GetTimestamp() - t0;
        return n;
    }

    static int ReadItems()
    {
        IntPtr rd;
        long t0 = Stopwatch.GetTimestamp();
        if (!ReadProcessMemory(hProc, (IntPtr)(int)G_ITEMMANAGER, itemBuf, itemBuf.Length, out rd))
        {
            nItems = 0;
            return 0;
        }
        int n = 0;
        for (int i = 0; i < MAX_ITEMS; i++)
        {
            int o = i * ITEM_STRIDE;
            if (itemBuf[o + OFF_ITEM_INUSE] == 0) continue;
            Itm it;
            it.x = BitConverter.ToSingle(itemBuf, o + OFF_ITEM_POS);
            it.y = BitConverter.ToSingle(itemBuf, o + OFF_ITEM_POS + 4);
            it.vx = BitConverter.ToSingle(itemBuf, o + OFF_ITEM_VEL);
            it.vy = BitConverter.ToSingle(itemBuf, o + OFF_ITEM_VEL + 4);
            it.type = itemBuf[o + OFF_ITEM_TYPE];
            it.state = itemBuf[o + OFF_ITEM_STATE];
            it.onscreen = itemBuf[o + OFF_ITEM_ONSCREEN] != 0;
            if (float.IsNaN(it.x) || float.IsNaN(it.y)) continue;
            if (it.x < -80f || it.x > 464f || it.y < -200f || it.y > 600f) continue;
            items[n++] = it;
        }
        nItems = n;
        tReadTicks += Stopwatch.GetTimestamp() - t0;
        return n;
    }

    // Exact enemy trajectory simulator: matches TH07 Enemy::Move (AXIS / POLAR / INTERP / ORBIT).
    static void EnmSimPath(ref Enm e, ref EnmKin kin, int Kmax, float[] outX, float[] outY)
    {
        float x = e.x, y = e.y;
        outX[0] = x; outY[0] = y;
        if (kin.disableMove != 0)
        {
            for (int k = 1; k <= Kmax; k++) { outX[k] = x; outY[k] = y; }
            return;
        }
        int mode = kin.moveMode;
        bool mir = kin.mirror != 0;
        float vx = kin.velX, vy = kin.velY;
        float ang = kin.angle, av = kin.angleVel, spd = kin.speed, acc = kin.accel;
        float oAng = kin.orbitAngle, oAv = kin.orbitAngleVel, oRad = kin.orbitRadius, oRv = kin.orbitRadialVel;
        float ix = kin.interpX, iy = kin.interpY, isx = kin.interpStartX, isy = kin.interpStartY;
        int itmr = kin.interpTimer, ist = kin.interpStartTime;
        int ease = kin.interpEasing;

        for (int k = 1; k <= Kmax; k++)
        {
            float dx = 0f, dy = 0f;
            if (mode == 0) // ENEMY_MOVE_AXIS
            {
                dx = mir ? -vx : vx;
                dy = vy;
            }
            else if (mode == 1) // ENEMY_MOVE_POLAR
            {
                ang = LzWrapAngle(ang + av);
                spd += acc;
                vx = (float)Math.Cos(ang) * spd;
                vy = (float)Math.Sin(ang) * spd;
                dx = mir ? -vx : vx;
                dy = vy;
                if (ist > 0) { itmr--; if (itmr <= 0) mode = 0; }
            }
            else if (mode == 2) // ENEMY_MOVE_INTERP
            {
                itmr--;
                if (ist <= 0 || itmr <= 0)
                {
                    x = isx + ix; y = isy + iy;
                    vx = 0f; vy = 0f; mode = 0;
                    outX[k] = x; outY[k] = y;
                    continue;
                }
                float t1 = 1f - (float)itmr / (float)ist;
                if (t1 < 0f) t1 = 0f;
                else if (t1 > 1f) t1 = 1f;
                switch (ease)
                {
                    case 1: t1 = t1 * t1; break;
                    case 2: t1 = t1 * t1 * t1; break;
                    case 3: t1 = t1 * t1 * t1 * t1; break;
                    case 4: { float u = 1f - t1; t1 = 1f - u * u; break; }
                    case 5: { float u = 1f - t1; t1 = 1f - u * u * u; break; }
                    case 6: { float u = 1f - t1; t1 = 1f - u * u * u * u; break; }
                }
                float tx = t1 * ix + isx;
                float ty = t1 * iy + isy;
                dx = tx - x;
                dy = ty - y;
            }
            else if (mode == 3) // ENEMY_MOVE_ORBIT
            {
                oAng = LzWrapAngle(oAng + oAv);
                oRad += oRv;
                float tx = isx + (float)Math.Cos(oAng) * oRad;
                float ty = isy + (float)Math.Sin(oAng) * oRad;
                vx = tx - x;
                vy = ty - y;
                dx = mir ? -vx : vx;
                dy = vy;
                if (ist > 0) { itmr--; if (itmr <= 0) mode = 0; }
            }
            x += dx; y += dy;
            outX[k] = x; outY[k] = y;
        }
    }

    // Walk the 4 per-zLayer active-enemy linked lists (avoids copying the 9.7 MB pool).
    static int ReadEnemies()
    {
        nEnemies = 0;
        nSoftEnemies = 0;
        if (!ReadBytes(G_ENEMYMANAGER + OFF_EM_ENEMYHEAD, headBuf, 16)) return 0;
        int n = 0, nse = 0, nextHistSlot = 0;
        for (int layer = 0; layer < 4; layer++)
        {
            uint ptr = BitConverter.ToUInt32(headBuf, layer * 4);
            int guard = 0;
            while (guard++ < MAX_ENEMY_READ &&
                   ptr >= ENEMY_ARRAY_BASE &&
                   ptr < ENEMY_ARRAY_BASE + (uint)(ENEMY_COUNT * ENEMY_STRIDE) &&
                   n < enemies.Length)
            {
                if (!ReadBytes(ptr + OFF_EN_POS, enBuf, EN_BLOCK)) break;
                byte f1 = enBuf[OFF_EN_FLAGS1 - OFF_EN_POS];
                byte f2 = enBuf[OFF_EN_FLAGS2 - OFF_EN_POS];
                byte f4 = enBuf[OFF_EN_FLAGS4 - OFF_EN_POS];
                uint next = BitConverter.ToUInt32(enBuf, OFF_EN_NEXT - OFF_EN_POS);
                bool isLethal = ((f2 & F2_NOCOLL) == 0 && (f4 & 0x04) == 0 && (f2 & F2_CANDIE) != 0 && (f2 & F2_CONTACT) != 0);
                bool isPending = false;
                if (!isLethal && (f4 & 0x04) == 0 && nse < softEnemies.Length)
                {
                    if (ReadU32(ptr + OFF_EN_SPRITE) != 0u) isPending = true;
                }
                if (isLethal || isPending)
                {
                    float hx = BitConverter.ToSingle(enBuf, OFF_EN_HITBOX - OFF_EN_POS);
                    float hy = BitConverter.ToSingle(enBuf, OFF_EN_HITBOX - OFF_EN_POS + 4);
                    if (!(hx <= 0f) && !(hy <= 0f) && hx < 512f && hy < 512f)
                    {
                        Enm e;
                        e.x = BitConverter.ToSingle(enBuf, 0);
                        e.y = BitConverter.ToSingle(enBuf, 4);
                        float rawVx = BitConverter.ToSingle(enBuf, OFF_EN_VEL - OFF_EN_POS);
                        float rawVy = BitConverter.ToSingle(enBuf, OFF_EN_VEL - OFF_EN_POS + 4);
                        if (float.IsNaN(rawVx) || Math.Abs(rawVx) > 120f) rawVx = 0f;
                        if (float.IsNaN(rawVy) || Math.Abs(rawVy) > 120f) rawVy = 0f;
                        e.vx = BitConverter.ToSingle(enBuf, OFF_EN_DELTA - OFF_EN_POS);
                        e.vy = BitConverter.ToSingle(enBuf, OFF_EN_DELTA - OFF_EN_POS + 4);
                        if (float.IsNaN(e.vx) || Math.Abs(e.vx) > 120f || float.IsNaN(e.vy) || Math.Abs(e.vy) > 120f)
                        {
                            e.vx = rawVx; e.vy = rawVy;
                        }
                        e.hw = hx / ENEMY_BOX_DIV + 1f;
                        e.hh = hy / ENEMY_BOX_DIV + 1f;

                        bool headOn = !float.IsNaN(e.x) && !float.IsNaN(e.y) && e.y > -120f && e.y < 560f;
                        if (isPending)
                        {
                            if (headOn && nse < softEnemies.Length) softEnemies[nse++] = e;
                        }
                        else
                        {
                            byte tFlags = enBuf[OFF_EN_TRAIL_FLAGS - OFF_EN_POS];
                            short tCount = BitConverter.ToInt16(enBuf, OFF_EN_TRAIL_COUNT - OFF_EN_POS);
                            short tInt = BitConverter.ToInt16(enBuf, OFF_EN_TRAIL_INTERVAL - OFF_EN_POS);
                            if (tCount < 0) tCount = 0; else if (tCount > MAX_TRAIL_HIST) tCount = MAX_TRAIL_HIST;
                            if (tInt < 0) tInt = 0; else if (tInt > MAX_TRAIL_HIST) tInt = MAX_TRAIL_HIST;

                            bool trailOn = false;
                            if (!headOn && tFlags != 0 && tInt > 1)
                            {
                                int hOff0 = OFF_EN_HIST - OFF_EN_POS;
                                for (int tj = 1; tj < tInt; tj += 6)
                                {
                                    float tx = BitConverter.ToSingle(enBuf, hOff0 + tj * EN_HIST_STRIDE);
                                    float ty = BitConverter.ToSingle(enBuf, hOff0 + tj * EN_HIST_STRIDE + 4);
                                    if (!float.IsNaN(tx) && !float.IsNaN(ty) && tx > -120f && tx < 520f && ty > -120f && ty < 560f)
                                    { trailOn = true; break; }
                                }
                            }

                            if (!float.IsNaN(e.x) && !float.IsNaN(e.y) && (headOn || trailOn))
                            {
                                EnmKin kin;
                                kin.moveMode = (byte)(f1 & 3);
                                kin.interpEasing = (byte)((f1 >> 2) & 7);
                                kin.mirror = (byte)((f1 >> 6) & 1);
                                kin.disableMove = (byte)(f4 & 1);
                                kin.trailFlags = tFlags;
                                kin.velX = rawVx; kin.velY = rawVy;
                                kin.angle = BitConverter.ToSingle(enBuf, OFF_EN_ANGLE - OFF_EN_POS);
                                kin.angleVel = BitConverter.ToSingle(enBuf, OFF_EN_ANGLEVEL - OFF_EN_POS);
                                kin.orbitAngle = BitConverter.ToSingle(enBuf, OFF_EN_ORBITANG - OFF_EN_POS);
                                kin.orbitAngleVel = BitConverter.ToSingle(enBuf, OFF_EN_ORBITANGVEL - OFF_EN_POS);
                                kin.speed = BitConverter.ToSingle(enBuf, OFF_EN_SPEED - OFF_EN_POS);
                                kin.accel = BitConverter.ToSingle(enBuf, OFF_EN_ACCEL - OFF_EN_POS);
                                kin.orbitRadius = BitConverter.ToSingle(enBuf, OFF_EN_ORBITRAD - OFF_EN_POS);
                                kin.orbitRadialVel = BitConverter.ToSingle(enBuf, OFF_EN_ORBITRADVEL - OFF_EN_POS);
                                kin.interpX = BitConverter.ToSingle(enBuf, OFF_EN_INTERP - OFF_EN_POS);
                                kin.interpY = BitConverter.ToSingle(enBuf, OFF_EN_INTERP - OFF_EN_POS + 4);
                                kin.interpStartX = BitConverter.ToSingle(enBuf, OFF_EN_INTERP_START - OFF_EN_POS);
                                kin.interpStartY = BitConverter.ToSingle(enBuf, OFF_EN_INTERP_START - OFF_EN_POS + 4);
                                kin.interpTimer = BitConverter.ToInt32(enBuf, OFF_EN_INTERP_TMR_CUR - OFF_EN_POS);
                                kin.interpStartTime = BitConverter.ToInt32(enBuf, OFF_EN_INTERP_STARTTIME - OFF_EN_POS);
                                kin.rawHx = hx; kin.rawHy = hy;
                                kin.trailCount = tCount; kin.trailInterval = tInt;
                                kin.histSlot = -1;
                                if (tFlags != 0 && tInt > 1 && nextHistSlot < MAX_TRAIL_ENEMIES)
                                {
                                    int slot = nextHistSlot++;
                                    int hDst = slot * MAX_TRAIL_HIST;
                                    int hOff0 = OFF_EN_HIST - OFF_EN_POS;
                                    for (int hj = 0; hj < tInt; hj++)
                                    {
                                        float tx = BitConverter.ToSingle(enBuf, hOff0 + hj * EN_HIST_STRIDE);
                                        float ty = BitConverter.ToSingle(enBuf, hOff0 + hj * EN_HIST_STRIDE + 4);
                                        if (float.IsNaN(tx) || float.IsNaN(ty)) { tx = -999f; ty = -999f; }
                                        enHistX[hDst + hj] = tx;
                                        enHistY[hDst + hj] = ty;
                                    }
                                    kin.histSlot = slot;
                                }
                                bool badKin = float.IsNaN(kin.angle) || float.IsNaN(kin.angleVel)
                                           || float.IsNaN(kin.speed) || float.IsNaN(kin.accel)
                                           || float.IsNaN(kin.orbitAngle) || float.IsNaN(kin.orbitAngleVel)
                                           || float.IsNaN(kin.orbitRadius) || float.IsNaN(kin.orbitRadialVel)
                                           || float.IsNaN(kin.interpX) || float.IsNaN(kin.interpY)
                                           || float.IsNaN(kin.interpStartX) || float.IsNaN(kin.interpStartY);
                                if (badKin) enHasEx[n] = false;
                                else { enKin[n] = kin; enHasEx[n] = true; }
                                enIsBoss[n] = (f2 & F2_ISBOSS) != 0;
                                enemies[n++] = e;
                            }
                        }
                    }
                }
                if (next == ptr) break;
                ptr = next;
            }
        }
        nEnemies = n;
        nSoftEnemies = nse;
        return n;
    }

    static int ReadLasers() { return ReadLasers(-1, -1); }

    static int ReadLasers(int gameStage, int gameFs)
    {
        nLaserCells = 0; nLasers = 0;
        if (noLasers) return 0;
        IntPtr rd;
        if (!ReadProcessMemory(hProc, (IntPtr)(int)ADDR_LASERS, laserBuf, laserBuf.Length, out rd))
            return 0;
        for (int i = 0; i < MAX_LASERS; i++)
        {
            int o = i * LASER_STRIDE;
            if (BitConverter.ToInt32(laserBuf, o + OFF_L_INUSE) == 0) continue;
            float px = BitConverter.ToSingle(laserBuf, o + OFF_L_POS);
            float py = BitConverter.ToSingle(laserBuf, o + OFF_L_POS + 4);
            float ang = BitConverter.ToSingle(laserBuf, o + OFF_L_ANGLE);
            float s0 = BitConverter.ToSingle(laserBuf, o + OFF_L_START);
            float s1 = BitConverter.ToSingle(laserBuf, o + OFF_L_END);
            float w = BitConverter.ToSingle(laserBuf, o + OFF_L_WIDTH);
            if (float.IsNaN(px) || float.IsNaN(py) || float.IsNaN(ang) || float.IsNaN(w)) continue;
            if (float.IsNaN(s0) || float.IsNaN(s1) || w <= 0f || w > 512f || !(s1 > s0)) continue;
            nLasers++;
            float dx = (float)Math.Cos(ang), dy = (float)Math.Sin(ang);
            float half = w * 0.5f;
            int cells = (int)((s1 - s0) / LASER_CELL_SPACING) + 1;
            if (cells > LASER_MAX_CELLS) cells = LASER_MAX_CELLS;
            for (int k = 0; k < cells && nLaserCells < laserCells.Length; k++)
            {
                float off = s0 + (s1 - s0) * (cells == 1 ? 0f : (float)k / (cells - 1));
                Enm e;
                e.x = px + dx * off; e.y = py + dy * off;
                e.vx = 0f; e.vy = 0f;
                e.hw = half + 1.5f; e.hh = half + 1.5f;
                if (e.y < -160f || e.y > 600f) continue;
                laserCells[nLaserCells++] = e;
            }
        }
        if (lexLaser2) ReadLaserRaw2(gameStage, gameFs);
        else { nLzRaw = 0; lzPrepK = 0; }
        return nLasers;
    }
}
