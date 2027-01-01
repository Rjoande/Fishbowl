# Changelog

## [Unreleased]

### Added
- Smoked grey tint on the window panes that ShineFix makes see-through, in place of the stock light blue.
- Window opacity by kind of part: capsules stay darkest, aircraft and shuttle cockpits are the clearest, cupolas, greenhouses and rover cabins sit in between.
- Cabin lights: the Lights action lights the cabin seen through the windows, with or without crew aboard, from the interior's own lamps.
- Lamp colour by kind of cabin, such as night-vision green in fighters and warm white in airliners, and a light level set for each interior.
- Windows glow in the colour of the cabin lamps only from too far away to see inside.
- The lights of the IVA view, the light props of RasterPropMonitor and MAS and the part's light control stay in step.
- Hydroponics Modules of Stockalike Station Parts Expansion Redux (2.5 m and 3.75 m): grow lamps on the plant racks, cool white in the crew corridor.
- Cultivation Module and Cultivation Dome of the same mod: lamps over the plants that the part's own spotlights leave dark; the chandelier under the dome lights up with them.
- Light control for crewed parts that lack one, among them Near Future Spacecraft Mk3B, Tantares Hamal and Knes Hermes HRM.
- See-through windows for parts ShineFix does not cover: OPT J cockpits and cabins; OPT Mk2, Mk2 Legacy, Stail, K Avatar Custom and K TAV Shuttle cockpits; the cabins of Grounded; the SDV-6 Delphi laboratory and the corridor windows of the 2.5 m and 3.75 m Hydroponics Modules of Stockalike Station Parts Expansion Redux.
- The corridor windows of those two modules and the slots of the PPD-8 Wharf Station Core open through both walls of the hull, from the outside and from the cabin.
- AirplanePlus cockpits keep their glass when painted with Reforged Materials Redux, colour only.
- AirplanePlus MK1/0 Caged Inline Cockpit: the hull no longer runs closed under the canopy.
- AirplanePlus MK1 Viewer's Cockpit II: the lamp in the nose casts real light with the cabin lights, white unless another colour is picked in the part's menu; with Waterfall installed it also has a visible beam and a small flare.
- Lamps of Grounded (round, square and rotating illuminator): longer reach and a narrower beam, new glow on the lenses, a starting colour for each variant, the stock colour picker and blink; while red or orange, as brake lights and turn signals, the illuminators are dimmer and have no beam; the rotating one shines two turning lights. With Waterfall installed the two illuminators have a visible beam, and all three a flare on the lens.
- With ReStock and Waterfall, a flare on the stock navigation light and domelight, in the colour of the light.
- With Waterfall, a flare on the AirplanePlus navigation light, the Tantares Octans lamps and the Bluedog Skylab docking lamp; beam and flare on the headlamp of the Bluedog lunar rover; a larger flare on the MMSEV headlight of Planetside Exploration Technologies. The AirplanePlus and MMSEV lights get the stock colour picker.

### For modders
- Cabin light settings in `FISHBOWL_CABIN_LIGHTS`; light per interior or part in `FISHBOWL_CABIN_LAMP`, colour per class in `FISHBOWL_CABIN_CLASS`.
- `FISHBOWL_PART_LAMP` gives a part lamps of its own, for a space its interior does not reach; its windows then glow in their colour. They cast shadows apart from the lamps of the interior, all of them unless the node sets `shadowLamps`, none with `shadows = false`. `glowMesh` names a mesh of the part that glows with them.
- `FISHBOWL_INTERIOR_HIDE` keeps meshes of an interior from being drawn, such as solid panels where a window opens.
- `FISHBOWL_WINDOW_GLOW` holds back the glow of a pane that moves with an animation, or that glows by the part's own lights animation.
- `FISHBOWL_PART_LIGHT` lights a light of the part's own model with the cabin lights, or on a switch of its own; with a mask, windows and lens of one mesh glow each in its colour. Give the part a `ModuleFishbowlLamp` and the player can pick the colour.
- `ModuleFishbowlLight` completes a stock `ModuleLight`: reach and width of its lights, a shorter reach while red or orange, and a starting colour for each variant of the part.
- `saving` in `FISHBOWL_CABIN_LIGHTS`, from 0 to 3, trades shadows first, then lamps, for speed; a mod that watches the frame rate can ask for more through the public static `Fishbowl.CabinLights.Saving`.
