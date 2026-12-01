/*  consoleKainosKiwiWindow.cs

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
using System.Drawing;
using System.Windows.Forms;

namespace Thetis
{
    // The KIWI tab in its own window, for Classic (GitHub #121, Discussion #54): the menu bar's Kiwi opens it. The same
    // controls as the Kainos layout's tab, moved into the window while it's open and back to the column when it
    // closes or the layout goes to Kainos. Closing the window leaves the Kiwi playing, as hiding the tab does; Stop
    // ends it.
    public partial class Console
    {
        private Form _kiwiWindow;
        private Panel _kiwiWindowBody;
        private ToolStripMenuItem _kiwiClassicItem;

        internal bool KiwiWindowOpen { get { return _kiwiWindow != null && !_kiwiWindow.IsDisposed && _kiwiWindow.Visible; } }

        internal void KiwiWindowToggle()
        {
            if (KiwiWindowOpen) KiwiWindowClose(); else KiwiWindowShow();
        }

        internal void KiwiWindowShow()
        {
            kiwiMake();
            if (_kiwiWindow == null || _kiwiWindow.IsDisposed)
            {
                _kiwiWindow = new Form
                {
                    Text = "Kiwi",
                    Owner = this,
                    ShowInTaskbar = false,
                    StartPosition = FormStartPosition.Manual,
                    BackColor = KainosUI.Surface,
                    Size = new Size(KainosUI.S(380), KainosUI.S(640)),
                    MinimumSize = new Size(KainosUI.S(320), KainosUI.S(300)),
                    Location = new Point(Left + 80, Top + 80),
                    Icon = Icon,
                };
                _kiwiWindowBody = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = KainosUI.Surface };
                _kiwiWindow.Controls.Add(_kiwiWindowBody);
                _kiwiWindow.FormClosing += (s, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; KiwiWindowClose(); } };
                _kiwiWindowBody.Resize += (s, e) => kiwiWindowArrange();
            }
            foreach (Control c in kiwiControls)
            {
                if (c.Parent != _kiwiWindowBody) _kiwiWindowBody.Controls.Add(c);
                c.Visible = true;
            }
            if (!_kiwiWindow.Visible) _kiwiWindow.Show(this);
            _kiwiWindow.Activate();
            kiwiWindowArrange();
            if (_kiwiAll.Count == 0 && !_kiwiLoading) kiwiRefresh();
        }

        internal void KiwiWindowClose()
        {
            if (_kiwiWindow == null || _kiwiWindow.IsDisposed) return;
            _kiwiWindow.Hide();
            if (_kainosColumn != null && _kiwiMade)
            {
                foreach (Control c in kiwiControls) if (c.Parent != _kainosColumn.Viewport) _kainosColumn.Viewport.Controls.Add(c);
                if (_kainosLayout) positionKainosColumn();
            }
        }

        private bool _kiwiWindowArranging;
        private void kiwiWindowArrange()
        {
            if (!KiwiWindowOpen || !_kiwiMade || _kiwiWindowArranging) return;
            _kiwiWindowArranging = true;
            try
            {
                int pad = KainosUI.S(10);
                int w = Math.Max(KainosUI.S(200), _kiwiWindowBody.ClientSize.Width - pad * 2 - SystemInformation.VerticalScrollBarWidth);
                int h = kiwiMeasure(w);
                Point o = _kiwiWindowBody.AutoScrollPosition;       // negative while scrolled
                kiwiArrange(new Rectangle(pad + o.X, pad + o.Y, w, h));
                _kiwiWindowBody.AutoScrollMinSize = new Size(0, h + pad * 2);
            }
            finally { _kiwiWindowArranging = false; }
        }

        // Classic's menu bar: Kiwi (ticked while the window is open or a Kiwi is playing)
        private void kiwiClassicItemCreate()
        {
            if (_kiwiClassicItem != null) return;
            _kiwiClassicItem = new ToolStripMenuItem("Kiwi")
            {
                Name = "kainosKiwiClassicItem",
                ToolTipText = "KiwiSDR receivers: listen to one, following your VFO (the Kainos layout's KIWI tab, in its own window).",
                ForeColor = cWXToolStripMenuItem.ForeColor,
                Visible = false,
            };
            _kiwiClassicItem.Click += (s, e) => KiwiWindowToggle();
            menuStrip1.Items.Insert(menuStrip1.Items.IndexOf(_kainosModesMenu) + 1, _kiwiClassicItem);
        }
    }
}
