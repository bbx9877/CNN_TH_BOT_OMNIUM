using System;
using System.Threading;

// ---------------------------------------------------------------------------------------
// InputDriver.cs: Live keyboard / memory-mailbox / lockstep-sandbox input writer, plus
// the committed command history ring that models TH07's 2-frame input pipeline latency.
// ---------------------------------------------------------------------------------------
partial class Bot
{
    static void KeyEvent(byte vk, byte scan, bool down, bool ext)
    {
        if (sandboxMode || memInputAddr != 0) return;
        uint f = down ? 0u : KEYUP;
        if (ext) f |= EXT;
        keybd_event(vk, scan, f, IntPtr.Zero);
    }

    static void PushInput()
    {
        if (!sandboxMode && memInputAddr == 0) return;
        int m = 0;
        if (kZ) m |= 0x001;
        if (bombHold > 0) m |= 0x002;
        if (kShift) m |= 0x004;
        if (kUp) m |= 0x010;
        if (kDown) m |= 0x020;
        if (kLeft) m |= 0x040;
        if (kRight) m |= 0x080;
        if (kSkip) m |= 0x100;

        lastMask = m;
        pushCount++;
        if ((m & 0x001) == 0) zOffPush++;
        if (m == 0) zeroPush++;

        if (!sandboxMode)
        {
            byte[] b = new byte[2];
            b[0] = (byte)(m & 0xFF);
            b[1] = (byte)((m >> 8) & 0xFF);
            IntPtr w;
            WriteProcessMemory(hProc, (IntPtr)memInputAddr, b, 2, out w);
            if (gameInputAddr != 0 && giLive)
            {
                WriteProcessMemory(hProc, (IntPtr)gameInputAddr, b, 2, out w);
                giWrites++;
            }
            uint rb = ReadU32((uint)memInputAddr);
            if ((rb & 0xFFFFu) != (uint)(m & 0xFFFF)) mbMismatch++;
        }
        if (bombHold > 0) bombHold--;
    }

    static void SetDir(bool left, bool right, bool up, bool down)
    {
        if (left != kLeft) { KeyEvent(VK_LEFT, 0x4B, left, true); kLeft = left; }
        if (right != kRight) { KeyEvent(VK_RIGHT, 0x4D, right, true); kRight = right; }
        if (up != kUp) { KeyEvent(VK_UP, 0x48, up, true); kUp = up; }
        if (down != kDown) { KeyEvent(VK_DOWN, 0x50, down, true); kDown = down; }
    }

    static void SetShift(bool v)
    {
        if (v != kShift) { KeyEvent(VK_SHIFT, 0x2A, v, false); kShift = v; }
    }

    static void SetZ(bool v)
    {
        if (v != kZ) { KeyEvent(VK_Z, 0x2C, v, false); kZ = v; }
    }

    static void TapX()
    {
        if (sandboxMode || memInputAddr != 0) { bombHold = 5; return; }
        KeyEvent(VK_X, 0x2D, true, false);
        Thread.Sleep(18);
        KeyEvent(VK_X, 0x2D, false, false);
    }

    // Populate the fixed action-delay prefix so the planner knows which already-issued
    // commands are still in TH07's input buffer (Prio 0 -> Prio 16 -> Prio 8).
    static void PopulateDelayPrefix()
    {
        lexPre = lexPreOnline < 0 ? 0 : (lexPreOnline > 3 ? 3 : lexPreOnline);
        for (int q = 0; q < 4; q++)
        {
            if (q < lexPre && lexWrN >= (lexPre - q))
            {
                int hIdx = (lexWrN - (lexPre - q)) & 7;
                lexPreD[q] = lexWrD[hIdx];
                lexPreF[q] = lexWrF[hIdx] ? 1 : 0;
            }
            else
            {
                lexPreD[q] = -1;
                lexPreF[q] = 0;
            }
        }
    }

    static void RecordCommandHistory(int dir, bool focus)
    {
        int hIdx = lexWrN & 7;
        lexWrD[hIdx] = dir;
        lexWrF[hIdx] = focus;
        lexWrN++;
    }
}
