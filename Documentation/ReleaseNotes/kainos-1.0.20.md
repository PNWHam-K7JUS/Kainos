# Kainos 1.0.20

Based on Thetis 2.10.3.15. See the [Kainos wiki](https://github.com/PNWHam-K7JUS/Kainos/wiki) for how to use everything below. Thank you to everyone who reported these, especially Haswell0182, Misfit-138, Sam NR4A and KE3CI.

**New**
- **Small updates.** From the next release on, **Update now** downloads only the files that changed, usually just Kainos.exe (about 5 MB instead of the 110 MB installer), while Kainos keeps running. Then choose **Restart now** (Kainos closes, updates in a few seconds and reopens with the same shortcut settings) or **When I close Kainos**. Windows asks for permission once, because Kainos is in Program Files. If a file can't be replaced, everything already copied is put back, so Kainos is never left half-updated. The full installer is still offered next to it. 1.0.20 itself is a full install, because it brings the updater.

**Fixed**
- **The spacebar couldn't stop transmit when a floating meter appeared on TX** (GitHub #133). A meter container in its own window, set to show on TX only, took the keyboard from Kainos, so the second press of the spacebar didn't stop transmit. The meter now appears without taking the keyboard.
- **The panadapter could still stay blank after a DirectX error** (GitHub #136). The restart added in 1.0.19 could be refused by Windows; Kainos now clears the old display away properly, tries a fresh window if needed, and tells you if it really can't start it again.
- **The quick recall buttons next to Band stack were blank** (GitHub #135) with skins such as W1AEX Blue Mix, K2GX, K9CDR and OE3IDE. They now show < V > with every skin.
- **Diversity's VFO Sync button often didn't light up when on** (GitHub #139). It's green when on again.

## Installing

Run **Kainos-1.0.20-x64.msi**. It replaces any earlier Kainos version and keeps your settings. Kainos installs alongside Thetis and doesn't change it.

No module updates this time.
