/*  consoleKainosFlag.cs

This file is part of Kainos, a program that implements a Software-Defined Radio.
Kainos is based on Thetis : https://github.com/ramdor/Thetis

Copyright (C) 2026 Justin Cron K7JUS

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program.  If not, see <https://www.gnu.org/licenses/>.
*/

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Thetis
{
    // Kainos layout, stage 4: the slice flags (SmartSDR's). A panel on the panadapter beside each VFO line (A on
    // RX1; B on RX2 when the display is split): the VFO's letter, antenna, filter width, active DSP, TX, the mode and
    // the frequency (the mouse wheel over a digit tunes by that digit), and a row of tabs - AUDIO, DSP, MODE,
    // RIT/XIT, VAC, FREEDV - each opening a drawer of controls under the flag.
    //
    // The panadapter is drawn by DirectX into pnlDisplay's window, and in Thetis's "flip" present mode that covers
    // any control placed over it, so each flag is its own small window owned by the console (it stays with the
    // console, never takes the keyboard focus, and draws on top whatever the present mode). It follows its VFO with
    // Thetis's own frequency-to-pixel conversion (HzToPixel, which allows for CTUN, RIT, zoom and pan) on a timer.
    public partial class Console
    {
        private KainosFlagForm _kainosFlagA, _kainosFlagB;
        private Timer _kainosFlagTimer;

        private void kainosFlagOn()
        {
            if (_kainosFlagA == null)
            {
                _kainosFlagA = new KainosFlagForm(this, 1);
                _kainosFlagB = new KainosFlagForm(this, 2);
                foreach (KainosFlagForm f in new[] { _kainosFlagA, _kainosFlagB })
                {
                    int rx = f == _kainosFlagA ? 1 : 2;
                    f.View.DragMoved += (dx, dy) => kainosFlagDrag(rx, dx, dy);
                    f.View.DragEnded += () => { _kainosFlagSideways[rx] = 0; KainosSettingsChanged?.Invoke(this, EventArgs.Empty); };
                    f.View.DragReset += () => { _kainosFlagDrop[rx] = 0; kainosUnpin(rx); };
                    f.View.PinClicked += () => kainosUnpin(rx);
                    f.View.BadgeClicked += () => { f.SetCompact(!f.View.Compact); placeKainosFlags(); KainosSettingsChanged?.Invoke(this, EventArgs.Empty); };
                    f.SetCompact(_kainosCompact[rx]);         // as saved
                }
                _kainosFlagTimer = new Timer { Interval = 80 };
                _kainosFlagTimer.Tick += (s, e) => placeKainosFlags();
                Move += (s, e) => placeKainosFlags();
                Resize += (s, e) => placeKainosFlags();
            }
            _kainosFlagTimer.Start();
            placeKainosFlags();
        }

        private void kainosFlagOff()
        {
            if (_kainosFlagTimer != null) _kainosFlagTimer.Stop();
            if (_kainosFlagA != null) _kainosFlagA.Hide();
            if (_kainosFlagB != null) _kainosFlagB.Hide();
        }

        private void placeKainosFlags()
        {
            if (_kainosFlagA == null) return;
            bool layout = _kainosLayout && _kainosPartsOn && WindowState != FormWindowState.Minimized && Visible
                          && pnlDisplay.Visible && pnlDisplay.Width > 100 && pnlDisplay.Height > 60 && !collapsedDisplay;
            bool split = RX2Enabled && Display.SplitDisplay;

            int panH = split ? pnlDisplay.Height / 2 : pnlDisplay.Height;
            placeKainosFlag(_kainosFlagA, 1, layout, () => HzToPixel((float)((VFOAFreq - CentreFrequency) * 1e6)), 0, panH);
            if (KainosSplitB)
                // split (or quick split) without RX2: VFO B is the transmit frequency, on RX1's panadapter (issue #1)
                placeKainosFlag(_kainosFlagB, 2, layout, () => HzToPixel((float)((VFOBFreq - CentreFrequency) * 1e6)), 0, panH);
            else
                placeKainosFlag(_kainosFlagB, 2, layout && split, () => HzToPixel((float)((VFOBFreq - CentreRX2Frequency) * 1e6), 2), pnlDisplay.Height / 2, panH);
            if (_kainosVfoA != null) { _kainosVfoA.Invalidate(); _kainosVfoB.Invalidate(); }
            foreach (Control d in _kainosVfoDrawer) if (d != null) d.Invalidate(true);
            kainosProfileDropCheck();
        }

        // How far each flag (rx 1, 2) has been dragged down from the top of its panadapter, in unscaled pixels, so the
        // spots, TCI flags and skimmer markers drawn along the top can be seen (GitHub issue #2). Double-click the flag's
        // face to put it back. Saved with the settings (KainosFlagSettings).
        private readonly float[] _kainosFlagDrop = new float[3];
        private readonly float[] _kainosFlagMaxDrop = { 0, float.MaxValue, float.MaxValue };

        // Pinned flags (GitHub #11): dragged sideways, a flag stays where it's dropped instead of following its VFO, at
        // (x, y) as fractions of the room on its panadapter (NaN: not pinned, it follows its VFO). The pin mark on the
        // flag, or a double-click on its face, puts it back on its VFO.
        private readonly PointF[] _kainosFlagPin = { new PointF(float.NaN, 0), new PointF(float.NaN, 0), new PointF(float.NaN, 0) };
        private readonly int[] _kainosFlagSideways = new int[3];        // sideways movement in this drag, before it pins
        internal bool KainosFlagPinned(int rx) { return !float.IsNaN(_kainosFlagPin[rx].X); }

        private void kainosUnpin(int rx)
        {
            _kainosFlagPin[rx] = new PointF(float.NaN, 0);
            placeKainosFlags();
            KainosSettingsChanged?.Invoke(this, EventArgs.Empty);
        }

        // flags shrunk to one line (a click on the letter: SmartSDR's way; GitHub #4)
        private readonly bool[] _kainosCompact = new bool[3];
        internal void KainosFlagCompacted(int rx, bool compact) { _kainosCompact[rx] = compact; }

        // how solid the flags are while the mouse isn't over them (Setup > Appearance > Kainos); solid while it is.
        // 0: the flags are off, the right column's VFO tab has them instead, with their tabs and drawers (Pierre's request)
        private double _kainosFlagOpacity = 0.75;
        internal double KainosFlagOpacity
        {
            get { return _kainosFlagOpacity; }
            set
            {
                bool wasOff = _kainosFlagOpacity <= 0;
                _kainosFlagOpacity = value;
                if (wasOff != (value <= 0)) kainosVfoTabsChanged();
            }
        }

        internal string KainosFlagSettings
        {
            // "dropA;dropB;compactA;compactB;pinA;pinB" (pin: "x,y" fractions, or empty)
            get
            {
                Func<int, string> pin = rx => KainosFlagPinned(rx) ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.0000},{1:0.0000}", _kainosFlagPin[rx].X, _kainosFlagPin[rx].Y) : "";
                return string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0};{1:0};{2};{3};{4};{5}", _kainosFlagDrop[1], _kainosFlagDrop[2],
                                     _kainosCompact[1] ? 1 : 0, _kainosCompact[2] ? 1 : 0, pin(1), pin(2));
            }
            set
            {
                string[] p = (value ?? "").Split(';');
                for (int i = 0; i < 2; i++)
                {
                    float d;
                    _kainosFlagDrop[i + 1] = i < p.Length && float.TryParse(p[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d) ? Math.Max(0, d) : 0;
                    _kainosCompact[i + 1] = p.Length > i + 2 && p[i + 2] == "1";
                    _kainosFlagPin[i + 1] = new PointF(float.NaN, 0);
                    string[] xy = p.Length > i + 4 ? p[i + 4].Split(',') : new string[0];
                    float px, py;
                    if (xy.Length == 2 && float.TryParse(xy[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out px)
                        && float.TryParse(xy[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out py))
                        _kainosFlagPin[i + 1] = new PointF(Math.Max(0, Math.Min(1, px)), Math.Max(0, Math.Min(1, py)));
                }
                if (_kainosFlagA != null) { _kainosFlagA.SetCompact(_kainosCompact[1]); _kainosFlagB.SetCompact(_kainosCompact[2]); }
                placeKainosFlags();
            }
        }

        // the room a flag has on its panadapter (screen pixels), for the pinned fractions
        private readonly SizeF[] _kainosFlagRoom = new SizeF[3];
        private readonly Point[] _kainosFlagAt = new Point[3];          // its last place, in pnlDisplay's pixels from the room's corner

        private void kainosFlagDrag(int rx, int dx, int dy)
        {
            if (!KainosFlagPinned(rx))
            {
                // up and down follows the VFO as before; a sideways pull (beyond a little wobble) pins it where it is
                _kainosFlagSideways[rx] += dx;
                if (Math.Abs(_kainosFlagSideways[rx]) > KainosUI.S(16))
                {
                    SizeF room = _kainosFlagRoom[rx];
                    Point at = _kainosFlagAt[rx];
                    _kainosFlagPin[rx] = new PointF(room.Width > 0 ? Math.Max(0, Math.Min(1, (at.X + _kainosFlagSideways[rx]) / room.Width)) : 0,
                                                    room.Height > 0 ? Math.Max(0, Math.Min(1, at.Y / room.Height)) : 0);
                }
                else
                {
                    _kainosFlagDrop[rx] = Math.Max(0, Math.Min(_kainosFlagMaxDrop[rx], _kainosFlagDrop[rx] + dy / KainosUI.Scale));
                    placeKainosFlags();
                    return;
                }
            }
            else
            {
                SizeF room = _kainosFlagRoom[rx];
                PointF p = _kainosFlagPin[rx];
                _kainosFlagPin[rx] = new PointF(room.Width > 0 ? Math.Max(0, Math.Min(1, p.X + dx / room.Width)) : 0,
                                                room.Height > 0 ? Math.Max(0, Math.Min(1, p.Y + dy / room.Height)) : 0);
            }
            placeKainosFlags();
        }

        private void placeKainosFlag(KainosFlagForm flag, int rx, bool show, Func<int> vfoX, int panTop, int panH)
        {
            int x = 0;
            bool pinned = KainosFlagPinned(rx);
            if (KainosFlagOpacity <= 0) show = false;                 // flags off: the VFO tab has them
            if (show)
            {
                try { x = vfoX(); } catch { show = false; }
                if (!pinned && (x < 0 || x > pnlDisplay.Width)) show = false;      // the VFO is off its panadapter (a pinned flag stays)
            }
            if (!show)
            {
                if (flag.Visible) flag.Hide();
                return;
            }

            // hang the flag to the left of the line, or to the right when there's no room on the left
            flag.FitToScale();
            Size size = flag.PreferredSize2();
            int gap = KainosUI.S(6);
            int left = x - gap - size.Width;
            if (left < 2) left = x + gap;
            left = Math.Max(2, Math.Min(left, pnlDisplay.Width - size.Width - 2));
            int top = panTop + KainosUI.S(26);                    // below the frequency scale
            int maxDrop = Math.Max(0, panH - KainosUI.S(26) - size.Height - 2);
            _kainosFlagMaxDrop[rx] = maxDrop / KainosUI.Scale;
            top += Math.Min(maxDrop, KainosUI.S((int)_kainosFlagDrop[rx]));      // dragged down by the user
            int roomW = Math.Max(0, pnlDisplay.Width - size.Width - 4);
            _kainosFlagRoom[rx] = new SizeF(roomW, maxDrop);
            if (pinned)
            {
                left = 2 + (int)Math.Round(_kainosFlagPin[rx].X * roomW);
                top = panTop + KainosUI.S(26) + (int)Math.Round(_kainosFlagPin[rx].Y * maxDrop);
            }
            _kainosFlagAt[rx] = new Point(left - 2, top - panTop - KainosUI.S(26));
            flag.View.Pinned = pinned;
            Point screen = pnlDisplay.PointToScreen(new Point(left, top));
            Rectangle want = new Rectangle(screen, size);
            if (flag.Bounds != want) flag.Bounds = want;
            if (!flag.Visible) flag.Show(this);
            // see-through while the mouse isn't over it (the spots behind it show), solid while it is, while a tab's
            // drawer is open and while typing a frequency
            double solid = KainosFlagOpacity >= 1 ? 1.0
                        : flag.Bounds.Contains(Cursor.Position) || flag.DrawerOpen || flag.ContainsFocus || flag.View.Dragging ? 0.99 : KainosFlagOpacity;
            if (Math.Abs(flag.Opacity - solid) > 0.001) flag.Opacity = solid;
            flag.View.Invalidate();
            flag.RefreshDrawer();
        }

        // ---- what the flags show (rx 1 or 2) ----

        private Control kainosFilterPanel(int rx) { return rx == 1 ? (Control)panelFilter : panelRX2Filter; }

        internal string KainosFilterText(int rx)
        {
            if (rx == 2 && KainosSplitB) return "";
            RadioButton r = kainosFilterPanel(rx).Controls.OfType<RadioButton>().FirstOrDefault(b => b.Checked);
            if (r != null && r.Text.Length > 0 && !r.Text.StartsWith("Var")) return r.Text;
            try
            {
                RadioDSPRX d = radio.GetDSPRX(rx - 1, 0);
                double w = Math.Abs(d.RXFilterHigh - d.RXFilterLow);
                return w >= 1000 ? (w / 1000).ToString("0.0") + "k" : w.ToString("0");
            }
            catch { return ""; }
        }

        // Hear VFO B in split (GitHub #4): Thetis's MultiRX (the SubRX button) puts a second receiver inside RX1's span
        // on VFO B, heard with RX1 (the MAIN / SUB pan sliders under the panadapter set each one's side)
        internal bool KainosListenB { get { return chkEnableMultiRX.Checked; } }
        // the sub-receiver's volume (RX1Gain) starts at 100 against RX1's usual 10-30, so B came in loud enough to clip:
        // turning LISTEN on starts B at A's level, and VFO B's AUDIO drawer sets it from there
        internal void KainosToggleListenB()
        {
            bool on = !chkEnableMultiRX.Checked;
            if (on) RX1Gain = RX0Gain;
            chkEnableMultiRX.Checked = on;
        }
        // VFO B's MUTE in split (GitHub #12): B is heard through RX1's sub-receiver, so muting RX2 (not running) did nothing.
        // This mutes the sub-receiver instead (ptbRX1Gain_Scroll applies it), keeping its LISTEN AF level for unmuting;
        // it's cleared when split goes off, so the sub-receiver isn't left silent for Thetis's own MultiRX use.
        private bool _kainosSubMute;
        internal bool KainosSubMuted { get { return _kainosSubMute; } }
        internal void KainosSetSubMute(bool on)
        {
            if (_kainosSubMute == on) return;
            _kainosSubMute = on;
            ptbRX1Gain_Scroll(this, EventArgs.Empty);
        }
        internal bool KainosMuted(int rx) { return rx == 1 ? chkMUT.Checked : KainosSplitB ? _kainosSubMute : chkRX2Mute.Checked; }
        internal void KainosToggleMute(int rx)
        {
            if (rx == 1) kainosClick(chkMUT);
            else if (KainosSplitB) KainosSetSubMute(!_kainosSubMute);
            else kainosClick(chkRX2Mute);
        }

        // the sub-receiver only reaches inside RX1's span (its sample rate around the centre, less a margin)
        internal bool KainosListenBInReach { get { return Math.Abs(VFOBFreq - CentreFrequency) * 1e6 < SampleRateRX1 * 0.45; } }

        // VFO B as split's transmit frequency (split or quick split on, RX2 off): it has no receiver of its own
        internal bool KainosSplitB { get { return chkVFOSplit.Checked && !RX2Enabled; } }

        // a dot on a flag tab when something on it is on (GitHub #33): DSP (NR, NB, ANF, AUTO NOTCH, NNR ...), RIT / XIT,
        // FREEDV (RADE on this receiver)
        internal bool KainosFlagTabActive(int rx, string tab)
        {
            switch (tab)
            {
                case "DSP": return !(rx == 2 && KainosSplitB) && KainosDspText(rx).Length > 0;
                case "RIT/XIT": return chkRIT.Checked || chkXIT.Checked;
                case "FREEDV": return RadeEnabledOn(rx - 1);
                default: return false;
            }
        }

        internal string KainosDspText(int rx)
        {
            List<string> on = new List<string>();
            if (rx == 2 && KainosSplitB) return _quickSplitState ? "QUICK SPLIT" : "SPLIT";
            if (rx == 1)
            {
                if (chkNR.Checked) on.Add(chkNR.Text);
                if (chkNB.Checked) on.Add(chkNB.Text);
                if (chkDSPNB2.Checked) on.Add("SNB");
                if (chkANF.Checked) on.Add("ANF");
                if (chkBIN.Checked) on.Add("BIN");
            }
            else
            {
                foreach (CheckBox c in panelRX2DSP.Controls.OfType<CheckBox>().Where(c => c.Checked && c.Text.Length > 0).OrderBy(c => c.Top).ThenBy(c => c.Left))
                    on.Add(c.Text);
            }
            if (KainosAutoNotchOn(rx)) on.Add("AN");
            if (KainosNnrOn(rx)) on.Add("NNR");
            return string.Join(" ", on);
        }

        // Alt RX (GitHub #7): an HL2 with the I/O board can receive on the board's receive-only input, band by band
        // (Setup > General > Ant/Filters > Antenna, "Alt Rx"); clicking the antenna on VFO A's flag switches the band
        // between that and the main antenna. The HL2 has one receiver input, so it's the same for RX2. Transmit stays
        // on the main antenna (Alex.UpdateAlexAntSelection drops the receive-only input while transmitting).
        internal bool KainosAltRxAvailable
        {
            get
            {
                return HardwareSpecific.Model == HPSDRModel.HERMESLITE && !IsSetupFormNull && SetupForm.HL2IOBoardPresent &&
                       SetupForm.KainosHasAltRx(RX1Band);
            }
        }
        // on for this band, and not overridden by "Tx Ant" (receive on the transmit antenna)
        internal bool KainosAltRxOn { get { return KainosAltRxAvailable && SetupForm.KainosAltRx(RX1Band) && !chkRxAnt.Checked; } }
        internal void KainosToggleAltRx()
        {
            if (!KainosAltRxAvailable || _mox) return;
            bool on = !KainosAltRxOn;
            if (on && chkRxAnt.Checked) chkRxAnt.Checked = false;      // "Tx Ant" would hide it
            SetupForm.KainosSetAltRx(RX1Band, on);
        }

        // the I/O board check at power-on (UpdateIOBoard) when it fails, in KainosErrors.txt: what came back from the
        // board's hardware-version register and its controller, so "unticked at power-on" can be told apart (no reply,
        // nothing on the bus, or a board of another version). Only with the HL2 I/O board box ticked: without a board,
        // no reply is what's expected, and the line read as a fault in bug reports (GitHub #71)
        private void kainosIoBoardLog(string what)
        {
            if (HardwareSpecific.Model != HPSDRModel.HERMESLITE || IsSetupFormNull || !SetupForm.HL2IOBoardPresent) return;
            try
            {
                System.IO.File.AppendAllText(System.IO.Path.Combine(AppDataPath, "KainosErrors.txt"),
                    DateTime.Now.ToString("u") + "  I/O board check at power-on: " + what + Environment.NewLine);
            }
            catch { }
        }

        internal string KainosAntText(int rx)
        {
            if (KainosAltRxOn) return "ALT RX";
            string t = toolStripStatusLabelRXAnt.Text ?? "";      // the HL2 has the one receive antenna for both
            return t.Replace("Rx ", "").Replace("RX ", "").Trim().ToUpperInvariant().Replace(" ", "");
        }

        // the transmit VFO: A unless VFO B transmits (with RX2 on, or split)
        internal bool KainosIsTxVfo(int rx) { return rx == 1 ? !chkVFOBTX.Checked : chkVFOBTX.Checked; }
        internal bool KainosMox { get { return _mox; } }
        internal string KainosModeText(int rx)
        {
            if (RadeEnabledOn(rx - 1)) return "RADE";
            return (rx == 1 || KainosSplitB ? _rx1_dsp_mode : _rx2_dsp_mode).ToString();      // split without RX2: B transmits in RX1's mode
        }
        internal double KainosVfoMHz(int rx) { return rx == 1 ? VFOAFreq : VFOBFreq; }

        // tune by the digit under the pointer (or the console's tune step)
        internal void KainosTune(int rx, int steps, long stepHz)
        {
            if (steps == 0 || stepHz <= 0) return;
            if (rx == 1 && _vfoA_lock) return;
            if (rx == 2 && _vfoB_lock) return;
            double hz = Math.Round(KainosVfoMHz(rx) * 1e6) + steps * (double)stepHz;
            if (hz < 0) return;
            if (rx == 1) VFOAFreq = hz / 1e6; else VFOBFreq = hz / 1e6;
        }

        // a frequency typed on the flag: MHz ("7.1761", "7,1761"), or kHz when there's no decimal point ("7176.1"
        // has one; "7176" is kHz)
        internal void KainosSetFreq(int rx, string text)
        {
            if (rx == 1 && _vfoA_lock) return;
            if (rx == 2 && _vfoB_lock) return;
            string t = (text ?? "").Trim().Replace(',', '.');
            double v;
            if (!double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) || v <= 0) return;
            if (!t.Contains(".") && v >= 1000) v /= 1000;       // kHz
            if (rx == 1) VFOAFreq = v; else VFOBFreq = v;
        }

        // click the TX badge: this VFO transmits (Thetis's TX buttons on the VFO A / B boxes)
        internal void KainosSetTxVfo(int rx)
        {
            CheckBox c = rx == 1 ? (CheckBox)chkVFOATX : chkVFOBTX;
            if (!c.Checked && c.Enabled) kainosClick(c);
        }

        // the S meter: Thetis's signal strength in dBm (calibrated), and S units (S9 = -73 dBm, -93 above 30 MHz). The
        // average, as the analog meters show by default: the peak reading ran 7-15 dB above it on SSB voice, so the flag
        // said S9+20 while the ANAN meter's needle sat on S9 (GitHub #49)
        internal float KainosSignalDbm(int rx)
        {
            if (!PowerOn) return -200f;
            if (rx == 2 && !RX2Enabled) return -200f;                       // no RX2: nothing to measure
            return WDSP.CalculateRXMeter(rx == 1 ? 0u : 2u, 0u, WDSP.MeterType.AVG_SIGNAL_STRENGTH) + RXOffset(rx);
        }
        internal double KainosSUnits(int rx, float dbm) { return Common.GetSMeterUnits(dbm, KainosVfoMHz(rx) >= S9Frequency); }

        internal int KainosTuneStepHz { get { return CurrentTuneStepHz; } }

        // ---- the drawers ----

        internal Control KainosBuildDrawer(int rx, string tab, Action changed, int width = 0)
        {
            if (width <= 0) width = KainosUI.S(250);
            KainosUI.Tone tone = rx == 1 ? KainosUI.Tone.Gold : KainosUI.Tone.Violet;
            Panel p = new Panel { BackColor = Color.FromArgb(0x06, 0x0e, 0x17) };
            List<Control> rows = new List<Control>();
            switch (tab)
            {
                case "AUDIO":
                    {
                        bool rx2 = rx == 2 && !KainosSplitB;        // RX2 itself: its strip under the panadapter is collapsed
                        KainosActionGrid g = new KainosActionGrid(rx2 ? 2 : 1);
                        g.Add("MUTE", () => KainosMuted(rx), () => KainosToggleMute(rx), KainosUI.Tone.Tx);
                        if (rx2) g.Add("SQL", () => chkRX2Squelch.CheckState != CheckState.Unchecked, () => kainosClick(chkRX2Squelch), tone);
                        if (rx == 2 && KainosSplitB) rows.Add(new KainosSlider(ptbRX1Gain, "LISTEN AF"));    // B heard through RX1's sub-receiver
                        else rows.Add(new KainosSlider(rx == 1 ? ptbRX1AF : ptbRX2AF, rx == 1 ? "RX1 AF" : "RX2 AF"));
                        if (rx2)
                        {
                            rows.Add(new KainosSlider(ptbRX2Pan, "RX2 PAN"));
                            rows.Add(new KainosSlider(ptbRX2Squelch, "RX2 SQUELCH"));
                        }
                        rows.Add(g);
                        break;
                    }
                case "DSP":
                    {
                        // Thetis's DSP buttons (the panel at the bottom is collapsed): NR, NB, SNB, ANF, BIN, MNF, +MNF
                        KainosButtonGrid g = new KainosButtonGrid(4, KainosUI.Tone.Ice);
                        Control panel = rx == 1 ? (Control)panelDSP : panelRX2DSP;
                        g.SetTargets(panel.Controls.OfType<ButtonBase>().Where(c => c != chkMUT && c != chkRX2Mute)
                                         .OrderBy(c => c.Top).ThenBy(c => c.Left));
                        rows.Add(g);
                        // Kainos's multi-carrier notch (consoleKainosAutoNotch.cs), with how many it has notched
                        // and its NNR (consoleKainosNnr.cs), on its own so it can be used with or without NR
                        KainosActionGrid an = new KainosActionGrid(2);
                        an.Add("AUTO NOTCH", () => KainosAutoNotchOn(rx), () => KainosToggleAutoNotch(rx), KainosUI.Tone.Ice);
                        an.Add("NNR", () => KainosNnrOn(rx), () => KainosToggleNnr(rx), KainosUI.Tone.Ice, () => SetupForm.ShowNnrTab());
                        an.LabelFor = (i, l) => i == 0 && KainosAutoNotchOn(rx) && KainosAutoNotchCount(rx) > 0 ? "AUTO NOTCH · " + KainosAutoNotchCount(rx)
                                              : i == 1 && KainosNnrStandby(rx) ? "NNR · STANDBY" : l;
                        rows.Add(an);
                        // NNR's reduction depth (6 - 40 dB), as in Setup > DSP > NNR: the wheel or - / + (GitHub #82)
                        if (SetupForm != null && SetupForm.NnrDepthControl != null) rows.Add(new KainosUpDown(SetupForm.NnrDepthControl, "NNR DEPTH", "dB", false));
                        // the receiver's AGC and AGC gain (RX1's are on the column's RX tab too; GitHub #87 wanted them
                        // here as well, for the Compact view). As Thetis's: right-click the gain for automatic AGC (the
                        // knob turns green), drag or wheel it to set it by hand again, right-click its name for the AGC
                        // settings.
                        if (rx == 1 || !KainosSplitB)
                        {
                            bool one = rx == 1;
                            rows.Add(new KainosDropDown(() => one ? comboAGC : comboRX2AGC, one ? "AGC" : "RX2 AGC"));
                            rows.Add(new KainosSlider(one ? ptbRF : ptbRX2RF, one ? "AGC GAIN" : "RX2 AGC GAIN")
                            {
                                Auto = () => one ? AutoAGCRX1 : AutoAGCRX2,
                                AutoToggle = () => { if (one) AutoAGCRX1 = !AutoAGCRX1; else AutoAGCRX2 = !AutoAGCRX2; },
                                ManualTouch = () => { if (one) { if (AutoAGCRX1) AutoAGCRX1 = false; } else if (AutoAGCRX2) AutoAGCRX2 = false; },
                                LabelRightClick = () => { if (!IsSetupFormNull) SetupForm.ShowSetupTab(Setup.SetupTab.ALCAGC_Tab); },
                            });
                        }
                        break;
                    }
                case "MODE":
                    {
                        KainosButtonGrid modes = new KainosButtonGrid(4, tone);
                        modes.SetTargets(orderedButtons(rx == 1 ? (Control)panelMode : panelRX2Mode));
                        KainosButtonGrid filters = new KainosButtonGrid(4, KainosUI.Tone.Ice);
                        filters.SetTargets(orderedButtons(kainosFilterPanel(rx)).Where(b => b is RadioButton));
                        rows.Add(modes);
                        rows.Add(filters);
                        break;
                    }
                case "RIT/XIT":
                    {
                        KainosActionGrid g = new KainosActionGrid(2);
                        g.Add("RIT", () => chkRIT.Checked, () => kainosClick(chkRIT), tone);
                        g.Add("XIT", () => chkXIT.Checked, () => kainosClick(chkXIT), tone);
                        g.Add("RIT 0", () => false, () => kainosClick(btnRITReset), KainosUI.Tone.Ice);
                        g.Add("XIT 0", () => false, () => kainosClick(btnXITReset), KainosUI.Tone.Ice);
                        rows.Add(g);
                        rows.Add(new KainosUpDown(udRIT, "RIT", "Hz"));
                        rows.Add(new KainosUpDown(udXIT, "XIT", "Hz"));
                        break;
                    }
                case "VAC":
                    {
                        KainosActionGrid g = new KainosActionGrid(2);
                        g.Add("VAC1", () => chkVAC1.Checked, () => kainosClick(chkVAC1), KainosUI.Tone.Ice, () => kainosRightClick(chkVAC1));
                        g.Add("VAC2", () => chkVAC2.Checked, () => kainosClick(chkVAC2), KainosUI.Tone.Ice, () => kainosRightClick(chkVAC2));
                        rows.Add(g);
                        break;
                    }
                case "FREEDV":
                    {
                        KainosActionGrid g = new KainosActionGrid(2);
                        int i = rx - 1;
                        g.Add("RADE", () => RadeEnabledOn(i), () => SetRadeEnabled(i, !RadeEnabledOn(i)), tone);
                        g.Add("FreeDV...", () => false, ShowFreeDV, KainosUI.Tone.Ice);
                        rows.Add(new KainosTextLine(() =>
                        {
                            if (!RadeEnabledOn(i)) return "RADE is off";
                            string s = RadeSyncOn(i) ? "SYNC · SNR " + RadeSnrDbOn(i) + " dB" : "no sync";
                            string c = RadeRemoteCallsignOn(i);
                            return c.Length > 0 ? s + "  ·  last " + c : s;
                        }, () => RadeEnabledOn(i) ? KainosUI.Text : KainosUI.Faint));
                        rows.Add(g);
                        break;
                    }
            }

            // stack the rows
            int pad = KainosUI.S(8), gap = KainosUI.S(6), w = width - pad * 2, y = pad;
            foreach (Control c in rows)
            {
                int h = c is KainosButtonGrid ? ((KainosButtonGrid)c).PreferredHeight(w)
                      : c is KainosActionGrid ? ((KainosActionGrid)c).PreferredHeight(w)
                      : c is KainosSlider ? KainosUI.S(40) : c is KainosUpDown ? KainosUI.S(26)
                      : c is KainosDropDown ? KainosDropDown.PreferredHeight : KainosUI.S(20);
                c.SetBounds(pad, y, w, h);
                p.Controls.Add(c);
                y += h + gap;
            }
            p.Size = new Size(width, y - gap + pad);
            return p;
        }

        // ---- the VFO tab in the right column (the same face, without tabs) ----

        private KainosFlagView _kainosVfoA, _kainosVfoB;

        // with the flags off (Setup > Appearance > Kainos > Slice flags: Off), the faces here get the flags' tab row,
        // and a tab's drawer opens under its face in the column
        private readonly Control[] _kainosVfoDrawer = new Control[3];
        private readonly string[] _kainosVfoDrawerTab = new string[3];
        private int kainosVfoTabRow { get { return KainosFlagOpacity <= 0 ? KainosUI.S(22) : 0; } }

        private int kainosVfoFaceHeight(int rx, bool shown)
        {
            if (!shown) return 0;
            return KainosFlagView.FaceHeight + kainosVfoTabRow + (_kainosVfoDrawer[rx] != null ? _kainosVfoDrawer[rx].Height : 0);
        }

        private void kainosVfoTabsChanged()
        {
            if (_kainosVfoA == null) return;
            for (int rx = 1; rx <= 2; rx++) kainosColumnDrawer(rx, null);
            _kainosVfoA.ColumnTabs = _kainosVfoB.ColumnTabs = KainosFlagOpacity <= 0;
            if (_kainosLayout) positionKainosColumn();
            placeKainosFlags();
        }

        // open (or close, the same tab again or null) a face's drawer in the column
        private void kainosColumnDrawer(int rx, string tab)
        {
            KainosFlagView view = rx == 1 ? _kainosVfoA : _kainosVfoB;
            if (_kainosVfoDrawer[rx] != null)
            {
                _kainosColumn.Viewport.Controls.Remove(_kainosVfoDrawer[rx]);
                _kainosVfoDrawer[rx].Dispose();
                _kainosVfoDrawer[rx] = null;
            }
            _kainosVfoDrawerTab[rx] = tab == null || _kainosVfoDrawerTab[rx] == tab ? null : tab;
            view.OpenTab = _kainosVfoDrawerTab[rx];
            if (_kainosVfoDrawerTab[rx] != null)
            {
                Control d = KainosBuildDrawer(rx, _kainosVfoDrawerTab[rx], () => { }, Math.Max(KainosUI.S(250), view.Width));
                d.Name = "kainosVfoDrawer" + rx;
                _kainosVfoDrawer[rx] = d;
                _kainosColumn.Viewport.Controls.Add(d);
            }
            view.Invalidate();
            if (_kainosLayout) positionKainosColumn();
        }

        private void kainosAddVfoSection()
        {
            _kainosVfoA = new KainosFlagView(this, 1, false);
            _kainosVfoB = new KainosFlagView(this, 2, false);
            _kainosVfoA.ColumnTabs = _kainosVfoB.ColumnTabs = KainosFlagOpacity <= 0;
            _kainosVfoA.TabClicked += tab => kainosColumnDrawer(1, tab);
            _kainosVfoB.TabClicked += tab => kainosColumnDrawer(2, tab);
            _kainosColumn.Viewport.Controls.Add(_kainosVfoA);
            _kainosColumn.Viewport.Controls.Add(_kainosVfoB);
            _kainosColumn.AddSection("vfo", "VFO", w =>
            {
                bool b = RX2Enabled || KainosSplitB;
                return kainosVfoFaceHeight(1, true) + (b ? KainosUI.S(6) + kainosVfoFaceHeight(2, true) : 0);
            }, r =>
            {
                int faceH = KainosFlagView.FaceHeight + kainosVfoTabRow, y = r.Top;
                _kainosVfoA.SetBounds(r.Left, y, r.Width, faceH);
                y += faceH;
                if (_kainosVfoDrawer[1] != null) { _kainosVfoDrawer[1].SetBounds(r.Left, y, r.Width, _kainosVfoDrawer[1].Height); y += _kainosVfoDrawer[1].Height; }
                if (RX2Enabled || KainosSplitB)
                {
                    y += KainosUI.S(6);
                    _kainosVfoB.SetBounds(r.Left, y, r.Width, faceH);
                    y += faceH;
                    if (_kainosVfoDrawer[2] != null) _kainosVfoDrawer[2].SetBounds(r.Left, y, r.Width, _kainosVfoDrawer[2].Height);
                }
                else
                {
                    _kainosVfoB.Top = -30000;
                    if (_kainosVfoDrawer[2] != null) _kainosVfoDrawer[2].Top = -30000;
                }
                if (r.Height == 0)          // the tab is off
                    foreach (Control d in _kainosVfoDrawer) if (d != null) d.Top = -30000;
            });
            RX2EnabledChangedHandlers += enabled => { if (_kainosLayout) positionKainosColumn(); };
            chkVFOSplit.CheckedChanged += (s, e) =>
            {
                if (!chkVFOSplit.Checked) KainosSetSubMute(false);
                if (_kainosLayout) positionKainosColumn();      // split shows VFO B
            };
        }
    }

    // A borderless window owned by the console that never takes the focus: the flag, and under it the drawer of the
    // tab that is open
    internal class KainosFlagForm : Form
    {
        private readonly Console _console;
        private readonly int _rx;
        public readonly KainosFlagView View;
        private Control _drawer;
        private string _drawerTab;

        public KainosFlagForm(Console console, int rx)
        {
            _console = console;
            _rx = rx;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(0x06, 0x0e, 0x17);
            View = new KainosFlagView(console, rx, true);
            View.TabClicked += toggleDrawer;
            Controls.Add(View);
            layoutFlag();
        }

        public void SetCompact(bool compact)
        {
            if (View.Compact == compact) return;
            if (compact && _drawerTab != null) toggleDrawer(_drawerTab);      // closes it
            View.Compact = compact;
            _console.KainosFlagCompacted(_rx, compact);
            layoutFlag();
            Size = PreferredSize2();
            Invalidate(true);
        }

        // after a UI scale change (GitHub #27): the face is sized for the new scale, and an open tab's drawer is built
        // again at it. Only the window used to follow the scale, so at 75 % the face (still 100 % wide) was cut off at
        // its right, and at 125 % / 150 % it sat in a corner of a bigger, empty window.
        public void FitToScale()
        {
            if (View.Size == View.PreferredFlagSize()) return;
            if (_drawerTab != null)
            {
                string tab = _drawerTab;
                toggleDrawer(tab);      // closes it
                toggleDrawer(tab);      // and opens it again, built at the new scale
                return;
            }
            layoutFlag();
            Size = PreferredSize2();
            Invalidate(true);
        }

        public Size PreferredSize2()
        {
            Size v = View.PreferredFlagSize();
            return new Size(v.Width, v.Height + (_drawer != null ? _drawer.Height : 0));
        }

        private void layoutFlag()
        {
            Size v = View.PreferredFlagSize();
            View.SetBounds(0, 0, v.Width, v.Height);
            if (_drawer != null) _drawer.SetBounds(0, v.Height, v.Width, _drawer.Height);
        }

        private void toggleDrawer(string tab)
        {
            if (_drawer != null)
            {
                Controls.Remove(_drawer);
                _drawer.Dispose();
                _drawer = null;
            }
            _drawerTab = _drawerTab == tab ? null : tab;
            View.OpenTab = _drawerTab;
            if (_drawerTab != null)
            {
                _drawer = _console.KainosBuildDrawer(_rx, _drawerTab, () => Invalidate(true));
                Controls.Add(_drawer);
            }
            layoutFlag();
            Size = PreferredSize2();
            Invalidate(true);
        }

        public bool DrawerOpen { get { return _drawer != null; } }

        // keep the drawer's buttons current (state changes behind them come from Thetis)
        public void RefreshDrawer() { if (_drawer != null) _drawer.Invalidate(true); }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x00000080;      // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
                return cp;
            }
        }

        // a click on the flag must not activate it (the console keeps the keyboard)
        protected override void WndProc(ref Message m)
        {
            const int WM_MOUSEACTIVATE = 0x21, MA_NOACTIVATE = 3;
            if (m.Msg == WM_MOUSEACTIVATE) { m.Result = (IntPtr)MA_NOACTIVATE; return; }
            base.WndProc(ref m);
        }
    }

    // The flag's face: letter, antenna, filter, DSP, TX; mode and frequency; and (on the panadapter) the tab row
    internal class KainosFlagView : Control
    {
        private static readonly string[] Tabs = { "AUDIO", "DSP", "MODE", "RIT/XIT", "VAC", "FREEDV" };
        private readonly Console _console;
        private readonly int _rx;
        private readonly bool _showTabs;
        // the column's face with the flags off: the tab row too (but no dragging, pin or one-line flag)
        public bool ColumnTabs;
        private bool tabRow { get { return _showTabs || ColumnTabs; } }
        private readonly List<KeyValuePair<RectangleF, long>> _digits = new List<KeyValuePair<RectangleF, long>>();
        private readonly RectangleF[] _tabRects = new RectangleF[Tabs.Length];
        private int _hoverTab = -1;
        private RectangleF _txRect, _freqRect, _listenRect, _antRect;
        private bool _hoverListen;
        private bool _hoverTx;
        public string OpenTab;
        public event Action<string> TabClicked;
        // dragging the flag up and down by its face (on the panadapter): the move in screen pixels, the end, and a
        // double-click to put it back at the top
        public event Action<int, int> DragMoved;
        public event Action DragEnded, DragReset, PinClicked;
        private int _dragY = int.MinValue, _dragX;
        // pinned where the user dropped it (GitHub #11): a pin mark on the face, a click on it puts the flag back on its VFO
        public bool Pinned;
        private RectangleF _pinRect;
        public bool Dragging { get { return _dragY != int.MinValue; } }

        public KainosFlagView(Console console, int rx, bool showTabs)
        {
            _console = console;
            _rx = rx;
            _showTabs = showTabs;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.FromArgb(0x06, 0x0e, 0x17);
        }

        // the face: identity row, mode and frequency, S meter (the tab row comes under it)
        public static int FaceHeight { get { return KainosUI.S(86); } }

        public Size PreferredFlagSize()
        {
            if (Compact && _showTabs) return new Size(KainosUI.S(200), KainosUI.S(30));
            return new Size(KainosUI.S(250), FaceHeight + (_showTabs ? KainosUI.S(22) : 0));
        }

        // one line: letter, mode, frequency and TX (on the panadapter; click the letter for the full flag)
        public bool Compact;
        public event Action BadgeClicked;
        private RectangleF _badgeRect;

        private void paintCompact(Graphics g)
        {
            float s = KainosUI.Scale, pad = 6 * s, badge = 18 * s, y = (Height - badge) / 2f;
            using (Pen p = new Pen(tone, 1.5f)) g.DrawRectangle(p, 0.75f, 0.75f, Width - 1.5f, Height - 1.5f);
            _badgeRect = new RectangleF(pad, y, badge, badge);
            using (Brush b = new SolidBrush(tone)) g.FillEllipse(b, _badgeRect);
            using (Font f = new Font("Segoe UI", 11 * s, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Brush b = new SolidBrush(KainosUI.Bg))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(_rx == 1 ? "A" : "B", f, b, _badgeRect, sf);
            using (Font f = new Font("Segoe UI", 10 * s, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Brush b = new SolidBrush(KainosUI.Ice))
            using (StringFormat sf = new StringFormat { LineAlignment = StringAlignment.Center })
                g.DrawString(_console.KainosModeText(_rx), f, b, new RectangleF(_badgeRect.Right + 5 * s, 0, 44 * s, Height), sf);
            _pinRect = RectangleF.Empty;
            if (Pinned) drawPin(g, _badgeRect.Right + 50 * s, y + 2 * s, 14 * s);

            bool isTx = _console.KainosIsTxVfo(_rx), keyed = isTx && _console.KainosMox;
            RectangleF tx = new RectangleF(Width - pad - 24 * s, y + 1 * s, 24 * s, badge - 2 * s);
            _txRect = tx;
            Color c = isTx ? KainosUI.Tx : (_hoverTx ? KainosUI.Dim : KainosUI.Line);
            using (System.Drawing.Drawing2D.GraphicsPath path = KainosUI.RoundedRect(tx, 3 * s))
            {
                if (keyed) using (Brush b = new SolidBrush(KainosUI.Tx)) g.FillPath(b, path);
                using (Pen p = new Pen(c)) g.DrawPath(p, path);
            }
            using (Font f = new Font("Segoe UI", 9 * s, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Brush b = new SolidBrush(keyed ? Color.White : isTx ? KainosUI.Tx : (_hoverTx ? KainosUI.Dim : KainosUI.Faint)))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString("TX", f, b, tx, sf);

            string whole = _console.KainosVfoMHz(_rx).ToString("0.000000", System.Globalization.CultureInfo.InvariantCulture);
            string head = whole.Substring(0, whole.Length - 3), tail = whole.Substring(whole.Length - 3);
            _digits.Clear();
            using (Font big = new Font("Consolas", 17 * s, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font small = new Font("Consolas", 13 * s, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Brush bh = new SolidBrush(KainosUI.Text))
            using (Brush bt = new SolidBrush(KainosUI.Dim))
            {
                SizeF tailSize = g.MeasureString(tail, small), headSize = g.MeasureString(head, big);
                float right = tx.Left - 4 * s;
                float baseY = (Height - headSize.Height) / 2;
                PointF tailAt = new PointF(right - tailSize.Width, baseY + (headSize.Height - tailSize.Height) * 0.75f);
                PointF headAt = new PointF(right - tailSize.Width - headSize.Width + 4 * s, baseY);
                g.DrawString(tail, small, bt, tailAt);
                g.DrawString(head, big, bh, headAt);
                recordDigits(g, head, big, headAt, 1000);
                recordDigits(g, tail, small, tailAt, 1);
                _freqRect = new RectangleF(headAt.X, baseY, right - headAt.X, headSize.Height);
            }
        }

        private Color tone { get { return _rx == 1 ? KainosUI.Gold : KainosUI.Violet; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            if (Compact && _showTabs) { paintCompact(g); return; }
            float s = KainosUI.Scale;
            float faceH = FaceHeight;
            using (Pen p = new Pen(tone, 1.5f)) g.DrawRectangle(p, 0.75f, 0.75f, Width - 1.5f, Height - 1.5f);

            // identity row: letter, antenna, filter, DSP ... TX
            float pad = 7 * s, y = 6 * s;
            float badge = 18 * s;
            _badgeRect = new RectangleF(pad, y, badge, badge);
            using (Brush b = new SolidBrush(tone)) g.FillEllipse(b, pad, y, badge, badge);
            using (Font f = new Font("Segoe UI", 11 * s, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Brush b = new SolidBrush(KainosUI.Bg))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(_rx == 1 ? "A" : "B", f, b, new RectangleF(pad, y, badge, badge), sf);
            float x = pad + badge + 7 * s;
            using (Font f = new Font("Segoe UI", 11 * s, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                // the antenna: on VFO A with the HL2's I/O board, a click switches the band to or from Alt RX (GitHub #7)
                float antX = x;
                x = drawItem(g, f, _console.KainosAntText(_rx), _rx == 1 && _console.KainosAltRxOn ? KainosUI.IceHi : tone, x, y, badge);
                _antRect = _rx == 1 && _console.KainosAltRxAvailable && x > antX ? new RectangleF(antX - 2 * s, y, x - antX, badge) : RectangleF.Empty;
                x = drawItem(g, f, _console.KainosFilterText(_rx), KainosUI.Dim, x, y, badge);
            }
            using (Font f = new Font("Segoe UI", 10 * s, FontStyle.Regular, GraphicsUnit.Pixel))
                drawItem(g, f, _console.KainosDspText(_rx), KainosUI.Faint, x, y, badge);

            // pinned: the pin mark, left of LISTEN / TX
            _pinRect = RectangleF.Empty;
            if (Pinned && _showTabs)
            {
                float right = Width - pad - 26 * s - 6 * s - (_rx == 2 && _console.KainosSplitB ? 56 * s : 0);
                drawPin(g, right - 16 * s, y + 1 * s, 16 * s);
            }

            // VFO B in split: LISTEN, to hear it with VFO A (gold while on)
            _listenRect = RectangleF.Empty;
            if (_rx == 2 && _console.KainosSplitB)
            {
                RectangleF lr = new RectangleF(Width - pad - 26 * s - 6 * s - 50 * s, y + 1 * s, 50 * s, badge - 2 * s);
                _listenRect = lr;
                bool on = _console.KainosListenB, far = on && !_console.KainosListenBInReach;      // too far from VFO A to hear
                using (System.Drawing.Drawing2D.GraphicsPath path = KainosUI.RoundedRect(lr, 3 * s))
                {
                    if (on) using (Brush b = new SolidBrush(KainosUI.Selected)) g.FillPath(b, path);
                    using (Pen p = new Pen(far ? KainosUI.Tx : on ? KainosUI.Gold : _hoverListen ? KainosUI.Dim : KainosUI.Line)) g.DrawPath(p, path);
                }
                using (Font f = new Font("Segoe UI", 9 * s, FontStyle.Bold, GraphicsUnit.Pixel))
                using (Brush b = new SolidBrush(far ? KainosUI.Tx : on ? KainosUI.GoldHi : _hoverListen ? KainosUI.Dim : KainosUI.Faint))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(far ? "TOO FAR" : "LISTEN", f, b, lr, sf);
            }

            // TX: outlined red on the transmit VFO (filled while transmitting); dim on the other, where a click makes
            // it the transmit VFO (Thetis's TX buttons on its VFO boxes)
            {
                bool isTx = _console.KainosIsTxVfo(_rx);
                RectangleF tx = new RectangleF(Width - pad - 26 * s, y + 1 * s, 26 * s, badge - 2 * s);
                _txRect = tx;
                bool keyed = isTx && _console.KainosMox;
                Color c = isTx ? KainosUI.Tx : (_hoverTx ? KainosUI.Dim : KainosUI.Line);
                using (System.Drawing.Drawing2D.GraphicsPath path = KainosUI.RoundedRect(tx, 3 * s))
                {
                    if (keyed) using (Brush b = new SolidBrush(KainosUI.Tx)) g.FillPath(b, path);
                    using (Pen p = new Pen(c)) g.DrawPath(p, path);
                }
                using (Font f = new Font("Segoe UI", 10 * s, FontStyle.Bold, GraphicsUnit.Pixel))
                using (Brush b = new SolidBrush(keyed ? Color.White : isTx ? KainosUI.Tx : (_hoverTx ? KainosUI.Dim : KainosUI.Faint)))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString("TX", f, b, tx, sf);
            }

            // frequency as Thetis shows it, "14.225" then "000" (Hz) smaller; each digit remembers its place value
            // for wheel tuning
            string whole = _console.KainosVfoMHz(_rx).ToString("0.000000", System.Globalization.CultureInfo.InvariantCulture);
            string head = whole.Substring(0, whole.Length - 3), tail = whole.Substring(whole.Length - 3);
            float fy = y + badge + 2 * s, fh = 37 * s;
            _digits.Clear();
            using (Font big = new Font("Consolas", 26 * s, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font small = new Font("Consolas", 20 * s, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Brush bh = new SolidBrush(KainosUI.Text))
            using (Brush bt = new SolidBrush(KainosUI.Dim))
            {
                SizeF tailSize = g.MeasureString(tail, small);
                SizeF headSize = g.MeasureString(head, big);
                float right = Width - pad + 3 * s;
                float baseY = fy + (fh - headSize.Height) / 2;
                PointF tailAt = new PointF(right - tailSize.Width, baseY + (headSize.Height - tailSize.Height) * 0.75f);
                PointF headAt = new PointF(right - tailSize.Width - headSize.Width + 6 * s, baseY);
                g.DrawString(tail, small, bt, tailAt);
                g.DrawString(head, big, bh, headAt);
                recordDigits(g, head, big, headAt, 1000);           // head's last digit is kHz
                recordDigits(g, tail, small, tailAt, 1);            // tail: hundreds, tens, units of Hz
                _freqRect = new RectangleF(headAt.X, baseY, right - headAt.X, headSize.Height);
            }
            using (Font f = new Font("Segoe UI", 12 * s, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Brush b = new SolidBrush(KainosUI.Ice))
            using (StringFormat sf = new StringFormat { LineAlignment = StringAlignment.Center })
                g.DrawString(_console.KainosModeText(_rx), f, b, new RectangleF(pad, fy, 70 * s, fh), sf);

            drawSMeter(g, s, pad, fy + fh + 1 * s);

            // tab row
            if (tabRow)
            {
                float ty = faceH, tw = (Width - 2) / (float)Tabs.Length, th = KainosUI.S(22);
                using (Pen line = new Pen(KainosUI.Line)) g.DrawLine(line, 1, ty, Width - 1, ty);
                using (Font f = new Font("Segoe UI", 9 * s, FontStyle.Bold, GraphicsUnit.Pixel))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    for (int i = 0; i < Tabs.Length; i++)
                    {
                        RectangleF r = new RectangleF(1 + i * tw, ty, tw, th);
                        _tabRects[i] = r;
                        bool open = OpenTab == Tabs[i];
                        // this receiver muted (MUT, or the AUDIO drawer's MUTE): the AUDIO tab says so, in red (GitHub #73)
                        bool muted = Tabs[i] == "AUDIO" && _console.KainosMuted(_rx);
                        if (muted) using (Brush b = new SolidBrush(Color.FromArgb(open ? 150 : 110, KainosUI.Tx))) g.FillRectangle(b, r);
                        else if (open) using (Brush b = new SolidBrush(KainosUI.Selected)) g.FillRectangle(b, r);
                        if (i > 0) using (Pen line = new Pen(KainosUI.Line)) g.DrawLine(line, r.Left, r.Top, r.Left, r.Bottom);
                        Color c = muted ? Color.White : open ? (_rx == 1 ? KainosUI.GoldHi : KainosUI.Violet) : (i == _hoverTab ? KainosUI.Text : KainosUI.Dim);
                        using (Brush b = new SolidBrush(c)) g.DrawString(muted ? "MUTE" : Tabs[i], f, b, r, sf);
                        if (_console.KainosFlagTabActive(_rx, Tabs[i]))
                        {
                            float d = 5 * s;
                            using (Brush b = new SolidBrush(_rx == 1 ? KainosUI.GoldHi : KainosUI.Violet))
                                g.FillEllipse(b, r.Right - d - 3 * s, r.Top + 3 * s, d, d);
                        }
                    }
            }
        }

        // A bar S meter under the frequency: the reading at the left ("S7", "S9+12"), the bar (S1-S9 over the first
        // 60%, S9 to +60 dB the rest, gold / violet to S9 and red over it) with its scale under it. Fast attack,
        // slow decay. Empty while this receiver's VFO transmits or the radio is off.
        private float _sm = -1;
        // the reading's dBm, with the same attack and decay: it showed each frame's own value, so voice peaks flicked it
        // up a few S units at a time (GitHub #49)
        private float _smDbm = -200f;
        private void drawSMeter(Graphics g, float s, float pad, float top)
        {
            float dbm = _console.KainosSignalDbm(_rx);
            bool live = dbm > -190f && !(_console.KainosMox && _console.KainosIsTxVfo(_rx));
            _smDbm = !live ? -200f : _smDbm <= -190f || dbm > _smDbm ? dbm : _smDbm * 0.8f + dbm * 0.2f;
            double su = live ? _console.KainosSUnits(_rx, _smDbm) : 0;
            float target = live ? (float)(su <= 9 ? Math.Max(0, su) / 9 * 0.6 : 0.6 + Math.Min(60, (su - 9) * 6) / 60 * 0.4) : 0;
            _sm = _sm < 0 || target > _sm ? target : _sm * 0.8f + target * 0.2f;

            string reading = !live ? "S-" : su <= 9 ? "S" + Math.Max(0, (int)Math.Floor(su)) : "S9+" + (int)Math.Round((su - 9) * 6);
            float lw = 40 * s;
            using (Font f = new Font("Consolas", 11 * s, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Brush b = new SolidBrush(live ? KainosUI.Text : KainosUI.Faint))
                g.DrawString(reading, f, b, pad - 2 * s, top);
            // the KiwiSDR being listened to (KIWI tab), under VFO A's own reading: here vs. there
            string kiwi = _rx == 1 ? _console.KiwiSignalText : "";
            if (kiwi.Length > 0)
                using (Font f = new Font("Segoe UI", 8 * s, FontStyle.Bold, GraphicsUnit.Pixel))
                using (Brush b = new SolidBrush(KainosUI.Ice))
                    g.DrawString("K " + kiwi, f, b, pad - 2 * s, top + 11 * s);

            RectangleF bar = new RectangleF(pad + lw, top + 2 * s, Width - pad * 2 - lw, 5 * s);
            using (Brush b = new SolidBrush(KainosUI.Line)) g.FillRectangle(b, bar);
            float w9 = bar.Width * 0.6f, wv = bar.Width * _sm;
            using (Brush b = new SolidBrush(tone)) g.FillRectangle(b, bar.X, bar.Y, Math.Min(wv, w9), bar.Height);
            if (wv > w9) using (Brush b = new SolidBrush(KainosUI.Tx)) g.FillRectangle(b, bar.X + w9, bar.Y, wv - w9, bar.Height);

            // scale: 1 3 5 7 9 +20 +40 +60, in the bright text colour and a size larger (GitHub #89: the faint grey was
            // hard to read)
            using (Font f = new Font("Segoe UI Semibold", 9 * s, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Brush b = new SolidBrush(KainosUI.Text))
            using (Pen tick = new Pen(KainosUI.Steel))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center })
            {
                string[] labels = { "1", "3", "5", "7", "9", "+20", "+40", "+60" };
                float[] at = { 1 / 9f * 0.6f, 3 / 9f * 0.6f, 5 / 9f * 0.6f, 7 / 9f * 0.6f, 0.6f, 0.6f + 0.4f / 3, 0.6f + 0.8f / 3, 1f };
                for (int i = 0; i < labels.Length; i++)
                {
                    float x = bar.X + bar.Width * at[i];
                    g.DrawLine(tick, x, bar.Bottom, x, bar.Bottom + 2 * s);
                    float lx = Math.Min(x, bar.Right - 8 * s);
                    g.DrawString(labels[i], f, b, new RectangleF(lx - 15 * s, bar.Bottom + 1.5f * s, 30 * s, 12.5f * s), sf);
                }
            }
        }

        // click the frequency to type one (Enter sets it, Esc or clicking away cancels)
        private TextBox _edit;
        private void beginEdit()
        {
            if (_edit != null || _freqRect.IsEmpty) return;
            _edit = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = KainosUI.Bg,
                ForeColor = KainosUI.Text,
                Font = new Font("Consolas", 20 * KainosUI.Scale, FontStyle.Bold, GraphicsUnit.Pixel),
                TextAlign = HorizontalAlignment.Right,
                Text = _console.KainosVfoMHz(_rx).ToString("0.000000", System.Globalization.CultureInfo.InvariantCulture),
            };
            int w = (int)Math.Max(_freqRect.Width, 140 * KainosUI.Scale);
            _edit.SetBounds((int)(_freqRect.Right - w), (int)(_freqRect.Top + (_freqRect.Height - _edit.PreferredHeight) / 2), w, _edit.PreferredHeight);
            _edit.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { string t = _edit.Text; endEdit(); _console.KainosSetFreq(_rx, t); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Escape) { endEdit(); e.SuppressKeyPress = true; }
            };
            _edit.LostFocus += (s, e) => BeginInvoke(new Action(endEdit));
            Controls.Add(_edit);
            Form f = FindForm();
            if (f is KainosFlagForm) f.Activate();        // the flag never takes the focus unless typing in it
            _edit.Focus();
            _edit.SelectAll();
        }

        private void endEdit()
        {
            if (_edit == null) return;
            TextBox t = _edit;
            _edit = null;
            Controls.Remove(t);
            t.Dispose();
            if (FindForm() is KainosFlagForm) _console.Activate();
            Invalidate();
        }

        // the place value of each digit (lowest at the right), skipping the decimal point
        private void recordDigits(Graphics g, string text, Font f, PointF at, long lowest)
        {
            CharacterRange[] ranges = Enumerable.Range(0, text.Length).Select(i => new CharacterRange(i, 1)).ToArray();
            using (StringFormat sf = new StringFormat(StringFormat.GenericDefault))
            {
                sf.SetMeasurableCharacterRanges(ranges.Take(32).ToArray());
                Region[] regs = g.MeasureCharacterRanges(text, f, new RectangleF(at.X, at.Y, 1000, 200), sf);
                long place = lowest;
                for (int i = text.Length - 1; i >= 0; i--)
                {
                    if (text[i] == '.') continue;
                    RectangleF r = regs[i].GetBounds(g);
                    _digits.Add(new KeyValuePair<RectangleF, long>(r, place));
                    place *= 10;
                }
            }
        }

        private static float drawItem(Graphics g, Font f, string text, Color c, float x, float y, float h)
        {
            if (string.IsNullOrEmpty(text)) return x;
            using (Brush b = new SolidBrush(c))
            using (StringFormat sf = new StringFormat { LineAlignment = StringAlignment.Center })
                g.DrawString(text, f, b, new RectangleF(x, y, 200, h), sf);
            return x + g.MeasureString(text, f).Width + 4;
        }

        // the wheel over a digit tunes by that digit; elsewhere by the console's tune step
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            long step = _console.KainosTuneStepHz;
            foreach (KeyValuePair<RectangleF, long> d in _digits)
            {
                RectangleF r = d.Key;
                if (e.X >= r.Left - 1 && e.X <= r.Right + 1 && e.Y >= r.Top && e.Y <= r.Bottom) { step = d.Value; break; }
            }
            _console.KainosTune(_rx, Math.Sign(e.Delta), step);
            if (e is HandledMouseEventArgs) ((HandledMouseEventArgs)e).Handled = true;     // not on to the console's own wheel tuning
            Invalidate();
        }

        // the face, other than the TX button and the frequency, moves the flag
        private bool inDragArea(Point p) { return _showTabs && p.Y < (Compact ? Height : FaceHeight) && !_txRect.Contains(p) && !_freqRect.Contains(p) && !_badgeRect.Contains(p) && !_pinRect.Contains(p); }

        // the pin mark (a pinned flag on the panadapter): a gold map pin, its head at the top
        private void drawPin(Graphics g, float x, float y, float size)
        {
            _pinRect = new RectangleF(x, y, size, size);
            float s = size, r = s * 0.28f, cx = x + s / 2f;
            using (Pen needle = new Pen(KainosUI.Gold, Math.Max(1.2f, s * 0.1f)))
                g.DrawLine(needle, cx, y + r * 1.6f, cx, y + s);
            using (Brush b = new SolidBrush(KainosUI.Gold)) g.FillEllipse(b, cx - r, y + s * 0.05f, r * 2, r * 2);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (Dragging)
            {
                int dy = Cursor.Position.Y - _dragY, dx = Cursor.Position.X - _dragX;
                if (dy != 0 || dx != 0) { _dragY += dy; _dragX += dx; DragMoved?.Invoke(dx, dy); }
                return;
            }
            int h = -1;
            if (tabRow) for (int i = 0; i < Tabs.Length; i++) if (_tabRects[i].Contains(e.Location)) h = i;
            bool overDigit = _digits.Any(d => d.Key.Contains(e.Location));
            bool overTx = _txRect.Contains(e.Location) && !_console.KainosIsTxVfo(_rx);
            bool overListen = _listenRect.Contains(e.Location);
            if (overListen != _hoverListen) { _hoverListen = overListen; Invalidate(); }
            if (overListen) { Cursor = Cursors.Hand; return; }
            Cursor = h >= 0 || overTx || _pinRect.Contains(e.Location) || _antRect.Contains(e.Location) ? Cursors.Hand : overDigit ? Cursors.IBeam : inDragArea(e.Location) ? Cursors.SizeAll : Cursors.Default;
            if (h != _hoverTab || overTx != _hoverTx) { _hoverTab = h; _hoverTx = overTx; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hoverTab = -1; _hoverTx = false; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (_showTabs && _badgeRect.Contains(e.Location)) { BadgeClicked?.Invoke(); return; }      // the letter: full flag or one line
            if (_listenRect.Contains(e.Location)) { _console.KainosToggleListenB(); Invalidate(); return; }      // hear VFO B in split
            if (_pinRect.Contains(e.Location)) { PinClicked?.Invoke(); return; }                               // back on its VFO
            if (_txRect.Contains(e.Location)) { _console.KainosSetTxVfo(_rx); Invalidate(); return; }
            if (_antRect.Contains(e.Location)) { _console.KainosToggleAltRx(); Invalidate(); return; }       // main antenna / Alt RX
            if (_freqRect.Contains(e.Location)) { beginEdit(); return; }
            if (inDragArea(e.Location)) { _dragY = Cursor.Position.Y; _dragX = Cursor.Position.X; Capture = true; return; }
            if (!tabRow) return;
            for (int i = 0; i < Tabs.Length; i++)
                if (_tabRects[i].Contains(e.Location)) { TabClicked?.Invoke(Tabs[i]); return; }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!Dragging) return;
            _dragY = int.MinValue;
            Capture = false;
            DragEnded?.Invoke();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (Dragging && !Capture) { _dragY = int.MinValue; DragEnded?.Invoke(); }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button == MouseButtons.Left && inDragArea(e.Location)) DragReset?.Invoke();
        }
    }

    // A Kainos number bound to a Thetis NumericUpDown (RIT, XIT): its label and value, with - and + (its increment),
    // the mouse wheel over it the same; Thetis's ValueChanged does the rest
    internal class KainosUpDown : Control
    {
        private readonly NumericUpDown _target;
        private readonly string _label, _unit;
        private readonly bool _signed;     // +120 / -120 (offsets) or plain numbers
        private RectangleF _minus, _plus;
        private int _hover;     // -1 minus, +1 plus

        // what - / + and the wheel move it by, to whole steps (0: the target's own Increment). The AM carrier box steps
        // by 0.1 in Setup, too fine for these buttons (GitHub #120)
        public decimal Step { get; set; }
        // a right click on it (the AM carrier: open Setup there, GitHub #124)
        public Action RightClicked { get; set; }

        public KainosUpDown(NumericUpDown target, string label, string unit, bool signed = true)
        {
            _target = target;
            _signed = signed;
            _label = label;
            _unit = unit;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.FromArgb(0x06, 0x0e, 0x17);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            float b = Height, gap = KainosUI.S(4);
            _plus = new RectangleF(Width - b, 0, b, b);
            _minus = new RectangleF(Width - b * 2 - gap, 0, b, b);
            float fs = Math.Max(9f, KainosUI.S(12));
            KainosUI.DrawButton(g, _minus, "-", false, _target.Enabled, _hover == -1, KainosUI.Tone.Ice, fs);
            KainosUI.DrawButton(g, _plus, "+", false, _target.Enabled, _hover == 1, KainosUI.Tone.Ice, fs);
            using (Font f = new Font("Segoe UI", fs, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font v = new Font("Consolas", fs, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Brush dim = new SolidBrush(KainosUI.Dim))
            using (Brush txt = new SolidBrush(_target.Value != 0 ? KainosUI.Text : KainosUI.Faint))
            using (StringFormat sf = new StringFormat { LineAlignment = StringAlignment.Center })
            using (StringFormat sr = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Far })
            {
                g.DrawString(_label, f, dim, new RectangleF(2, 0, Math.Max(KainosUI.S(40), g.MeasureString(_label, f).Width + 4), Height), sf);
                // as many decimals as the Thetis box shows, so the two read the same (GitHub #120)
                string d = _target.DecimalPlaces > 0 ? "." + new string('0', _target.DecimalPlaces) : "";
                g.DrawString(_target.Value.ToString(_signed ? "+0" + d + ";-0" + d + ";0" + d : "0" + d) + " " + _unit, v, txt, new RectangleF(0, 0, _minus.Left - KainosUI.S(8), Height), sr);
            }
        }

        private void step(int dir)
        {
            if (!_target.Enabled || dir == 0) return;
            decimal v;
            if (Step > 0)       // to the next whole step: 25.3 goes to 26 or 25
                v = dir > 0 ? Math.Floor(_target.Value / Step) * Step + Step : Math.Ceiling(_target.Value / Step) * Step - Step;
            else
                v = _target.Value + dir * _target.Increment;
            v = Math.Max(_target.Minimum, Math.Min(_target.Maximum, v));
            if (v != _target.Value) _target.Value = v;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = _minus.Contains(e.Location) ? -1 : _plus.Contains(e.Location) ? 1 : 0;
            Cursor = h != 0 ? Cursors.Hand : Cursors.Default;
            if (h != _hover) { _hover = h; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = 0; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (_minus.Contains(e.Location)) step(-1); else if (_plus.Contains(e.Location)) step(1);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right) RightClicked?.Invoke();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            step(Math.Sign(e.Delta));
            if (e is HandledMouseEventArgs) ((HandledMouseEventArgs)e).Handled = true;
        }
    }

    // A Kainos slider bound to a Thetis PrettyTrackBar: dragging or the wheel sets its value and raises its Scroll,
    // exactly as dragging Thetis's own slider would
    internal class KainosSlider : Control
    {
        private readonly PrettyTrackBar _target;
        private readonly string _label;
        private readonly bool _compact;     // one line: label, then the track (the panadapter's bar)
        private readonly Timer _follow;
        private int _shownValue = int.MinValue;

        protected override void Dispose(bool disposing) { if (disposing) _follow.Dispose(); base.Dispose(disposing); }
        private static readonly System.Reflection.MethodInfo _onScroll = typeof(PrettyTrackBar).GetMethod("OnScroll",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, new[] { typeof(object), typeof(EventArgs) }, null);
        private bool _drag;

        public KainosSlider(PrettyTrackBar target, string label, bool compact = false)
        {
            _target = target;
            _label = label;
            _compact = compact;
            // PrettyTrackBar has no value-changed event, and Thetis moves pan / zoom from the panadapter too: follow it
            _follow = new Timer { Interval = 150 };
            _follow.Tick += (s, e) => { if ((_target.Value != _shownValue || autoOn != _shownAuto) && IsHandleCreated && Visible) Invalidate(); };
            _follow.Start();
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.FromArgb(0x06, 0x0e, 0x17);
            Cursor = Cursors.Hand;
        }

        private float labelWidth { get { return _compact ? KainosUI.S(_label.Length > 3 ? 40 : 30) : 0; } }

        private RectangleF track
        {
            get
            {
                if (_compact) return new RectangleF(labelWidth + KainosUI.S(6), Height / 2f - KainosUI.S(2), Width - labelWidth - KainosUI.S(12), KainosUI.S(4));
                return new RectangleF(KainosUI.S(6), Height - KainosUI.S(14), Width - KainosUI.S(12), KainosUI.S(4));
            }
        }

        private float norm { get { int span = Math.Max(1, _target.Maximum - _target.Minimum); return (_target.Value - _target.Minimum) / (float)span; } }

        // the most UI scale it's drawn at (0: no limit); the bar under the panadapter stops at KainosUI.BarMaxScale
        public float MaxScale;

        // a slider with a centre (the MAIN and SUB balance under the panadapter, GitHub #83): a mark there, the fill
        // drawn out from it, the knob gold when it's exactly centred, a small catch there while dragging, and a right
        // click or double-click to centre it
        public int? Centre;
        private bool centred { get { return Centre.HasValue && _target.Value == Centre.Value; } }

        // a slider with an automatic mode, as Thetis's AGC gain has (GitHub #87): Auto says whether it's on (the knob
        // green), a right click on the track calls AutoToggle, dragging or the wheel calls ManualTouch (Thetis turns
        // auto off then), and a right click on the label calls LabelRightClick (the settings page)
        public Func<bool> Auto;
        public Action AutoToggle, ManualTouch, LabelRightClick;
        private static readonly Color AutoGreen = Color.FromArgb(0x6c, 0xc2, 0x7a);
        private bool autoOn { get { try { return Auto != null && Auto(); } catch { return false; } } }
        private bool _shownAuto;

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (KainosUI.Capped(MaxScale)) paintSlider(e.Graphics);
        }

        private void paintSlider(Graphics g)
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            if (_compact)
                using (Font f = new Font("Segoe UI", Math.Max(7f, KainosUI.S(10)), FontStyle.Bold, GraphicsUnit.Pixel))
                using (Brush b = new SolidBrush(KainosUI.Faint))
                using (StringFormat sf = new StringFormat { LineAlignment = StringAlignment.Center })
                    g.DrawString(_label, f, b, new RectangleF(2, 0, labelWidth + KainosUI.S(4), Height), sf);
            else
            using (Font f = new Font("Segoe UI", Math.Max(8f, KainosUI.S(11)), FontStyle.Regular, GraphicsUnit.Pixel))
            {
                using (Brush b = new SolidBrush(KainosUI.Dim)) g.DrawString(_label, f, b, 2, 0);
                using (Brush b = new SolidBrush(KainosUI.Text))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Far })
                    g.DrawString(_target.Value.ToString(), f, b, new RectangleF(0, 0, Width - 2, KainosUI.S(16)), sf);
            }
            _shownValue = _target.Value;
            RectangleF t = track;
            using (Brush b = new SolidBrush(KainosUI.Line)) g.FillRectangle(b, t);
            float kx = t.X + t.Width * norm;
            if (Centre.HasValue)
            {
                int span = Math.Max(1, _target.Maximum - _target.Minimum);
                float cx = t.X + t.Width * (Centre.Value - _target.Minimum) / span;
                using (Brush b = new SolidBrush(KainosUI.Ice)) g.FillRectangle(b, Math.Min(cx, kx), t.Y, Math.Abs(kx - cx), t.Height);
                using (Pen pen = new Pen(centred ? KainosUI.Gold : KainosUI.Faint, KainosUI.S(1.5f))) g.DrawLine(pen, cx, t.Y - KainosUI.S(5), cx, t.Bottom + KainosUI.S(5));
            }
            else using (Brush b = new SolidBrush(KainosUI.Ice)) g.FillRectangle(b, t.X, t.Y, t.Width * norm, t.Height);
            RectangleF knob = new RectangleF(kx - KainosUI.S(5), t.Y - KainosUI.S(5), KainosUI.S(10), KainosUI.S(14));
            _shownAuto = autoOn;
            using (System.Drawing.Drawing2D.GraphicsPath p = KainosUI.RoundedRect(knob, KainosUI.S(2)))
            {
                using (Brush b = new SolidBrush(_shownAuto ? AutoGreen : centred ? KainosUI.Gold : KainosUI.Text)) g.FillPath(b, p);
                using (Pen pen = new Pen(KainosUI.Steel)) g.DrawPath(pen, p);
            }
        }

        private void setFromX(int x)
        {
            RectangleF t;
            using (KainosUI.Capped(MaxScale)) t = track;
            float n = Math.Max(0, Math.Min(1, (x - t.X) / t.Width));
            int v = _target.Minimum + (int)Math.Round(n * (_target.Maximum - _target.Minimum));
            // the catch: within 3 % of the centre, it's the centre
            if (Centre.HasValue && Math.Abs(v - Centre.Value) <= Math.Max(1, (_target.Maximum - _target.Minimum) * 3 / 100)) v = Centre.Value;
            setValue(v);
        }

        private void setValue(int v)
        {
            v = Math.Max(_target.Minimum, Math.Min(_target.Maximum, v));
            if (v == _target.Value) return;
            _target.Value = v;
            _onScroll?.Invoke(_target, new object[] { _target, EventArgs.Empty });
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { ManualTouch?.Invoke(); _drag = true; setFromX(e.X); }
            else if (e.Button == MouseButtons.Right)
            {
                if (LabelRightClick != null && onLabel(e.Location)) { LabelRightClick(); return; }
                if (AutoToggle != null) { AutoToggle(); Invalidate(); return; }
                if (Centre.HasValue) setValue(Centre.Value);
            }
        }

        // the label: the top line (above the track), or the part left of the track on a one-line slider
        private bool onLabel(Point p)
        {
            RectangleF t;
            using (KainosUI.Capped(MaxScale)) t = track;
            return _compact ? p.X < t.X : p.Y < t.Y - KainosUI.S(6);
        }
        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button == MouseButtons.Left && Centre.HasValue) { _drag = false; setValue(Centre.Value); }
        }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (_drag) setFromX(e.X); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _drag = false; }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ManualTouch?.Invoke();
            setValue(_target.Value + Math.Sign(e.Delta));
            if (e is HandledMouseEventArgs) ((HandledMouseEventArgs)e).Handled = true;
        }
    }
}
