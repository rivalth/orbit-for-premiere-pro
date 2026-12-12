# src/

| Project | What it is |
| --- | --- |
| `Orbit.Helper/` | **Orbit.exe**, the Windows helper: tray icon, start with Windows, global held key / held right click, the wheel window, shortcuts into Premiere Pro (SendInput), and the loopback bridge (`ws://127.0.0.1:52741/orbit`) the Premiere panel connects to. Runs on macOS/Linux too with mock input, so the UI can be developed there. |
| `Orbit.Core/` | Platform-independent parts with unit tests: shortcut parsing, wheel geometry, settings file and layouts, effect preset (`.prfpset`) parsing, JSON-RPC. |
| `Orbit.Beats/` | Beat, bar and onset detection plus marker planning for the beat marker feature (pure C#). See `docs/beat-markers.md`. |
| `Orbit.Beats.Cli/` | `orbit-beats`, a command line tool to try the analysis on any song without Premiere. |

How the helper works, the settings file format and the Windows test list: `docs/orbit-uygulamasi.md`.

Run it during development (macOS/Linux: mock mode, the wheel opens with "Tekerleği dene"):

```bash
dotnet run --project src/Orbit.Helper
dotnet run --project src/Orbit.Helper -- --demo-wheel --layout 2   # open the wheel by itself
```

The release workflow publishes `src/Orbit.Helper/Orbit.Helper.csproj` as a self-contained
single `Orbit.exe` (see `build/package.ps1`).
