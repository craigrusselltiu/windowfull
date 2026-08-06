<div align="center">
  <img src="extension/icons/windowfull.svg" width="96" height="96" alt="Windowfull logo">
  <h1>Windowfull</h1>
  <p><strong>All page. Still a window.</strong></p>
  <p>Give a Chrome tab the fullscreen feeling without surrendering the normal Windows desktop.</p>
</div>

> [!IMPORTANT]
> Windowfull is an early Windows-only release. Save important form work before trying a new browser-window utility.

## What it does

Press <kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>F</kbd> in a normal Chrome tab. Windowfull moves that tab into a popup at the same bounds, removes the visible frame, and floats three quiet controls over the page:

- minimize, maximize/restore, and close;
- icons only, at 25% opacity until hovered;
- drag the icon cluster to move the window;
- use the thin invisible edge to resize from any side or corner.

Press the shortcut again to return the tab to its original window and position. If that window has closed, Windowfull creates a replacement normal Chrome window.

<kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>H</kbd> completely hides or restores the controls and their click targets. Both shortcuts can be changed at `chrome://extensions/shortcuts`.

## Install

Windowfull currently uses a GitHub sideload so the extension and its small native companion can work together.

1. Download and extract the latest `Windowfull-*-win-x64.zip` from [Releases](https://github.com/craigrusselltiu/windowfull/releases).
2. Right-click `install.ps1`, choose **Run with PowerShell**, or run `powershell -ExecutionPolicy Bypass -File .\install.ps1` from the extracted folder.
3. Open `chrome://extensions` and enable **Developer mode**.
4. Select **Load unpacked** and choose the extension path printed by the installer, normally `%LOCALAPPDATA%\Programs\Windowfull\extension`.
5. Focus a normal Chrome tab and press <kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>F</kbd>.

The installer writes to `%LOCALAPPDATA%\Programs\Windowfull` and the current user's Chrome native-messaging registry key. Administrator access is neither requested nor required. Because the first release is not code-signed, Windows may ask you to confirm before running it.

To uninstall, run `uninstall.ps1`, then remove Windowfull from `chrome://extensions`.

## How it fits together

```mermaid
sequenceDiagram
    participant U as Shortcut
    participant E as Chrome extension
    participant C as Chrome windows API
    participant N as Native companion

    U->>E: Ctrl+Shift+F
    E->>N: Snapshot current Chrome HWNDs
    E->>C: Move active tab to popup
    E->>N: Attach to new matching HWND
    N->>N: Crop Chrome frame and show overlays
    U->>E: Ctrl+Shift+F again
    E->>N: Restore original window style
    E->>C: Move tab back to its origin
```

The extension is responsible for Chrome tab/window state. The .NET companion crops Chrome's painted frame at the page boundary and owns the controls and invisible resize ring. Their versioned JSON messages are framed using Chrome's standard native-messaging protocol.

## Privacy and permissions

Windowfull:

- does not read, inject into, or modify page content;
- does not request host permissions or access to every website;
- does not send URLs, titles, browsing history, or cookies to the native process;
- has no telemetry, analytics, account, or network service;
- writes a local error-only diagnostic log to `%LOCALAPPDATA%\Windowfull\logs` when a native operation fails. It contains no URLs, titles, or page data.

The extension requests `activeTab`, `nativeMessaging`, `storage`, and `notifications`. Session storage contains only Chrome window IDs, a tab ID/index, bounds, state, and control visibility. Notifications are used only for local error messages.

## Limitations

- Windows 11 x64 and current stable Google Chrome are the supported target.
- One Windowfull window is supported at a time.
- Incognito mode and preserving Windowfull mode across a complete Chrome restart are not supported yet.
- Chrome and Windowfull must run at the same privilege level. Chrome running as administrator cannot be modified by a normal user process.
- Unpacked extensions show Chrome's normal developer-mode warning.
- Native Windows snap/maximize shortcuts are not supported in this first release; use Windowfull's maximize icon.

## Build and test

Requirements: .NET 10 SDK, Node.js 24+, PowerShell, and Google Chrome.

```powershell
npm run lint
npm test
dotnet build src\Windowfull.Native\Windowfull.Native.csproj -c Release
dotnet run --project tests\Windowfull.Native.Tests\Windowfull.Native.Tests.csproj -c Release
.\scripts\publish.ps1
.\scripts\package.ps1
```

For a development install, run `scripts\publish.ps1` followed by `scripts\install.ps1`, then load the installed extension directory in Chrome.

The desktop integration probe lives in `tools\Windowfull.E2E`. Point `WINDOWFULL_CHROME_PATH` at a Chrome for Testing executable, run the development install, then run that project. The probe uses an isolated profile and verifies frame cropping, overlays, maximize/restore, control hiding, and normal-window restoration.

## Troubleshooting

**Native companion not found:** rerun `install.ps1`, reload the extension, and refresh its setup page. The fixed unpacked extension ID is `jiaciipfmjgneklofnfkfghhbdiogddn`.

**A shortcut does nothing:** another extension may own it. Open `chrome://extensions/shortcuts` and assign a different combination.

**The tab returned to a normal window:** native attachment failed safely. Confirm Chrome is not elevated and that only a standard Google Chrome popup was opening at the same time.

**A native operation failed:** inspect `%LOCALAPPDATA%\Windowfull\logs\windowfull.log`. The log contains local error details only and is safe to delete.

**Controls are gone:** press <kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>H</kbd>. When hidden, their click targets are hidden too.

## License

[MIT](LICENSE)
