# Claude Usage — Windows 11 tray app (alpha)

> [!WARNING]
> **Alpha.** This is the first Windows build of the GNOME extension in this repository. It compiles and its
> data collection has been checked against the GNOME extension's helper, but it has had little testing on
> real Windows machines. Please report problems in the issues.

Unofficial notification-area (system tray) indicator for your **Claude subscription limits** and the
**API-equivalent cost** of your **Claude Code** usage. It shows the same data as the GNOME extension:

- **Tray icon**: your 5-hour session usage as a number on a square coloured green / amber / red (or a small
  gauge, if you turn the number off). Hover it for a tooltip with the session and weekly limits and today's spend.
- **Left click** opens a panel above the tray with:
  - the plan limits (session, weekly, per-model weekly, extra usage) with a pace marker;
  - the cost, tokens and requests per model in each window;
  - spend at API prices for today, 7 days, 30 days and this month;
  - daily and hourly charts, tokens by type, and the split by model and by project.
- **Right click** opens the settings:
  - refresh now, refresh interval;
  - show or hide the percentage in the icon;
  - automatic price table updates;
  - start with Windows.
- English and Spanish (follows the Windows display language).

## Requirements

- Windows 11 (Windows 10 works too, with square corners).
- [Claude Code](https://claude.com/claude-code) signed in with a Claude subscription on the same Windows user.

No .NET install is needed: the release is one self-contained `ClaudeUsageTray.exe`.

## Install

1. Download `ClaudeUsageTray-<version>-win-x64.exe` from the
   [releases](https://github.com/fredycibersec/gnome-shell-extension-claude-usage/releases) and check its
   SHA-256 against the `.sha256` file next to it:
   ```powershell
   Get-FileHash .\ClaudeUsageTray-0.0.1-alpha-win-x64.exe -Algorithm SHA256
   ```
2. Put it somewhere permanent, for example `%LOCALAPPDATA%\Programs\ClaudeUsageTray\`, and run it.
   - The executable isn't code-signed. SmartScreen may warn the first time: **More info → Run anyway**.
3. Windows 11 hides new tray icons in the `^` overflow. To keep the icon visible, drag it to the taskbar, or
   turn it on in **Settings → Personalization → Taskbar → Other system tray icons**.
4. Optional: right click → **Start with Windows**.

To remove it: right click → **Exit**, turn off **Start with Windows** first if you enabled it, delete the
executable and the `%LOCALAPPDATA%\ClaudeUsageTray` folder.

## How it works

It works the same way as the GNOME extension's helper (`src/helper/claude-usage.py`), written again in C#:

1. **Limits** — `GET https://api.anthropic.com/api/oauth/usage` with the OAuth token Claude Code stores in
   `%USERPROFILE%\.claude\.credentials.json` (or `CLAUDE_CONFIG_DIR`). The token is only *read*, never
   refreshed or sent anywhere else. When it expires, the panel shows the last saved data until you open
   `claude` again. This endpoint is not documented by Anthropic and may change.
2. **Spend** — Claude Code's logs in `%USERPROFILE%\.claude\projects\**\*.jsonl` are read incrementally and
   priced at API rates. The cost is what the same tokens would cost on the API; it is **not** what you pay
   for a subscription.
3. **Prices** — the price table is built into the executable. Once a day the app downloads
   `src/helper/pricing.json` from this repository, which a weekly workflow regenerates from Anthropic's
   pricing page. You can turn this off.

Settings and caches are kept in `%LOCALAPPDATA%\ClaudeUsageTray`. The app makes no other network requests.

## Build

With the .NET 10 SDK (on Windows, or on Linux/macOS: `EnableWindowsTargeting` is set):

```sh
cd windows/ClaudeUsageTray
dotnet build                                  # debug build
dotnet publish -c Release -r win-x64          # self-contained single ClaudeUsageTray.exe
```

The output is in `bin/Release/net10.0-windows10.0.22621.0/win-x64/publish/`. `tools/make_icon.py`
regenerates `app.ico` (requires Pillow).

Code layout:

- `Core/`: data collection. It doesn't depend on any UI, so it also builds as a plain console app.
- `UI/`: the tray icon (Windows Forms `NotifyIcon`) and the panel (WPF).
- `Strings.cs`: the English and Spanish text.

## Licence

GPL-2.0-or-later, like the rest of the repository. Not affiliated with or endorsed by Anthropic.
