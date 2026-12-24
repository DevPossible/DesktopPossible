# Third-Party Notices

DesktopPossible incorporates third-party libraries, upstream code, and
media assets. This document provides attribution and license information.

## Upstream Code Lineage

DesktopPossible is a hard fork of **Desktop Frames +** (MIT) by
limbo666 / Nikos Georgousis, which is itself a continuation of **BirdyFences**
(MIT) by HakanKokcu.

- Desktop Frames +: https://github.com/limbo666/DesktopFramesPlus
- BirdyFences by HakanKokcu (original project)

The full MIT copyright notices for both upstream projects are retained in this
repository's [LICENSE](LICENSE) file.

## Newtonsoft.Json

**License:** MIT

JSON serialization library used for configuration, profiles, and the remote
manifest.

- Version: 13.0.1
- Repository: https://github.com/JamesNK/Newtonsoft.Json
- License: https://github.com/JamesNK/Newtonsoft.Json/blob/master/LICENSE.md

## Microsoft Edge WebView2 SDK (Desktop Widgets plugin)

**License:** BSD 3-Clause (Microsoft).

The optional Desktop Widgets plugin redistributes `Microsoft.Web.WebView2` 1.0.4314.35,
including managed controls and the native loader. Its complete license and bundled
dependency notices are in [WEBVIEW2-NOTICES.txt](src/DesktopPossible.Widgets/WEBVIEW2-NOTICES.txt),
also shipped inside `Plugins/Widgets`. The Evergreen browser runtime is installed
separately and is not bundled with DesktopPossible.

- Package: https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.4314.35
- Documentation: https://learn.microsoft.com/en-us/microsoft-edge/webview2/

## Windows Script Host / Shell32 (COM)

The application references the Windows Script Host object model
(`IWshRuntimeLibrary`) and the Windows Shell (Shell32) via COM. These are
components of the Microsoft Windows operating system; they are consumed at
runtime from the user's OS installation and are **not redistributed** with this
application.

---

For the complete license text of each dependency, refer to the links above or
the license files included in the respective NuGet packages.
