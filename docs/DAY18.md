# Day 18: the graphics upgrade, on every route

The effects are put into every scene as it loads (`GfxDirector`), and the materials are shared by all routes, so no scene has
to be rebuilt. Menu **ST Bus Sim > 23. Graphics: set up the road, water and building materials** puts the materials right again after a route is rebuilt;
it also runs by itself before every build.

| # | Point | Where it is |
| --- | --- | --- |
| 1 | Detailed geometry | raised soil and stones near the camera (`GroundPatch`, `STGround`), real grass blades (`GrassField`), road studs, guide posts, manhole covers, fallen leaves (`RoadDetail`), roof ribs, hatches, rails, marker lamps, mud flaps on the bus (`BusDetail`) |
| 2 | PBR textures | mask maps (metal, ambient occlusion, height, smoothness) for roads, land, bark and walls; six surface maps (paint, metal, rubber, plaster, wood, cloth) from `tools/make_surface_maps.py` |
| 3 | Planar reflection | wet roads and rivers mirror vehicles, lamps, bridges and trees (`PlanarReflection`) |
| 4 | Emissive bloom | lamps, signs, windows and the low sun glow; stronger in the dark (`ColorGrade`, bloom in `ST_PostFX`) |
| 5 | Volumetric fog | mist, light beams, lamp glows, haze that brightens towards the sun (`VolumetricFog`) |
| 6 | Colour grading and rain | a look for each hour and for rain (`ColorGrade`); wet roads, puddles, rings, damp land (`WetWorld`) |
| 7 | PBR materials | every opaque material in the project: `STBus/Object`, `Surface`, `Foliage`, `Water`; the table is `Editor/GfxMaterials.json` |
| 8 | Soft shadows | filtered sun shadows by preset (`GameSettings`) |
| 9 | HDRI lighting | six Poly Haven skies light the world and are reflected in it (`HdriLighting`) |
| 10 | Particles | exhaust, dust, tyre spray, skid smoke, sparks, insects, leaves, cooking smoke (`VehicleFx`, `AirFx`) |
| 11 | Procedural variation | every tree, crop and clump its own green, size and lean; dry patches; roads that change along their length |
| 12 | Wind | trees, crops, verge plants and grass, in gusts that cross the land (`STFoliage`, `FoliageFx`) |
| 13 | Golden hour | low strong sun, long shadows, light through the leaves (`Gfx.Golden`) |
| 14 | God rays | shafts from the low sun past trees and houses (`SunShafts`) |
| 15 | Depth of field | the far land goes soft; the bus and the road stay sharp (`DepthOfFieldFx`) |

## The menu and the garage
They have no route, so `MenuGround` gives them land that rises to hills, with the drive's grass, shrubs and stones; the scene's
trees are the drive's species. HDRI light, grading, fog, god rays, depth of field, wind and the bus's small parts work there too.
Road studs, dust, spray and the wet road need a route and stay out. The key art (`Resources/UI/KeyArt`) is photographed with
`GFX=art_open_pm,art_town_am,... PRESET=Ultra` (see `GfxShots`).

## Colour space
The project is in **Linear** colour (Player Settings), which PBR light needs. A colour typed as numbers in a shader is light,
not a display value: convert it (see `ST_DUST` in `STObject.shader`), and vertex colours too.

## Presets
Settings > EFFECTS has every effect on its own: Auto (as the preset has it), Off, On. Nothing changes the player's choice.
Reflections, fog, god rays, bloom and soft shadows start on High; motion blur and depth of field are on by themselves only on
Ultra. Wind, grass, raised ground, grading and particles start on Medium.

## Checks
`GFX=all PRESET=High ROUTE=karanja_manora Unity -batchmode -projectPath . -executeMethod PlayShotsRunner.Run` photographs each
effect (`Logs/shots/gfx_*`); `GFX=day,rain` only some; `OFF=Fog` without one of them.
