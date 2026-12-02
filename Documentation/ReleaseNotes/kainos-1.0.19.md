# Kainos 1.0.19

Based on Thetis 2.10.3.15. See the [Kainos wiki](https://github.com/PNWHam-K7JUS/Kainos/wiki) for how to use everything below. Almost everything in this release came from your reports and ideas: thank you, especially Misfit-138, W3UB, Sam NR4A, F6HQY, N2FI, F4GMS, Juha NI2M, VE2XK, RdoDoc, G4ZAL and KE3CI.

**New**
- **Put a meter anywhere on the screen** (GitHub #97, #100). Right-click a meter container's tab (METER 2 and so on) or the METERS tab and choose **Place it on the screen (out of the column)**. It then sits on the console over the panadapter: drag it by its title bar, and size the big meter by its corner. Right-click it and choose **Back into the Kainos column** to return it to the exact tab place it left, even after a restart.
- **Hide the menu bar** (GitHub #47). Setup > Appearance > Kainos > **Hide the menu bar until the pointer is at the top** (off by default). In the Kainos layout the panadapter takes the menu bar's room. Point at the top edge, or hold Alt, to show it.
- **Quick memory holds five** (Discussion #123). SAVE on the VFO SYNC tab keeps the last five frequencies, with mode and filter. RESTORE steps through them, and a right-click shows the list.
- **Hold the spacebar to transmit** (GitHub #122). Setup > Keyboard > SpaceBar PTT > **Hold to talk** (off by default): hold to transmit, let go to stop. TX also stops if Kainos loses the focus while the key is down.
- **The Kiwi and Digi Modes in Classic** (GitHub #121, Discussion #54). Classic's menu bar has **Kiwi** (the KIWI tab in its own window, "Kiwi ●" while one plays) and the Digi Modes menu.
- **The Kiwi follows your RX filter** (Discussion #128) in SSB, digital and AM, up to the Kiwi's ±5.9 kHz.
- **RX filter follows the TX profile** (GitHub #119). Setup > Transmit, off by default: loading a TX profile sets RX1's filter to the profile's TX filter.
- **KAINOS AUDIO RX and KAINOS AUDIO TX** are separate tabs (GitHub #118), so you can hide the side you don't use.
- **Turn Kainos's own spots off, from Classic too** (GitHub #129). Setup > Appearance > Kainos > **Kainos spots**: DX cluster / RBN and POTA.
- **NNR in a meter container's buttons** (GitHub #116). Setup > Appearance > Meters/Gadgets > Other Buttons.
- **Right-click AM CARRIER** on the TX tab to open its Setup page (GitHub #124).

**Fixed**
- **The panadapter and waterfall stayed blank after a DirectX error** (GitHub #130), for example after a driver reset or a monitor waking. Kainos now restarts the display by itself.
- **AM CARRIER's - / + moved it by 0.1 %** (GitHub #120). They now move it by a whole 1 %, and the TX tab shows the same decimals as Setup.
- **An error when closing Kainos** after switching from Classic back to the Kainos layout with FT8 or SSTV open.

## Installing

Run **Kainos-1.0.19-x64.msi**. It replaces any earlier Kainos version and keeps your settings. Kainos installs alongside Thetis and doesn't change it.

No module updates this time.
