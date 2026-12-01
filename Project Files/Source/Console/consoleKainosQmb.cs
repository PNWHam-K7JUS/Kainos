/*  consoleKainosQmb.cs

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
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace Thetis
{
    // Quick memory as a bank of five (GitHub Discussion #123): SAVE puts VFO A's frequency, mode and filter at the top,
    // pushing the oldest out once there are five (saving a frequency already in the bank moves it to the top instead of
    // keeping it twice); RESTORE steps through them, newest first, round and round. Right-click the box or RESTORE for
    // the list, to recall one directly or clear the bank. The C / V keys, CAT and MIDI go through the same SAVE /
    // RESTORE, so they use the bank too. Kept in Setup's database (txtKainosQmb).
    public partial class Console
    {
        private class KainosQmbSlot
        {
            public double Freq;
            public DSPMode Mode;
            public Filter Filter;
            public int Low, High;
        }

        private const int KainosQmbSize = 5;
        private readonly List<KainosQmbSlot> _qmb = new List<KainosQmbSlot>();     // newest first
        private int _qmbAt = -1;            // the slot RESTORE last recalled (-1: none since the last SAVE)
        public string KainosQmbSettings = "";
        private ContextMenuStrip _qmbMenu;

        private void kainosQmbSave()
        {
            KainosQmbSlot s = new KainosQmbSlot
            {
                Freq = VFOAFreq,
                Mode = RX1DSPMode,
                Filter = RX1Filter,
                Low = RX1FilterLow,
                High = RX1FilterHigh,
            };
            _qmb.RemoveAll(o => Math.Abs(o.Freq - s.Freq) < 0.0000005);
            _qmb.Insert(0, s);
            while (_qmb.Count > KainosQmbSize) _qmb.RemoveAt(_qmb.Count - 1);
            _qmbAt = 0;

            // Thetis's own single quick memory, as before
            txtMemoryQuick.Text = txtVFOAFreq.Text;
            quick_save_mode = s.Mode;
            quick_save_filter = s.Filter;
            kainosQmbShow();
            kainosQmbStore();
        }

        private void kainosQmbRestore()
        {
            if (_qmb.Count == 0)
            {
                // nothing in the bank yet (settings from before it): Thetis's one
                RX1DSPMode = quick_save_mode;
                VFOAFreq = freqFromString(txtMemoryQuick.Text);
                RX1Filter = quick_save_filter;
                return;
            }
            // the first RESTORE after a SAVE goes to the next older one: the newest is where you just were
            _qmbAt = _qmb.Count == 1 ? 0 : (_qmbAt + 1) % _qmb.Count;
            kainosQmbRecall(_qmbAt);
        }

        private void kainosQmbRecall(int i)
        {
            if (i < 0 || i >= _qmb.Count) return;
            KainosQmbSlot s = _qmb[i];
            _qmbAt = i;
            RX1DSPMode = s.Mode;
            VFOAFreq = s.Freq;
            RX1Filter = s.Filter;
            if ((s.Filter == Filter.VAR1 || s.Filter == Filter.VAR2) && s.High > s.Low) UpdateRX1Filters(s.Low, s.High);
            txtMemoryQuick.Text = s.Freq.ToString("f6");
            kainosQmbShow();
        }

        // which slot is showing: the Kainos caption ("Quick mem 2/5") and the box's tooltip in both layouts
        private void kainosQmbShow()
        {
            string where = _qmb.Count == 0 ? "" : string.Format("{0}/{1}", Math.Max(0, _qmbAt) + 1, _qmb.Count);
            if (_kainosSyncCaps != null) _kainosSyncCaps[2].Text = _qmb.Count == 0 ? "Quick memory" : "Quick mem " + where;
            if (toolTip1 != null)
            {
                string tip = "Quick memory: SAVE keeps VFO A's frequency, mode and filter (up to " + KainosQmbSize + ", newest first);\r\n" +
                    "RESTORE steps through them. Right-click for the list.";
                toolTip1.SetToolTip(txtMemoryQuick, tip);
                toolTip1.SetToolTip(btnMemoryQuickRestore, tip);
            }
        }

        private void kainosQmbStore()
        {
            KainosQmbSettings = string.Join("|", _qmb.Select(s => string.Format(CultureInfo.InvariantCulture, "{0:f6},{1},{2},{3},{4}",
                s.Freq, (int)s.Mode, (int)s.Filter, s.Low, s.High)));
            KainosRaiseSettingsChanged();
        }

        internal void KainosQmbLoad()
        {
            _qmb.Clear();
            foreach (string one in (KainosQmbSettings ?? "").Split('|'))
            {
                string[] p = one.Split(',');
                double f;
                int m, fl, lo, hi;
                if (p.Length != 5 ||
                    !double.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out f) ||
                    !int.TryParse(p[1], out m) || !int.TryParse(p[2], out fl) ||
                    !int.TryParse(p[3], out lo) || !int.TryParse(p[4], out hi)) continue;
                if (f <= 0 || m < 0 || m >= (int)DSPMode.LAST || fl < 0 || fl >= (int)Filter.NONE) continue;
                _qmb.Add(new KainosQmbSlot { Freq = f, Mode = (DSPMode)m, Filter = (Filter)fl, Low = lo, High = hi });
                if (_qmb.Count == KainosQmbSize) break;
            }
            if (_qmbAt >= _qmb.Count) _qmbAt = -1;      // reloaded with Setup's other settings: keep the place
            if (_qmbMenu == null)
            {
                _qmbMenu = new ContextMenuStrip();
                _qmbMenu.Opening += (s, e) => kainosQmbMenuFill();
                txtMemoryQuick.ContextMenuStrip = _qmbMenu;
                btnMemoryQuickRestore.ContextMenuStrip = _qmbMenu;
                btnMemoryQuickSave.ContextMenuStrip = _qmbMenu;
            }
            kainosQmbShow();
        }

        private void kainosQmbMenuFill()
        {
            _qmbMenu.Items.Clear();
            if (_qmb.Count == 0)
            {
                _qmbMenu.Items.Add(new ToolStripMenuItem("Quick memory is empty: SAVE adds VFO A") { Enabled = false });
                return;
            }
            for (int i = 0; i < _qmb.Count; i++)
            {
                KainosQmbSlot s = _qmb[i];
                int n = i;
                string text = string.Format(CultureInfo.InvariantCulture, "{0}   {1:0.000000} MHz   {2}{3}", i + 1, s.Freq, s.Mode,
                    s.Filter == Filter.VAR1 || s.Filter == Filter.VAR2 ? string.Format("   {0}..{1}", s.Low, s.High) : "");
                ToolStripMenuItem item = new ToolStripMenuItem(text) { Checked = i == _qmbAt };
                item.Click += (o, e) => kainosQmbRecall(n);
                _qmbMenu.Items.Add(item);
            }
            _qmbMenu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem clear = new ToolStripMenuItem("Clear quick memory");
            clear.Click += (o, e) =>
            {
                _qmb.Clear();
                _qmbAt = -1;
                kainosQmbShow();
                kainosQmbStore();
            };
            _qmbMenu.Items.Add(clear);
        }
    }
}
