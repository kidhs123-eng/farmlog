# Farm Log

A desktop farming tracker for STALZONE. After each run, type in how much you brought back. The app adds up your daily total and keeps the history.

![Main window](docs/screenshot.png)

The interface is available in English and Russian. Switch the language in the settings (gear icon).

## Features

- Log a run by pressing Enter. The time is filled in automatically.
- See the daily total, number of runs, average run and best run.
- Click any run to add a note to it.
- Browse history by day. Runs made before 05:00 count toward the previous day, and you can change that hour in the settings.
- Keep a separate history for each character.
- Share a character with friends. Runs logged under the same nickname on different computers add up.
- Post every run to a Discord channel, with a `/leaderboard` command and a daily summary.
- Pin the window on top of other windows.
- Festive New Year theme, which can be turned off in the settings.

## Installation

1. Download `FarmLog.exe` from the Releases section.
2. If Windows asks for it, install the [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0) (x64).
3. Double-click the file to start the app.

Your records are stored in `Documents\FarmLog\farmlog.json`, with a backup copy next to it. Notes never leave your computer. The nickname, amount and time of each new run are sent to the shared log.

## Building

Requires Windows and the .NET 9 SDK.

```powershell
dotnet publish src/FarmLog.csproj -c Release -o app
```

## Shared log and Discord bot

The `server` folder holds a Cloudflare Worker that adds up runs by nickname and acts as the Discord bot. There is no sign-in: anyone with the app can log runs under any nickname, so share it only with people you trust.

To run your own copy:

1. Create a Discord application and fill in the values in `server/wrangler.toml`.
2. In `server`, run `npm install`, then `npx wrangler d1 create farmlog` and put the database ID into `wrangler.toml`.
3. Run `npx wrangler d1 execute farmlog --remote --file schema.sql`, `npx wrangler deploy` and `npx wrangler secret put DISCORD_TOKEN`.
4. Invite the bot to your server and open `/setup` on the Worker address once.
5. Put the Worker address into `src/Shared.cs` and build the app.

Run the offline tests with `npm test`.

This is an unofficial app and is not affiliated with the developers of STALZONE.
