# Fishbowl — Realistic reflective windows for Kerbal Space Program

> **Work in progress — not ready to install.** There is no release yet. The
> current build is an internal test that paints the windows of crewed parts
> bright magenta, to check that the mod finds them. If you're following
> along, star or watch the repository: a first release will be announced
> here.

A Kerbal Space Program mod that turns the flat, pale-blue windows of stock
and stockalike parts into dark, reflective, tinted glass, while leaving the
rest of the part exactly as its author made it.

Fishbowl is not a "see the IVA from outside" mod like TransparentPods: the
real interior is never rendered live. The glass reflects the sky, the planet
and the sun, and when you switch the cabin lights on it opens up to show a
lit cabin behind it.

## What it will do

- **Reflective glass on the windows only.** Most stock and stockalike pods
  paint their windows into the part texture rather than modelling them as
  separate glass. Fishbowl finds them through the part's own cabin-light
  glow map, which the part author already drew around the windows, so no
  per-part texture work is needed for the parts that have one.
- **Tinted glass.** Smoked grey by default on every eligible part, with
  gold, green and amber presets and a free colour picker, set per part from
  the right-click menu in the editor, saved with the craft and mirrored by
  symmetry.
- **Cabin lights that matter.** With the lights off you see the reflection;
  with the lights on the glass opens up, almost back to the stock look,
  showing a lit cabin with some depth behind the window. Glancing angles
  still reflect, as real glass does.
- **Glass profiles.** Capsule windows, jet canopies and rover windscreens
  behave differently: how reflective they are, how much daylight gets in,
  what the interior light looks like. Profiles are assigned per mod through
  ModuleManager and can be changed from the right-click menu as an advanced
  option. New profiles can be added in a config file.
- **Light through the cabin.** Domes, canopies and windows that line up
  with another window let the sky and the sun show through.
- **Works with or without Deferred.**

## Compatibility (planned)

- **First target:** stock parts, ReStock, Near Future Spacecraft.
- **Later:** AirplanePlus, OPT, Grounded and other mods that light or draw
  their windows differently, through dedicated patches.
- Parts with no cabin lights and no separate window mesh can't be detected
  automatically, and stay stock unless a patch describes their windows.
- Windows only, at first. Linux and macOS builds of the shader come before
  any public release.

## Requirements

- Kerbal Space Program 1.12.5
- [ModuleManager](https://github.com/sarbian/ModuleManager)

## Building from source

- Plugin: `dotnet build -c Release` in `src/`. The KSP install it compiles
  against is set by the `KspRoot` property in `src/Fishbowl.csproj`
  (override with `-p:KspRoot=...`). The DLL is copied into
  `GameData/Fishbowl/Plugins/`.
- Shader bundle: open `unity/` with Unity 2019.4.41f2 and run
  *Fishbowl → Build Windows bundle*. The bundle is copied into
  `GameData/Fishbowl/Shaders/`.

## Sending logs and screenshots

If a bug is hard to describe, files help more than words. Zip them and upload
the archive here — no account needed:

**https://www.dropbox.com/request/3yix5g4b6kxagxwebn10**

Name the zip `Fishbowl_<issue number or forum nick>.zip` (for example
`Fishbowl_issue12.zip`) and mention it in your issue or forum post.

Useful files, in order of importance:

- `KSP.log`, in the KSP folder;
- screenshots of the windows that look wrong (F1, saved in `Screenshots/`),
  ideally one with the cabin lights off and one with them on;
- `Player.log`, which records how the graphics card took the glass shader:
  - Windows: `%USERPROFILE%\AppData\LocalLow\Squad\Kerbal Space Program\Player.log`
  - Linux: `~/.config/unity3d/Squad/Kerbal Space Program/Player.log`
  - macOS: `~/Library/Logs/Unity/Player.log`
- `GameData/ModuleManager.ConfigCache`, when a part gets no glass or the
  wrong glass profile;
- `GameData/Fishbowl/Fishbowl.cfg`, if you changed any setting in it;
- the `.craft` file of a vessel that shows the problem.

Please reproduce the problem in a fresh game session first, then quit KSP
before zipping, so the logs are complete.

**Privacy.** Logs contain the paths of your KSP install, which on Windows
usually include your user name. Edit them out if you prefer; it does not
affect the diagnosis. Dropbox asks for a name and an email before uploading:
a nickname is fine. Files are deleted once the issue is closed.

## License

[MIT](LICENSE).

## Credits

Author: Rjoande. Built with the help of Claude Code.
