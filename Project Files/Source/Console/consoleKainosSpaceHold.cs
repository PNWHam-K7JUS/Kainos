/*  consoleKainosSpaceHold.cs

This file is part of Kainos, a program that implements a Software Defined Radio.

Copyright (C) 2026 Justin Cron, K7JUS

This program is free software; you can redistribute it and/or modify it under the terms of the GNU General Public
License as published by the Free Software Foundation; either version 2 of the License, or (at your option) any later
version.

This program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied
warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the GNU General Public License for more details.

You should have received a copy of the GNU General Public License along with this program; if not, write to the Free
Software Foundation, Inc., 51 Franklin Street, Fifth Floor, Boston, MA  02110-1301, USA.
*/

using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Thetis
{
    // Hold-to-talk on the spacebar (GitHub #122): with Setup > Keyboard > SpaceBar Control on PTT/MOX and "Hold to talk"
    // ticked, holding the spacebar transmits and letting go stops. The key's auto-repeat is ignored, so holding it no
    // longer toggles MOX on and off. Off by default.
    //
    // Safety: a key-up can go missing (another window takes the focus while the key is held, a remote desktop drops it),
    // so TX also stops when Kainos loses the focus, and a 100 ms check stops it if Windows says the spacebar is no
    // longer down. Only TX the spacebar started is stopped.
    public partial class Console
    {
        public bool KainosSpaceHold { get; set; }

        private bool _kainosSpaceHeld;
        private Timer _kainosSpaceTimer;

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);
        private const int VK_SPACE = 0x20;

        // from Console_KeyDown's spacebar PTT branch; true when hold-to-talk dealt with the key
        private bool kainosSpaceHoldDown(KeyEventArgs e)
        {
            if (!KainosSpaceHold) return false;
            e.Handled = true;
            e.SuppressKeyPress = true;
            if (_kainosSpaceHeld || chkMOX.Checked) return true;        // auto-repeat, or already transmitting another way

            _current_ptt_mode = PTTMode.SPACE;
            chkMOX.Checked = true;
            if (!chkMOX.Checked) return true;       // MOX refused (out of band, no power, ...)
            _kainosSpaceHeld = true;
            if (!(ARP.IsBusy && BypassVACWhenPlayingWAV) && chkVAC1.Checked && allow_space_bypass) Audio.VACBypass = true;

            if (_kainosSpaceTimer == null)
            {
                _kainosSpaceTimer = new Timer { Interval = 100 };
                _kainosSpaceTimer.Tick += (s, a) =>
                {
                    if (!_kainosSpaceHeld) { _kainosSpaceTimer.Stop(); return; }
                    if (!chkMOX.Checked) { _kainosSpaceHeld = false; _kainosSpaceTimer.Stop(); return; }       // stopped some other way
                    if ((GetAsyncKeyState(VK_SPACE) & 0x8000) == 0) kainosSpaceHoldRelease();       // the key-up went missing
                };
            }
            _kainosSpaceTimer.Start();
            return true;
        }

        // the spacebar's key-up (Console_KeyUp), Kainos losing the focus (Console_Deactivate), or the check above
        private void kainosSpaceHoldRelease()
        {
            if (!_kainosSpaceHeld) return;
            _kainosSpaceHeld = false;
            if (_kainosSpaceTimer != null) _kainosSpaceTimer.Stop();
            if (chkMOX.Checked && _current_ptt_mode == PTTMode.SPACE) chkMOX.Checked = false;
            if (!(ARP.IsBusy && BypassVACWhenPlayingWAV) && chkVAC1.Checked && Audio.VACBypass) Audio.VACBypass = false;
        }
    }
}
