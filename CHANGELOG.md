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
- Cultivation Module and Cultivation Dome of the same mod: lamps over the plants that the part's own spotlights leave dark.
- Light control for crewed parts that lack one, among them Near Future Spacecraft Mk3B, Tantares Hamal and Knes Hermes HRM.
- See-through windows for parts ShineFix does not cover: OPT J cockpits and cabins; OPT Mk2, Mk2 Legacy, Stail, K Avatar Custom and K TAV Shuttle cockpits; the cabins of Grounded.
- AirplanePlus cockpits keep their glass when painted with Reforged Materials Redux, colour only.
- AirplanePlus MK1/0 Caged Inline Cockpit: the hull no longer runs closed under the canopy.

### For modders
- Cabin light settings in `FISHBOWL_CABIN_LIGHTS`; light per interior or part in `FISHBOWL_CABIN_LAMP`, colour per class in `FISHBOWL_CABIN_CLASS`.
- `FISHBOWL_PART_LAMP` gives a part lamps of its own, for a space its interior does not reach; its windows then glow in their colour. They cast shadows apart from the lamps of the interior, all of them unless the node sets `shadowLamps`.
- `FISHBOWL_WINDOW_GLOW` holds back the glow of a pane that moves with an animation, or that glows by the part's own lights animation.
