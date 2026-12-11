# Fishbowl — Reflective tinted windows for Kerbal Space Program

> **Private project, not distributed.** There is no release and none is
> planned for now.

Fishbowl is a set of ModuleManager patches on top of
[ShineFix](https://github.com/rockmeowstar/KSP_ShineFix), which draws the
reflective glass and the visible interiors. Fishbowl only changes how that
glass looks and behaves:

- smoked grey tint on every window pane, in place of the stock light blue;
- window opacity by kind of part: spacecraft capsules stay darkest,
  aircraft cockpits are the clearest, rover cabins sit in between;
- cabin lights no longer make the windows glow; uncrewed cabins light
  up inside instead;
- ShineFix profiles for parts it does not cover yet (OPT J series
  cockpits and cabins).

An earlier version drew its own glass with a custom shader; that code is
no longer part of the project.

## Requirements

- Kerbal Space Program 1.12.5
- [ModuleManager](https://github.com/sarbian/ModuleManager)
- ShineFix 2.0.15, with Deferred

Not meant to be used with Real Windows: with ShineFix the interior would
be drawn twice.

## License

[MIT](LICENSE).

## Credits

Author: Rjoande. Built with the help of Claude Code.
