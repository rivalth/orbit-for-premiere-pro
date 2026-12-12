<div align="center">

# Orbit for Premiere Pro

**A radial shortcut menu for Adobe Premiere Pro.**
Hold a key, flick toward a slice, let go. Done.

[![CI](https://github.com/rivalth/orbit-for-premiere-pro/actions/workflows/ci.yml/badge.svg)](https://github.com/rivalth/orbit-for-premiere-pro/actions/workflows/ci.yml)
[![Latest release](https://img.shields.io/github/v/release/rivalth/orbit-for-premiere-pro?include_prereleases&sort=semver)](https://github.com/rivalth/orbit-for-premiere-pro/releases)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
![Platform: Windows 10+](https://img.shields.io/badge/platform-Windows%2010%2B-0078d4)

</div>

> [!NOTE]
> Orbit is in **early testing**. The first app builds (tray helper, editing wheel,
> Premiere panel) are being tested on Windows; expect rough edges.

---

## What is Orbit?

Editing in Premiere Pro means juggling dozens of shortcuts and digging through
panels. Orbit puts the tools you use most on a wheel that opens right under your
cursor:

1. **Hold** your Orbit hotkey (or hold the right mouse button).
2. **Flick** toward a slice.
3. **Release** and the tool runs.

Scroll to switch between layouts. Press `Esc` or release in the center to cancel.

## Planned features

**Editing tools on the wheel**
- Razor / add edit, ripple delete, lift, extract
- Markers, in/out points, export frame
- Picture-in-picture grid layouts
- Apply an effect or transition at the playhead
- Beat markers: analyse the music clip and drop markers on every beat, bar or hit,
  with live control over frequency, offset, sensitivity, tempo and range

**Your effects, one flick away**
- Pin any installed effect to the wheel, third-party plugins included
- Searchable effect palette

**Make it yours**
- Wheel editor: 2 to 12 slices, up to 12 tools per slice
- Rename, recolor, pick icons, lock slices
- Multiple layouts, switch with the scroll wheel
- Import and export layouts to share with others
- Add your own custom scripts as tools

## How it works (planned)

Orbit has two parts that work together:

| Part | What it does |
| --- | --- |
| **Orbit helper** (Windows app) | Runs in the system tray, listens for your hotkey or held right click, and draws the wheel on top of everything. |
| **Orbit panel** (Premiere Pro UXP plugin) | Runs commands inside Premiere Pro that have no keyboard shortcut, and talks to the helper over localhost. |

Wherever Premiere Pro already has a keyboard shortcut for something, Orbit simply
triggers that shortcut. The plugin is only used for everything else.

The technical design is still being researched, so details may change.

## Requirements

- Windows 10 or later (64-bit)
- Adobe Premiere Pro 25.6 or later (needed for the UXP plugin)
- macOS support is planned for a later phase.

## Installation

Once the first release is out:

1. Go to the [Releases page](https://github.com/rivalth/orbit-for-premiere-pro/releases/latest).
2. Download `OrbitSetup-<version>-win-x64.exe`.
3. Run it. No administrator rights are needed; Orbit installs for your user only.
4. On the last page, leave **Install the Premiere Pro panel** checked. Creative
   Cloud will ask you to confirm the plugin install.

A portable `.zip` is also attached to every release if you prefer not to use the
installer.

> [!TIP]
> Early builds are not code-signed, so Windows SmartScreen may show
> "Windows protected your PC". Click **More info → Run anyway**. You can verify
> your download against `SHA256SUMS.txt` on the release page.

## Roadmap

- [ ] **Phase 1:** Windows helper + Premiere Pro plugin, editing tools, wheel editor, installer
- [ ] **Phase 2:** macOS support, After Effects support
- [ ] Later: `winget` package, code-signed builds

## Contributing

Ideas, bug reports and pull requests are welcome. Please read
[CONTRIBUTING.md](CONTRIBUTING.md) before opening a PR.

### Repository layout

```
src/         Windows helper app (C# / .NET)
plugin/      Premiere Pro UXP plugin
installer/   Inno Setup script for the Windows installer
spikes/      Throwaway technical spikes run before the real app (see spikes/README.md)
build/       Packaging script used by CI and releases
docs/        Design notes
.github/     CI and release workflows
```

### Making a release

Releases are fully automated. Push a version tag and GitHub Actions builds the
helper, packages the plugin, compiles the installer and publishes a GitHub
Release with checksums:

```bash
git tag v0.1.0
git push origin v0.1.0
```

Tags with a suffix such as `v0.2.0-beta.1` are published as pre-releases.

## License

[MIT](LICENSE). Free to use, modify and share.

## Disclaimer

Orbit is an independent open-source project and is not affiliated with, endorsed
by, or sponsored by Adobe. Adobe and Premiere Pro are either registered
trademarks or trademarks of Adobe in the United States and/or other countries.
