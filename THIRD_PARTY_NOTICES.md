# Third-party notices

GameOverlay bundles or uses the following components.

## Intel PresentMon (bundled: tools/PresentMon.exe)
- Source: https://github.com/GameTechDev/PresentMon
- License: MIT, Copyright (C) 2017-2024 Intel Corporation. Full text: tools/PresentMon-LICENSE.txt

## LibreHardwareMonitorLib
- Source: https://github.com/LibreHardwareMonitor/LibreHardwareMonitor
- License: Mozilla Public License 2.0 (MPL-2.0). The library is used unmodified; its source is available at the address above.

## H.NotifyIcon / H.NotifyIcon.Wpf
- Source: https://github.com/HavenDV/H.NotifyIcon
- License: MIT

## .NET runtime and WPF
- Source: https://github.com/dotnet/runtime, https://github.com/dotnet/wpf
- License: MIT, Copyright (c) .NET Foundation and Contributors

## PawnIO (not bundled)
- Source: https://github.com/namazso/PawnIO
- The kernel driver LibreHardwareMonitor needs for CPU sensors. It is not shipped with GameOverlay; the installer
  only offers to install it with winget (`namazso.PawnIO`) when it is missing.
