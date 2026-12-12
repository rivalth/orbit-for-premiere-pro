# plugin/

The **Orbit** panel for Premiere Pro (UXP, plain JavaScript, no build step).

- Connects to the Orbit helper on `ws://127.0.0.1:52741/orbit` and pairs once with the
  6-digit code the helper shows. The token is kept, so it reconnects by itself.
- Runs the wheel's commands that have no Premiere shortcut: `pip.apply`, `preset.apply`
  (effect presets parsed by the helper), `beats.applyToSelection`, `effects.apply`,
  `transitions.apply`, `markers.addAtPlayhead`, `export.frame`.
- **Ritim marker** tab: beat markers with live preview (`beats.js`, analysis runs in the helper).
- **Tanılama** tab: checks of the Premiere API calls Orbit relies on.

Release builds zip this folder (without this README) into `Orbit.ccx`, which the
installer offers to open with Creative Cloud. During development load `manifest.json`
with UXP Developer Tool instead.

The spike panel in `spikes/uxp-plugin` has a different plugin id, so both can be loaded
side by side. Do not run the spike bridge and Orbit.exe at the same time: they use the same port.
