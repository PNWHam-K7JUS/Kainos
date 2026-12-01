/*  consoleKainosMenuHide.cs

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
using System.Linq;
using System.Windows.Forms;

namespace Thetis
{
    // GitHub #47 (N2FI): Setup > Appearance > Kainos > "Hide the menu bar until the pointer is at the top". In the Kainos
    // layout the menu bar is hidden and everything moves up into its room; pointing at the console's top edge (or
    // holding Alt) shows it over the panadapter, without moving anything, until the pointer leaves it and no menu is
    // open. Classic always has its menu bar.
    public partial class Console
    {
        private bool _kainosMenuAutoHide;
        private Timer _kainosMenuTimer;
        private DateTime _kainosMenuAway = DateTime.MaxValue;

        public bool KainosMenuAutoHide
        {
            get { return _kainosMenuAutoHide; }
            set
            {
                if (_kainosMenuAutoHide == value) return;
                _kainosMenuAutoHide = value;
                kainosMenuHideApply();
            }
        }

        private bool kainosMenuHiding { get { return _kainosMenuAutoHide && _kainosLayout && !collapsedDisplay; } }

        // the top of the Kainos layout's room: under the menu bar, or the window's top while it's auto-hidden
        private int kainosMenuBottom { get { return kainosMenuHiding ? 0 : menuStrip1.Bottom; } }

        // on a change of the setting or of the layout (applyKainosTheme)
        internal void kainosMenuHideApply()
        {
            if (kainosMenuHiding)
            {
                if (_kainosMenuTimer == null)
                {
                    _kainosMenuTimer = new Timer { Interval = 80 };
                    _kainosMenuTimer.Tick += (s, e) => kainosMenuTick();
                }
                menuStrip1.Visible = false;
                _kainosMenuTimer.Start();
            }
            else
            {
                if (_kainosMenuTimer != null) _kainosMenuTimer.Stop();
                if (!menuStrip1.Visible) menuStrip1.Visible = true;
            }
            _kainosMenuAway = DateTime.MaxValue;
            if (_kainosLayout) positionKainosDock();        // and the column and the panadapter
        }

        private void kainosMenuTick()
        {
            if (!kainosMenuHiding) { kainosMenuHideApply(); return; }
            if (WindowState == FormWindowState.Minimized) return;
            System.Drawing.Point p = PointToClient(Cursor.Position);
            bool inside = p.X >= 0 && p.X < ClientSize.Width;
            bool menuOpen = menuStrip1.Items.OfType<ToolStripMenuItem>().Any(i => i.DropDown != null && i.DropDown.Visible);
            bool wanted = (inside && p.Y >= -2 && p.Y < KainosUI.S(8) && ContainsFocus)
                       || (Control.ModifierKeys == Keys.Alt && ContainsFocus);
            if (!menuStrip1.Visible)
            {
                if (!wanted) return;
                menuStrip1.Visible = true;
                menuStrip1.BringToFront();      // over the panadapter: nothing moves
                _kainosMenuAway = DateTime.MaxValue;
                return;
            }
            bool over = inside && p.Y >= -2 && p.Y < menuStrip1.Bottom + KainosUI.S(6);
            if (over || menuOpen || wanted || menuStrip1.Focused) { _kainosMenuAway = DateTime.MaxValue; return; }
            if (_kainosMenuAway == DateTime.MaxValue) { _kainosMenuAway = DateTime.Now; return; }
            if ((DateTime.Now - _kainosMenuAway).TotalMilliseconds >= 450)
            {
                menuStrip1.Visible = false;
                _kainosMenuAway = DateTime.MaxValue;
            }
        }
    }
}
