# src/

Home of the Windows helper app (C# / .NET): global shortcut and held right-click
capture, the on-screen wheel window, and the tray icon.

- `Orbit.Beats/`: beat, bar and onset detection plus marker planning for the beat
  marker feature (pure C#, runs on Windows and macOS). See `docs/beat-markers.md`.
- `Orbit.Beats.Cli/`: `orbit-beats`, a command line tool to try the analysis on any
  song without Premiere (prints markers, writes a click track to check timing).

The helper app itself is not here yet. The release workflow expects the helper project at
`src/Orbit.Helper/Orbit.Helper.csproj` (change `HELPER_PROJECT` in
`.github/workflows/release.yml` if it ends up elsewhere).
