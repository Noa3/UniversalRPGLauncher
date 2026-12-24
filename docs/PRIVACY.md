# Privacy statement

UniversalRPG is a local application. This statement describes the current code.

- **No telemetry, no accounts, no ads.** The app sends no analytics or crash reports. Any future crash report stays on the device until you copy it yourself.
- **Your games stay on your device.** Imported games, the library (`user://library.cfg`) and save data live in the app's own storage and are never uploaded.
- **Imported content is treated as untrusted.** Archives are extracted with size, count and path limits; game scripts run inside a sandbox (see `docs/IMPORT_SECURITY.md`).
- **One network feature:** downloading the RPG Maker runtime package (RTP) when a game needs it, only after you start that action. The download goes to the host listed in the RTP catalogue in the source code (`project/src/rm2k/rtp/RtpHoler.cs`); no personal data is sent.
- **Android:** the app requests no runtime permissions. Games are imported through the system file picker (Storage Access Framework), which gives access only to what you choose.
- **GitHub:** downloads come from GitHub Releases and are subject to GitHub's own privacy policy.

Contact: open an issue at <https://github.com/Noa3/UniversalRPGLauncher/issues>.
