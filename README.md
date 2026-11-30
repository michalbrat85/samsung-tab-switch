# Samsung Tab Switch

[Slovenská verzia](README.sk.md)

Use **Alt+Tab** to switch between Samsung Browser tabs and other apps on Windows 11. If you last used a browser tab and a spreadsheet, a quick Alt+Tab takes you to the spreadsheet. Press it again to return to the same tab.

## Download and run

1. Open **Releases** on this repository and select the latest release.
2. Under **Assets**, download `SamsungTabSwitch-2.3.0-windows.zip`. Extract it to a folder you want to keep and run `SamsungTabSwitch.exe`.
3. Open at least two tabs in the same Samsung Browser window and try Alt+Tab. Right-click the app’s blue icon in the notification area to change its settings. If the icon is hidden, open the tray overflow next to the clock.

You can copy the extracted app to another Windows 11 PC and run it there. It detects Samsung Browser windows using Windows accessibility and window APIs. The portable executable runs under your Windows account. Language and sign-in preferences are local to each Windows account. To launch it automatically, select **Start at sign-in**. To update an existing copy, choose **Exit** in the tray menu, then extract the new release to the same folder.

## Keyboard shortcuts

| Action | Shortcut |
| --- | --- |
| Return to the last tab or app | Tap Alt+Tab |
| Show the horizontal switcher | Hold Alt after pressing Tab |
| Move forward or backward | Tab or Shift+Tab while holding Alt |
| Move between thumbnails | Arrow keys while the switcher is open |
| Activate the selection | Release Alt, press Enter, or click a thumbnail |
| Keep the switcher open after releasing Alt | Ctrl+Alt+Tab (use left Alt) |
| Cancel and stay where you are | Esc |

Windows handles Alt+Tab as usual when the app is disabled or when no Samsung Browser window has at least two detected tabs. The tray menu shows how many Samsung tabs the app currently detects.

## Language

Right-click the tray icon and choose **Language → English (EN)** or **Jazyk → Slovenčina (SK)**. On first launch the app uses Slovak for a Slovak Windows display language and English for other display languages. Your choice takes effect immediately and is saved for your Windows account.

## Tab previews

Windows can show live thumbnails of application windows. For an inactive browser tab, the switcher uses a snapshot taken when that tab was visible. The tab already on screen is labelled **Current tab**.

If you hold Alt+Tab in a Samsung Browser window, the switcher starts preparing missing snapshots for visible tiles. This briefly selects tabs behind the switcher so the browser can render them. A quick tap skips this step. The available images appear as they are captured. To prepare missing previews together before opening the switcher, bring the desired Samsung Browser window to the front and choose **Prepare tab previews** in the tray menu. The browser briefly shows each tab that needs a snapshot and returns to the starting tab if the window still has focus. Repeat for each browser window. Press **Esc** to interrupt preparation. A tab can show its app icon until a capture is available.

The app keeps up to 64 snapshots in memory and clears them on exit. Energy saver pauses new captures. The app uses Windows events to track changes and makes no network requests.

## Build from source

On Windows 11, open PowerShell in the repository root and run:

```powershell
.\Build.ps1
```

The script uses the C# compiler and .NET Framework assemblies in Windows. It writes `bin\SamsungTabSwitch.exe` and embeds both application icons. The build requires no NuGet packages.

## Credits

Published by **Michal Brat**. The application was developed with the help of **ChatGPT**. This is an independent project with no affiliation with Samsung or Microsoft.

## Tests

Run `tests\Test.ps1` from PowerShell on an interactive Windows desktop. The suite opens temporary test windows and two local HTML pages. It checks repeated Alt+Tab after a manual tab change, the pixels actually displayed in the switcher, and the tab and foreground window restored after preview capture. The browser fixture uses Windows tab controls. Samsung Browser accessibility can vary by build.

## License

[The Unlicense](LICENSE) allows reuse without attribution. The downloadable executable is unsigned. Windows may display a Microsoft Defender SmartScreen reputation warning. [About SmartScreen](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation)
