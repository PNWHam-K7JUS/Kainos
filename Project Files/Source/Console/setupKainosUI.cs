/*  setupKainosUI.cs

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
using System.Windows.Forms;

namespace Thetis
{
    // Setup > Appearance > Kainos: the console layout (Classic or Kainos)
    public partial class Setup
    {
        // for the built-in spotting: the callsign Thetis already has (TCI's own callsign, else Discord's), and Thetis's
        // "show spots on the panadapter" option (TCI spots), which Kainos's spots use too
        internal string KainosOtherCallsign
        {
            get
            {
                string c = txtOwnCallsign.Text.Trim();
                return c.Length >= 3 ? c : txtDiscordCallsign.Text.Trim();
            }
        }
        internal bool KainosShowSpots
        {
            get { return chkShowTCISpots.Checked; }
            set { if (chkShowTCISpots.Checked != value) chkShowTCISpots.Checked = value; }
        }

        // the PA profile list, for the console's PA PROFILE tab
        internal ComboBox KainosPAProfileCombo { get { return comboPAProfile; } }

        private TabPage tpAppearanceKainos;
        private ComboBoxTS comboKainosLayout, comboKainosUIScale, comboKainosBackdropLogo;
        private CheckBoxTS chkKainosBackdrop, chkKainosPanColours;
        // saved with the options: which right-column tabs are on, and the METERS tab's meter container
        private ComboBoxTS comboKainosFlagOpacity, comboKainosWheel;
        private TextBoxTS txtKainosFlags;
        private TextBoxTS txtKainosColumnTabs, txtKainosMeterId, txtKainosMeterType, txtKainosFtdxOffered, txtKainosRtty, txtKainosCw, txtKainosRttyMacros, txtKainosCwMacros, txtKainos3D, txtKainosLayoutSet, txtKainosSpots, txtKainosKiwi, txtKainosScope, txtKainosCompact, txtKainosVst, txtKainosTermHeight, txtKainosAutoNotch;
        private bool _kainosSettingsHooked;
        // true while applyKainosUI hands the saved settings to the console. Restoring one (the CW or RTTY squelch, say)
        // can save its window's settings, which copied every console value back into these boxes, including the ones
        // not handed over yet (still empty), so the CW and RTTY macros, spots, Kiwi, flags ... were lost at start-up
        // (GitHub #30). The boxes already hold what was saved, so nothing is copied back until they've all been read.
        private bool _kainosApplyingUI;

        private void addKainosUITab()
        {
            tpAppearanceKainos = new TabPage("Kainos")
            {
                Name = "tpAppearanceKainos",
                BackColor = SystemColors.Control,
                Padding = new Padding(3)
            };

            GroupBoxTS grp = new GroupBoxTS { Name = "grpKainosLayout", Text = "Console layout", Location = new Point(8, 8), Size = new Size(430, 150) };
            comboKainosLayout = new ComboBoxTS
            {
                Name = "comboKainosLayout",
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new Point(100, 24),
                Size = new Size(120, 21)
            };
            comboKainosLayout.Items.AddRange(new object[] { "Classic", "Kainos" });
            comboKainosLayout.SelectedIndex = 1;      // Kainos by default (a fresh install, or settings brought over from Thetis, which has no such setting)
            toolTip1.SetToolTip(comboKainosLayout, "Classic: the Thetis console exactly as your skin draws it.\r\n" +
                "Kainos: the console in the Kainos colours. Switch back to Classic at any time.");
            comboKainosLayout.SelectedIndexChanged += (s, e) => { if (!initializing) applyKainosUI(); };
            grp.Controls.Add(avLabel("Layout", 14, 27));
            grp.Controls.Add(comboKainosLayout);
            comboKainosUIScale = new ComboBoxTS
            {
                Name = "comboKainosUIScale",
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new Point(320, 24),
                Size = new Size(90, 21)
            };
            comboKainosUIScale.Items.AddRange(new object[] { "75%", "90%", "100%", "110%", "125%", "150%", "175%", "200%" });
            comboKainosUIScale.SelectedIndex = 2;
            toolTip1.SetToolTip(comboKainosUIScale, "Size of the Kainos layout's own controls (the left dock, and the right column and slice flags\r\n" +
                "as they arrive), on top of Windows's display scaling.");
            comboKainosUIScale.SelectedIndexChanged += (s, e) => { if (!initializing) applyKainosUI(); };
            grp.Controls.Add(avLabel("UI scale", 250, 27));
            grp.Controls.Add(comboKainosUIScale);
            // the mouse wheel over the right-hand column (GitHub #4)
            comboKainosWheel = new ComboBoxTS { Name = "comboKainosWheel", DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(100, 54), Size = new Size(310, 21) };
            comboKainosWheel.Items.AddRange(new object[] { "Scrolls the column (Ctrl+wheel adjusts)", "Adjusts the control under it (Ctrl+wheel scrolls)" });
            comboKainosWheel.SelectedIndex = 0;
            toolTip1.SetToolTip(comboKainosWheel, "The mouse wheel over the right-hand column.\r\n" +
                "Scrolls the column: the wheel always scrolls the column; hold Ctrl to change the slider or list under the pointer.\r\n" +
                "Adjusts the control: the wheel changes a slider, list, drop-down or number under the pointer and scrolls the\r\n" +
                "column anywhere else; hold Ctrl to scroll the column wherever the pointer is.");
            comboKainosWheel.SelectedIndexChanged += (s, e) => { if (!initializing) applyKainosUI(); };
            grp.Controls.Add(avLabel("Mouse wheel", 14, 57));
            grp.Controls.Add(comboKainosWheel);
            // GitHub #47 (N2FI): the menu bar out of the way until it's wanted (consoleKainosMenuHide.cs)
            chkKainosMenuAutoHide = new CheckBoxTS { Name = "chkKainosMenuAutoHide", Text = "Hide the menu bar until the pointer is at the top (Kainos layout)", Location = new Point(14, 82), AutoSize = true, Checked = false };
            toolTip1.SetToolTip(chkKainosMenuAutoHide, "In Kainos layout the menu bar is hidden and the panadapter takes its place.\r\n" +
                "Point at the top edge of the console (or hold Alt) and it slides in over the panadapter; it goes again\r\n" +
                "when the pointer leaves it. Classic keeps its menu bar.");
            chkKainosMenuAutoHide.CheckedChanged += (s, e) => { if (!initializing) applyKainosUI(); };
            grp.Controls.Add(chkKainosMenuAutoHide);
            LabelTS note = avLabel("Kainos: the Kainos colours, with the left-hand column of buttons, the right-hand column of " +
                "tabs, the slice flags and the bar under the panadapter. Classic: Thetis's console exactly as your skin draws it.", 14, 106);
            note.AutoSize = false;
            note.Size = new Size(404, 40);
            grp.Controls.Add(note);
            tpAppearanceKainos.Controls.Add(grp);

            // the panadapter's backdrop in Kainos layout (displayKainos.cs)
            GroupBoxTS grpPan = new GroupBoxTS { Name = "grpKainosPanadapter", Text = "Panadapter (Kainos layout)", Location = new Point(8, 166), Size = new Size(430, 140) };
            chkKainosBackdrop = new CheckBoxTS { Name = "chkKainosBackdrop", Text = "Kainos background (dark navy, with the Kainos logo behind the trace)", Location = new Point(14, 22), AutoSize = true, Checked = true };
            chkKainosBackdrop.CheckedChanged += (s, e) => { if (!initializing) applyKainosUI(); };
            // GitHub #100 (F6HQY): a skin's display picture (K2GX's world map, say) is under this
            toolTip1.SetToolTip(chkKainosBackdrop, "In Kainos layout, the panadapter's background is Kainos's dark navy with the logo.\r\n" +
                "Untick it to see your skin's own display background instead, such as a skin's picture\r\n" +
                "(K2GX's world map, for one) or the background colour in Setup > Appearance > RX Display.");
            comboKainosBackdropLogo = new ComboBoxTS { Name = "comboKainosBackdropLogo", DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(100, 50), Size = new Size(140, 21) };
            comboKainosBackdropLogo.Items.AddRange(new object[] { "Off", "Faint (6%)", "Light (12%)", "Medium (20%)" });
            comboKainosBackdropLogo.SelectedIndex = 2;
            toolTip1.SetToolTip(comboKainosBackdropLogo, "How strongly the Kainos logo shows through the panadapter's background.");
            comboKainosBackdropLogo.SelectedIndexChanged += (s, e) => { if (!initializing) applyKainosUI(); };
            chkKainosPanColours = new CheckBoxTS { Name = "chkKainosPanColours", Text = "Kainos colours (grid, labels, trace and filter; the waterfall keeps its own)", Location = new Point(14, 80), AutoSize = true, Checked = true };
            toolTip1.SetToolTip(chkKainosPanColours, "In Kainos layout, the panadapter's grid, labels, trace, fill and filter colours are Kainos's.\r\n" +
                "Your own colours (Setup > Appearance > Display) come back in Classic, or with this off.\r\n" +
                "A colour you change in Setup > Appearance > Display stays yours in Kainos layout too;\r\n" +
                "ticking this again puts all of Kainos's back.");
            chkKainosPanColours.CheckedChanged += (s, e) =>
            {
                if (initializing) return;
                if (chkKainosPanColours.Checked) console.KainosPanColoursMineClear();     // all of Kainos's colours again
                applyKainosUI();
            };
            txtKainosPanMine = new TextBoxTS { Name = "txtKainosPanMine", Visible = false, Text = "" };
            tpAppearanceKainos.Controls.Add(txtKainosPanMine);
            txtKainosQmb = new TextBoxTS { Name = "txtKainosQmb", Visible = false, Text = "" };     // quick memory bank (D#123)
            tpAppearanceKainos.Controls.Add(txtKainosQmb);
            txtKainosFreeMeters = new TextBoxTS { Name = "txtKainosFreeMeters", Visible = false, Text = "" };     // meter containers out of the column (#97)
            tpAppearanceKainos.Controls.Add(txtKainosFreeMeters);
            kainosHookPanColourChanges();
            grpPan.Controls.Add(chkKainosPanColours);
            grpPan.Controls.Add(chkKainosBackdrop);
            grpPan.Controls.Add(avLabel("Logo", 14, 53));
            grpPan.Controls.Add(comboKainosBackdropLogo);
            // the slice flags: how much shows through them while the mouse isn't over them (GitHub issue #2)
            comboKainosFlagOpacity = new ComboBoxTS { Name = "comboKainosFlagOpacity", DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(100, 108), Size = new Size(140, 21) };
            comboKainosFlagOpacity.Items.AddRange(new object[] { "Solid", "90%", "75%", "60%", "45%", "Off (VFO tab only)" });
            comboKainosFlagOpacity.SelectedIndex = 2;
            toolTip1.SetToolTip(comboKainosFlagOpacity, "How solid the slice flags on the panadapter are while the mouse isn't over them, so spots and\r\n" +
                "markers behind them show through. A flag is solid while the mouse is over it.\r\n" +
                "Drag a flag by its face to move it down the panadapter, or sideways to pin it anywhere on it (it then\r\n" +
                "stays put instead of following its VFO); click its pin, or double-click its face, to put it back.\r\n" +
                "Off: no flags on the panadapter; the right-hand column's VFO tab has them.");
            comboKainosFlagOpacity.SelectedIndexChanged += (s, e) => { if (!initializing) applyKainosUI(); };
            grpPan.Controls.Add(avLabel("Slice flags", 14, 111));
            grpPan.Controls.Add(comboKainosFlagOpacity);
            txtKainosFlags = new TextBoxTS { Name = "txtKainosFlags", Visible = false, Text = "" };
            tpAppearanceKainos.Controls.Add(txtKainosFlags);
            tpAppearanceKainos.Controls.Add(grpPan);

            txtKainosColumnTabs = new TextBoxTS { Name = "txtKainosColumnTabs", Visible = false, Text = "meters,band" };
            txtKainosMeterId = new TextBoxTS { Name = "txtKainosMeterId", Visible = false, Text = "" };
            txtKainosMeterType = new TextBoxTS { Name = "txtKainosMeterType", Visible = false, Text = "ANANMM" };
            txtKainosFtdxOffered = new TextBoxTS { Name = "txtKainosFtdxOffered", Visible = false, Text = "" };
            tpAppearanceKainos.Controls.Add(txtKainosColumnTabs);
            tpAppearanceKainos.Controls.Add(txtKainosMeterId);
            tpAppearanceKainos.Controls.Add(txtKainosMeterType);
            tpAppearanceKainos.Controls.Add(txtKainosFtdxOffered);
            txtKainosRtty = new TextBoxTS { Name = "txtKainosRtty", Visible = false, Text = "" };
            tpAppearanceKainos.Controls.Add(txtKainosRtty);
            txtKainosCw = new TextBoxTS { Name = "txtKainosCw", Visible = false, Text = "" };
            tpAppearanceKainos.Controls.Add(txtKainosCw);
            txtKainosRttyMacros = new TextBoxTS { Name = "txtKainosRttyMacros", Visible = false, Text = "" };
            txtKainosCwMacros = new TextBoxTS { Name = "txtKainosCwMacros", Visible = false, Text = "" };
            tpAppearanceKainos.Controls.Add(txtKainosRttyMacros);
            tpAppearanceKainos.Controls.Add(txtKainosCwMacros);
            txtKainos3D = new TextBoxTS { Name = "txtKainos3D", Visible = false, Text = "" };
            tpAppearanceKainos.Controls.Add(txtKainos3D);
            // set once Kainos has made the Kainos layout the starting layout (see applyKainosUI)
            txtKainosLayoutSet = new TextBoxTS { Name = "txtKainosLayoutSet", Visible = false, Text = "" };
            tpAppearanceKainos.Controls.Add(txtKainosLayoutSet);
            txtKainosSpots = new TextBoxTS { Name = "txtKainosSpots", Visible = false, Text = "" };
            tpAppearanceKainos.Controls.Add(txtKainosSpots);
            txtKainosKiwi = new TextBoxTS { Name = "txtKainosKiwi", Visible = false, Text = "" };
            tpAppearanceKainos.Controls.Add(txtKainosKiwi);
            txtKainosScope = new TextBoxTS { Name = "txtKainosScope", Visible = false, Text = "" };
            tpAppearanceKainos.Controls.Add(txtKainosScope);
            txtKainosCompact = new TextBoxTS { Name = "txtKainosCompact", Visible = false, Text = "" };
            tpAppearanceKainos.Controls.Add(txtKainosCompact);
            txtKainosVst = new TextBoxTS { Name = "txtKainosVst", Visible = false, Text = "" };
            tpAppearanceKainos.Controls.Add(txtKainosVst);
            // the docked terminal's height (RTTY, CW, modules), dragged with the bar above it
            txtKainosTermHeight = new TextBoxTS { Name = "txtKainosTermHeight", Visible = false, Text = "" };
            tpAppearanceKainos.Controls.Add(txtKainosTermHeight);
            // AUTO NOTCH on / off per receiver (consoleKainosAutoNotch.cs)
            txtKainosAutoNotch = new TextBoxTS { Name = "txtKainosAutoNotch", Visible = false, Text = "" };
            tpAppearanceKainos.Controls.Add(txtKainosAutoNotch);
            addKainosWizardControls(tpAppearanceKainos);       // setupKainosWizard.cs

            tcAppearance.Controls.Add(tpAppearanceKainos);
        }

        // The Display tab's colour buttons and alpha sliders for the colours Kainos layout swaps (consoleKainosPanColours.cs):
        // one the user changes there is theirs from then on (GitHub #112). Only while Setup is open and not loading, as
        // the buttons also say Changed when the saved colours are put into them.
        private TextBoxTS txtKainosPanMine;
        private TextBoxTS txtKainosQmb, txtKainosFreeMeters;
        private CheckBoxTS chkKainosMenuAutoHide;

        private void kainosHookPanColourChanges()
        {
            var map = new List<Tuple<string, Control[]>>
            {
                Tuple.Create("grid", new Control[] { clrbtnGrid, tbGridCourseAlpha }),
                Tuple.Create("hgrid", new Control[] { clrbtnHGridColor, tbHGridColorAlpha }),
                Tuple.Create("gridfine", new Control[] { clrbtnGridFine, tbGridFineAlpha }),
                Tuple.Create("gridtext", new Control[] { clrbtnText }),
                Tuple.Create("line", new Control[] { clrbtnDataLine, tbDataLineAlpha }),
                Tuple.Create("fill", new Control[] { clrbtnDataFill, tbDataFillAlpha }),
                Tuple.Create("peaksfill", new Control[] { clrbtnActiveSpectralPeak, tbActiveSpectralPeakAlpha }),
                Tuple.Create("filter", new Control[] { clrbtnFilter, tbRX1FilterAlpha }),
                Tuple.Create("txfilter", new Control[] { clrbtnTXFilter }),
            };
            foreach (var m in map)
            {
                string name = m.Item1;
                EventHandler mine = (s, e) => { if (!initializing && Visible) console.KainosPanColourMine(name); };
                foreach (Control c in m.Item2)
                {
                    if (c is ColorButton) ((ColorButton)c).Changed += mine;
                    else if (c is TrackBar) ((TrackBar)c).Scroll += mine;
                }
            }
        }

        // called from ForceAllEvents at startup, and when the setting changes
        private bool _kainosVstLoaded;

        private void applyKainosUI()
        {
            // Kainos is the starting layout. A fresh install already defaults to it; settings from an earlier Kainos
            // test build (which defaulted to Classic) or brought over from Thetis are switched to it once, the first
            // time this version starts. After that the user's choice is kept.
            if (txtKainosLayoutSet.Text != "1")
            {
                txtKainosLayoutSet.Text = "1";
                if (comboKainosLayout.SelectedIndex != 1) comboKainosLayout.SelectedIndex = 1;
            }
            if (!_kainosSettingsHooked)
            {
                _kainosSettingsHooked = true;
                console.KainosSettingsChanged += (s, e) =>
                {
                    if (_kainosApplyingUI) return;
                    txtKainosColumnTabs.Text = console.KainosColumnTabs;
                    txtKainosMeterId.Text = console.KainosMeterId;
                    txtKainosMeterType.Text = console.KainosMeterType;
                    txtKainosFtdxOffered.Text = console.KainosFtdxOffered ? "1" : "";
                    txtKainosRtty.Text = console.KainosRttySettings;
                    txtKainosCw.Text = console.KainosCwSettings;
                    txtKainosRttyMacros.Text = console.KainosRttyMacros;
                    txtKainosCwMacros.Text = console.KainosCwMacros;
                    txtKainos3D.Text = console.Kainos3DSettings;
                    txtKainosSpots.Text = console.KainosSpotSettings;
                    txtKainosKiwi.Text = console.KainosKiwiSettings;
                    txtKainosScope.Text = console.KainosScopeSettings;
                    txtKainosCompact.Text = console.KainosCompactSettings;
                    txtKainosVst.Text = KainosVst.Settings;
                    txtKainosFlags.Text = console.KainosFlagSettings;
                    txtKainosTermHeight.Text = console.KainosTermHeightSetting;
                    txtKainosAutoNotch.Text = console.KainosAutoNotchSettings;
                    txtKainosNnr.Text = console.KainosNnrSettings;
                    txtKainosPanMine.Text = console.KainosPanColoursMine;
                    txtKainosQmb.Text = console.KainosQmbSettings;
                    txtKainosFreeMeters.Text = console.KainosFreeMeters;
                };
            }
            _kainosApplyingUI = true;
            try
            {
                console.KainosColumnTabs = txtKainosColumnTabs.Text;
                console.KainosMeterId = txtKainosMeterId.Text;
                console.KainosMeterType = string.IsNullOrEmpty(txtKainosMeterType.Text) ? "ANANMM" : txtKainosMeterType.Text;
                console.KainosFtdxOffered = txtKainosFtdxOffered.Text == "1";
                console.KainosRttySettings = txtKainosRtty.Text;
                console.RttyLoadSettings();
                console.KainosAutoNotchSettings = txtKainosAutoNotch.Text;
                console.KainosAutoNotchLoad();
                console.KainosNnrSettings = txtKainosNnr.Text;
                console.KainosPanColoursMine = txtKainosPanMine.Text;
                console.KainosNnrLoad();
                console.KainosQmbSettings = txtKainosQmb.Text;
                console.KainosQmbLoad();
                console.KainosFreeMeters = txtKainosFreeMeters.Text;
                console.KainosCwSettings = txtKainosCw.Text;
                console.CwLoadSettings();
                console.KainosRttyMacros = txtKainosRttyMacros.Text;
                console.KainosCwMacros = txtKainosCwMacros.Text;
                console.RttyMacrosLoaded();
                console.CwMacrosLoaded();
                console.Kainos3DSettings = txtKainos3D.Text;
                console.Kainos3DLoad();
                console.KainosSpotSettings = txtKainosSpots.Text;
                console.KainosSpotsLoad();
                console.KainosKiwiSettings = txtKainosKiwi.Text;
                console.KiwiLoadSettings();
                console.KainosScopeSettings = txtKainosScope.Text;
                console.KainosScopeLoad();
                console.KainosCompactSettings = txtKainosCompact.Text;
                console.KainosCompactLoad();
                if (!_kainosVstLoaded)
                {
                    // the transmit chain's VST3 plugin, once at start-up
                    _kainosVstLoaded = true;
                    KainosVst.Changed += (s, e) => console.KainosRaiseSettingsChanged();
                    if (KainosVst.Available) KainosVst.LoadSettings(console, txtKainosVst.Text);
                }
                console.KainosFlagSettings = txtKainosFlags.Text;
                console.KainosTermHeightSetting = txtKainosTermHeight.Text;
            }
            finally { _kainosApplyingUI = false; }
            if (chkKainosBrightText != null && KainosUI.BrightText != chkKainosBrightText.Checked) KainosUI.SetBrightText(chkKainosBrightText.Checked);     // GitHub #94
            console.KainosFlagOpacity = new[] { 1.0, 0.9, 0.75, 0.6, 0.45, 0.0 }[Math.Max(0, comboKainosFlagOpacity.SelectedIndex)];
            KainosWheelFilter.AdjustFirst = comboKainosWheel.SelectedIndex == 1;
            Display.KainosBackdrop = chkKainosBackdrop.Checked;
            Display.KainosBackdropLogo = new[] { 0f, 0.06f, 0.12f, 0.20f }[Math.Max(0, comboKainosBackdropLogo.SelectedIndex)];
            comboKainosBackdropLogo.Enabled = chkKainosBackdrop.Checked;
            console.KainosPanColours = chkKainosPanColours.Checked;
            console.KainosMenuAutoHide = chkKainosMenuAutoHide.Checked;
            applyKainosCiv();               // setupKainosCiv.cs: the amplifier link, from the saved settings
            applyKainosModules();           // setupKainosModules.cs: the installed modules (they start once the console is shown)
            kainosLicenceToCombos();        // setupKainosWizard.cs: the band plan lists from the saved licence, and the band plan to the console
            int pct;
            if (int.TryParse(comboKainosUIScale.Text.TrimEnd('%'), out pct)) KainosUI.SetScalePercent(pct);
            console.KainosLayout = comboKainosLayout.SelectedIndex == 1;
            console.KainosPanColoursApply();
        }
    }
}
