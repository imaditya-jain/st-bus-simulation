# Day 16: a real bus dashboard, a real gearbox, planted dividers, the 2027 Maharashtrian look

## Driving controls
- **Gearbox, not tabs.** The P R N D pill is gone. The gear lever is a leather boot with a stitched seam and a chrome rim,
  machined slots and a glossy knob (`tools/make_icons.py`): an H-gate (R 1 3 5 / 2 4 6, neutral across the middle) in
  manual, a straight gate with a lit P R N D strip in automatic. Drag the knob through the gate or tap a slot; the selected
  gear's letter lights up (reverse in red); in manual a glow under the knob says change up (amber) or down (red). Slot
  positions are fractions of the gate (`GearKnobUI.SlotFraction`), so the art and the touch mapping always agree.
- **Instrument cluster like a Leyland / Tata bus** (`tools/make_dash.py`, `BusUI.BuildCluster`): chrome-bezel speedometer
  (red above 80 km/h, the bus governor) and tachometer (green economy band, red from 2500 rpm) with orange needles, domed
  caps and glass glare; digital speed and gear in their windows; fuel and air-pressure gauges (the air tank is modelled:
  the compressor refills it, braking and releasing the spring brake use air); the multi-information display with the
  tell-tale lamps (indicators, headlights, high beam, spring brake, ABS, service), bus condition, the clock and warnings
  (low diesel, low air, limiter); rocker switches for headlights, high beam, hazard and wipers on a textured console.
- **Real switchgear**: leather steering wheel with three spokes (its shadow stays still while it turns), ribbed rubber
  pedals in steel frames, a red spring-brake T-handle in a RUN / PARK plate, metal push buttons with a lit ring (horn,
  door, indicators), a cruise-pad speed limiter.
- **No overlaps, everything touchable**: `HudLayoutCheck` (run by the play-mode pictures in the chase and the driver's view,
  with the depot-radio card showing) lays the HUD out at 16:9 and 19.5:9 and logs any two controls that overlap, any
  control whose middle or corners would send a touch to something else, and any control hidden under something drawn
  over it (masks and full-screen dialogs taken into account). It found and these were fixed: the mirror insets over the
  door button (they now sit between the trip card and the door / tow buttons), the radio offer card over the indicator
  buttons (now under the trip card, in place of the active-missions list while it shows), the announcement subtitles
  over the horn and the wheel on 16:9 (now 840 units wide above the cluster).
- **Duty**: nothing pops up over the road; the board opens only from the DUTY button, which glows (with the number of
  missions on offer) until it has been opened.

## World
- **Planted dividers**: the green icosahedron blobs are replaced by hedges of real-looking shrubs - oleander (kaner) in
  pink and white and magenta bougainvillea, changing every few dozen metres - made of leaf-cluster cards lit as one rounded
  bush (`MeshKit.NormalsAwayFrom`); Ashoka trees (a tall column of hanging leaves) on the highway medians, palms on wide
  town medians, shrubs between the crash barriers on the expressway, low trimmed shrubs on town dividers. Trees keep 30 m
  from the median gaps; nothing grows on bridges.

## Look
- **Title and menus**: a sunset-gradient italic logo, a dark scrim behind the title block, the Paithani border, slowly
  turning rangoli, cinematic fades over the 3D scene; the START TRIP button in the saffron - kumkum - violet gradient;
  Paithani borders on the hub panels, settings, pause and trip-result screens.
- **No Marathi on the entry screen or in the menus** (the user's choice): all menu and panel text is English; Marathi
  stays in the stand announcements (voice) and on the roadside boards. Should Marathi lettering be wanted on screen again,
  `UiKit.Devanagari` shows strings drawn by `tools/make_theme.py` with HarfBuzz (Unity's own text cannot shape Devanagari).
