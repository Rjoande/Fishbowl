Fishbowl - Smoked windows and cabin lights
==========================================

Home: https://github.com/Rjoande/Fishbowl

In development. There is no release yet: what is in this repository is a work
in progress and changes between test rounds.

Fishbowl is a set of ModuleManager patches, plus a small plugin for the cabin
lights, on top of ShineFix (https://github.com/rockmeowstar/KSP_ShineFix),
which draws the reflective glass and the visible interiors. Fishbowl does not
draw any glass of its own: it changes how ShineFix's glass looks and how the
cabin behind it is lit. Without ShineFix it does next to nothing.

What it does
------------

- Smoked glass. A dark grey tint on every window pane, in place of the stock
  light blue. Glass that is not a window (lenses, visors, lamp jars,
  greenhouse panels) keeps its own colour.
- Opacity by kind of part. Spacecraft capsules stay darkest; aircraft and
  shuttle cockpits are the clearest; cupolas, greenhouses, picture windows and
  rover cabins sit in between.
- Cabin lights. The Lights action (U) lights the cabin you see through the
  windows, with or without crew aboard, from the interior's own lamps. The
  light stays inside the hull and leaves only through the windows.
- Lamp colours. Each kind of cabin has its light: night-vision green in
  fighters, red in vintage ones, warm white in airliners and capsules, grow
  light in greenhouses. Lamps their author gave a colour keep it.
- Glow from afar. The windows glow, in the colour of the cabin lamps, only
  from too far away to see inside.
- One switch. The lights of the IVA view, the light props of RasterPropMonitor
  and MAS and the part's light control stay in step: the last one used wins.
- More windows. ShineFix profiles for parts it does not cover: OPT J cockpits
  and cabins; the OPT Mk2, Mk2 Legacy, Stail, K Avatar Custom and K TAV
  Shuttle cockpits; the cabins of Grounded; in Stockalike Station Parts
  Expansion Redux, the Delphi laboratory and the corridor windows of the 2.5 m
  and 3.75 m Hydroponics Modules, and the Wharf core, whose windows had a wall
  behind them. A light control for crewed parts that have none.
- Paint. AirplanePlus cockpits keep their glass when painted with Reforged
  Materials Redux, colour only: a finish, or the Even paint shine option,
  still loses it.
- MK1/0 Caged Inline Cockpit (AirplanePlus): a corrected model, whose hull no
  longer runs closed under the canopy.
- MK1 Viewer's Cockpit II (AirplanePlus): the lamp in the nose casts real
  light with the cabin lights, white unless you pick another colour in the
  part's menu. With Waterfall (https://github.com/KSPModStewards/Waterfall)
  installed it also has a visible beam and a small flare.
- Lamps of Grounded: longer reach, new lenses, a colour for each variant, the
  stock colour picker and blink; painted red or orange, the illuminators are
  dimmer and have no beam. The rotating one shines two turning lights. With
  Waterfall the first two have a visible beam, and all three a flare.
- Flares. With ReStock and Waterfall, the stock navigation light and domelight
  have a flare that shows from afar, in the colour of the light; with
  Waterfall alone, so do some lights of AirplanePlus, Tantares, Bluedog Design
  Bureau and Planetside Exploration Technologies.

Requirements
------------

- Kerbal Space Program 1.12.x
- ModuleManager (https://github.com/sarbian/ModuleManager)
- ShineFix (https://github.com/rockmeowstar/KSP_ShineFix) 2.0.31, with its own
  requirements (Deferred, Shabby, Harmony)

Fishbowl relies on how ShineFix builds its glass. It is developed and tested
against the ShineFix version named above; a newer one may need a newer
Fishbowl.

Not compatible with Real Windows.

The Raptor cockpits of BDMk22 are not covered yet.

Installation
------------

Copy GameData/Fishbowl into the GameData folder of the game, next to
000_ShineFixDynamic. In ShineFix's SF menu keep the transparent windows on;
Window opacity at 80 % and Emission strength at 50 % are the values Fishbowl
is tuned for.

Configuration
-------------

The settings are plain config nodes, read at load:

- FISHBOWL_CABIN_LIGHTS in Lights.cfg: lamps on or off, overall intensity,
  shadows, how many lamps are lit at once, strength of the glow from afar, how
  much of the lamps to give up for speed (saving).
- FISHBOWL_CABIN_LAMP and FISHBOWL_CABIN_CLASS in Interiors.cfg: colour,
  intensity, range and glow for each interior, or for a part, and one colour
  for each class of cabin.
- FISHBOWL_PART_LAMP in Lights.cfg: lamps of a part itself, for a space its
  interior does not reach, such as the plant racks of a greenhouse, with or
  without shadows, and a mesh that glows with them.
- FISHBOWL_PART_LIGHT in LightControls.cfg: a light of the part's own model
  that follows the cabin lights, or a switch of its own, with its intensity
  and reach. Its colour is that of the part's ModuleFishbowlLamp.

Change them with a ModuleManager patch of your own rather than by editing the
files, so that an update does not undo it.

Known issues
------------

- MK1 Viewer's Cockpit and MK3S1 Cockpit (AirplanePlus) with the MAS interiors
  of Airplane Plus IVA Pack: on a newly launched craft the part's light
  control does not light the cabin until the cabin light knob has been turned
  once from the IVA view.

License
-------

MIT. See LICENSE.txt.

GameData/Fishbowl/AirplanePlus/zerocockpit/model.mu is adapted from
AirplanePlus by blackheart612, and
GameData/Fishbowl/AirplanePlus/Masks/ViewersLamp.png is derived from one of
its textures; both are licensed under CC BY-NC-SA 4.0
(https://creativecommons.org/licenses/by-nc-sa/4.0/), and the MIT license does
not cover them: see the LICENSE.txt in each folder.

Credits
-------

Author: Rjoande. Built with the help of Claude Code.

ShineFix is by rockmeowstar; AirplanePlus by blackheart612.

An earlier version drew its own glass with a custom shader; that code is no
longer part of the project.
