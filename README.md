# NeatRAM
Portable 64-bit Windows memory monitor and working-set utility by Clarence Apat.

Run .\build.ps1 from PowerShell on 64-bit Windows with the .NET Framework 4.x C# compiler. Open dist\NeatRAM-v1.4.exe. NeatRAM is portable: run the built .exe directly. No installer or third-party packages are required.

**Start with Windows** is optional. When enabled, NeatRAM starts in the system tray at sign-in and shows live physical RAM usage. Clicking **X** hides the window without stopping the tray meter. Click the tray icon to reopen the window, or right-click it and select **Exit NeatRAM** to quit. When Start with Windows is off, **X** exits the app.

Auto-clean is off on launch and must be explicitly enabled and confirmed. Cleanup may temporarily slow affected apps and does not increase RAM speed.

**v1.4:** In Settings, **Skip cleanup confirmation** is off by default. Turning it on asks you to acknowledge that manual **Clean RAM** will start immediately, for the selected app or **All open apps**. Cancel keeps alerts enabled; turning Skip off restores them. This setting does not start cleanup and does not bypass the separate Auto-clean confirmation.

Source is available under the MIT License. No prebuilt executable is distributed here.

## Screenshots

Screenshots are from an earlier build and do not show the v1.4 switch.

| Light mode | Dark mode |
| :---: | :---: |
| ![NeatRAM v1.2 in Light mode](NeatRAM-Light.png) | ![NeatRAM v1.2 in Dark mode](NeatRAM-Dark.png) |

| Settings (Dark mode) | About (Dark mode) |
| :---: | :---: |
| ![Settings with the RAM threshold value in white](NeatRAM-Dark-Settings.png) | ![NeatRAM About panel in Dark mode](NeatRAM-Dark-About.png) |

## License

[MIT License](LICENSE.md). Copyright (c) 2026 Clarence Apat.
