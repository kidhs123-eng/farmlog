# Farm Log

A desktop farming tracker for STALZONE. After each run, type in how much you brought back. The app adds up your daily total and keeps the history.

![Main window](docs/screenshot.png)

The interface is available in English and Russian. Switch the language in the settings (gear icon).

## Features

- Log a run by pressing Enter. The time is filled in automatically.
- See the daily total, number of runs, average run and best run.
- Browse history by day. Runs made before 05:00 count toward the previous day, and you can change that hour in the settings.
- Keep a separate history for each character.
- Pin the window on top of other windows.
- Festive New Year theme, which can be turned off in the settings.

## Installation

1. Download `FarmLog.exe` from the Releases section.
2. If Windows asks for it, install the [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0) (x64).
3. Double-click the file to start the app.

Your records are stored in `Documents\FarmLog\farmlog.json`, with a backup copy next to it.

## Building

Requires Windows and the .NET 9 SDK.

```powershell
dotnet publish src/FarmLog.csproj -c Release -o app
```

This is an unofficial app and is not affiliated with the developers of STALZONE.
