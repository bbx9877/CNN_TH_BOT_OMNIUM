using System;

// ---------------------------------------------------------------------------------------
// GoalAndMovement.cs: Generic STG item valuation, POC auto-collect goal logic, Chebyshev
// hazard clearance, exact TH07 wall-clamped kinematics (LexStep), and free-space steering.
// ---------------------------------------------------------------------------------------
partial class Bot
{
    static float ItemWeight(int type, float power, float bombs)
    {
        bool needPower = power < MAX_POWER;
        switch (type)
        {
            case ITEM_LIFE: return 100f;
            case ITEM_FULLPWR: return needPower ? 65f : 6f;
            case ITEM_BOMB:
                if (bombs <= 0f) return 95f;
                if (bombs <= 1f) return 80f;
                if (bombs <= 3f) return 60f;
                return 45f;
            case ITEM_PWR_BIG: return needPower ? 38f : 6f;
            case ITEM_PWR_S: return needPower ? 15f : 4f;
            case ITEM_POINT: return needPower ? 12f : 18f;
            case ITEM_CHERRY: return needPower ? 9f : 14f;
            case ITEM_CHERRY_S: return 5f;
            case ITEM_STAR: return 2.5f;
            case ITEM_PT_BULLET: return 2.0f;
            default: return 0f;
        }
    }

    static bool ComputeGoal(float px, float py, float power, float bombs, int difficulty, out float gx, out float gy)
    {
        return ComputeGoal(px, py, power, bombs, difficulty, false, 192f, 120f, out gx, out gy);
    }

    static bool ComputeGoal(float px, float py, float power, float bombs, int difficulty, bool bossOk, out float gx, out float gy)
    {
        return ComputeGoal(px, py, power, bombs, difficulty, bossOk, 192f, 120f, out gx, out gy);
    }

    // Zero-spellcard-knowledge item & POC target selector.
    static bool ComputeGoal(float px, float py, float power, float bombs, int difficulty,
                            bool bossOk, float bossX, float bossY, out float gx, out float gy)
    {
        gx = homeX; gy = homeY;
        goalIsPoc = false;
        goalWeight = 0f;

        int nCol = 0;
        float uncollectedMass = 0f;
        bool highValPresent = false;
        for (int i = 0; i < nItems; i++)
        {
            if (!items[i].onscreen) continue;
            if (items[i].state == STATE_AUTOCOLLECT || items[i].state == STATE_AUTOCOLLECT2) continue;
            float w = ItemWeight(items[i].type, power, bombs);
            if (w <= 0f) continue;
            nCol++;
            uncollectedMass += w;
            if (items[i].type == ITEM_LIFE || items[i].type == ITEM_BOMB
                || (items[i].type == ITEM_FULLPWR && power < MAX_POWER))
                highValPresent = true;
        }
        if (nCol == 0) return false;

        // Safe POC auto-collect line (ItemManager.cpp:152: power >= 128 || difficulty >= 4).
        bool canPoc = (power >= 128f || difficulty >= 4);
        float pocTargetY = pocY - 8f;
        if (canPoc && pocChase && nLzRaw == 0 && nLaserCells == 0)
        {
            bool cleanWavePoc = (!bossOk && nEnemies == 0 && nSoftEnemies == 0 && nBullets < 24
                && (highValPresent || (nBullets == 0 && uncollectedMass >= 3f) || uncollectedMass >= 14f));
            if (cleanWavePoc)
            {
                float pocX = px;
                float loC = minX + 104f, hiC = maxX - 104f;
                if (pocX < loC) pocX = loC;
                if (pocX > hiC) pocX = hiC;
                gx = pocX; gy = pocTargetY;
                goalIsPoc = true;
                goalWeight = uncollectedMass > 90f ? 90f : uncollectedMass;
                return true;
            }

            bool bossPausePoc = (bossOk && nBullets == 0 && nSoftEnemies == 0 && nEnemies <= 1
                && bossY <= 175f && (highValPresent || uncollectedMass >= 28f));
            if (bossPausePoc)
            {
                float loB = minX + 56f, hiB = maxX - 56f;
                float lx = bossX - 105f, rx = bossX + 105f;
                bool lOk = lx >= loB, rOk = rx <= hiB;
                if (lOk || rOk)
                {
                    float pocX = (lOk && rOk)
                        ? ((Math.Abs(px - lx) <= Math.Abs(px - rx)) ? lx : rx)
                        : (lOk ? lx : rx);
                    gx = pocX; gy = pocTargetY;
                    goalIsPoc = true;
                    goalWeight = uncollectedMass > 95f ? 95f : uncollectedMass;
                    return true;
                }
            }
        }

        // Falling-item intercept with local cluster valuation.
        if (canPoc && !highValPresent && nEnemies > 0 && nBullets >= 45) return false;
        float safeCeil = canPoc
            ? (highValPresent ? 185f : 235f)
            : ((nEnemies > 0 || nSoftEnemies > 0 || nBullets >= 20 || nLzRaw > 0) ? 190f : 140f);

        float best = 0f, bestClustW = 0f, bestX = homeX, bestY = homeY;
        for (int i = 0; i < nItems; i++)
        {
            if (!items[i].onscreen) continue;
            if (items[i].state == STATE_AUTOCOLLECT || items[i].state == STATE_AUTOCOLLECT2) continue;
            float w = ItemWeight(items[i].type, power, bombs);
            if (w <= 0f) continue;

            float dx0 = items[i].x - px, dy0 = items[i].y - py;
            float d0 = (float)Math.Sqrt(dx0 * dx0 + dy0 * dy0);
            float tInt = d0 * 0.25f;
            if (tInt < 4f) tInt = 4f; else if (tInt > 18f) tInt = 18f;
            float predY = items[i].y + items[i].vy * tInt + 0.015f * tInt * tInt;
            float maxFallY = items[i].y + 3.0f * tInt;
            if (predY > maxFallY) predY = maxFallY;
            if (predY > maxY + 14f) continue;

            float iy = predY;
            if (iy < safeCeil) iy = safeCeil;
            if (iy > maxY - 18f) iy = maxY - 18f;

            float clustW = w;
            for (int j = 0; j < nItems; j++)
            {
                if (j == i || !items[j].onscreen) continue;
                if (items[j].state == STATE_AUTOCOLLECT || items[j].state == STATE_AUTOCOLLECT2) continue;
                if (Math.Abs(items[j].x - items[i].x) <= 44f && Math.Abs(items[j].y - items[i].y) <= 48f)
                    clustW += ItemWeight(items[j].type, power, bombs) * 0.65f;
            }
            float capW = w * 3.5f;
            if (capW > 120f) capW = 120f;
            if (clustW > capW) clustW = capW;

            float dx = items[i].x - px, dy = iy - py;
            float d = (float)Math.Sqrt(dx * dx + dy * dy);
            float v = clustW / (d + 45f);
            if (items[i].y > py + 20f) v *= 0.28f;
            else if (items[i].y >= 260f && items[i].y <= 405f) v *= 1.25f;

            if (v > best) { best = v; bestClustW = clustW; bestX = items[i].x; bestY = iy; }
        }
        if (best <= 0f) return false;
        gx = bestX; gy = bestY;
        if (gx < minX + 24f) gx = minX + 24f;
        if (gx > maxX - 24f) gx = maxX - 24f;
        if (gy < pocTargetY) gy = pocTargetY;
        if (gy > maxY - 18f) gy = maxY - 18f;
        goalWeight = bestClustW;
        return true;
    }

    // Smallest Chebyshev AABB gap between the player killbox at (x, y) and any hazard.
    static float Clearance(float x, float y, float cap)
    {
        float best = cap;
        for (int i = 0; i < nBullets; i++)
        {
            float gx = Math.Max(Math.Abs(bullets[i].x - x) - (bullets[i].hw + pHalf), 0f);
            float gy = Math.Max(Math.Abs(bullets[i].y - y) - (bullets[i].hh + pHalf), 0f);
            float g = gx > gy ? gx : gy;
            if (g < best) best = g;
        }
        for (int i = 0; i < nEnemies; i++)
        {
            float gx = Math.Max(Math.Abs(enemies[i].x - x) - (enemies[i].hw + pHalf), 0f);
            float gy = Math.Max(Math.Abs(enemies[i].y - y) - (enemies[i].hh + pHalf), 0f);
            float g = gx > gy ? gx : gy;
            if (g < best) best = g;
        }
        for (int i = 0; i < nLaserCells; i++)
        {
            float gx = Math.Max(Math.Abs(laserCells[i].x - x) - (laserCells[i].hw + pHalf), 0f);
            float gy = Math.Max(Math.Abs(laserCells[i].y - y) - (laserCells[i].hh + pHalf), 0f);
            float g = gx > gy ? gx : gy;
            if (g < best) best = g;
        }
        return best;
    }

    // Exact TH07 player kinematics (Player.cpp:1390-1409):
    // apply per-axis velocity (scaled during bombs), then clamp X and Y independently.
    static void LexStep(float pvx, float pvy, float full, float px, float py, out float nx, out float ny)
    {
        if (hProc != IntPtr.Zero)
        {
            pvx *= bombMulX;
            pvy *= bombMulY;
        }
        float ax = px + pvx;
        float ay = py + pvy;
        if (ax < minX) ax = minX; else if (ax > maxX) ax = maxX;
        if (ay < minY) ay = minY; else if (ay > maxY) ay = maxY;
        nx = ax; ny = ay;
    }

    // Lightweight 9-direction target steering used only when the screen has zero hazards.
    static int PickFreeMoveDir(float px, float py, float tgtX, float tgtY, float spd, float sdg)
    {
        int bestDir = 0;
        float bestDist = float.MaxValue;
        for (int d = 0; d < 9; d++)
        {
            float pvx = DDIA[d] ? DSIGNX[d] * sdg : DIRX[d] * spd;
            float pvy = DDIA[d] ? DSIGNY[d] * sdg : DIRY[d] * spd;
            float nx, ny;
            LexStep(pvx, pvy, spd, px, py, out nx, out ny);
            float dx = nx - tgtX, dy = ny - tgtY;
            float dist = dx * dx + dy * dy;
            if (dist < bestDist) { bestDist = dist; bestDir = d; }
        }
        return bestDir;
    }
}
