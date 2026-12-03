# V1.2b Architecture Studio

Open `Assets/Game/Environment/Architecture/ArchitectureShowcase.unity` for the gallery. The default camera shows all nine types. The `Review cameras` group contains exterior, staircase and eye-height interior views. For a room plan, hide the corresponding prefab instance's `Roof and gable infill` child in Scene visibility. The gallery includes an instance of the original C02.

## Building library

Dimensions are in meters. Width × depth is local X × Z. The shell dimensions include the base deck. The full render bounds include eaves and any projecting porch, threshold or chimney. Height is measured from the prefab pivot to the highest rendered point. The raw min/max values from Unity are in [MeasuredBounds.csv](MeasuredBounds.csv).

| Prefab | Shell W × D | Full W × D | Height above pivot | Floors | Entry width | Arrangement |
| --- | --- | --- | ---: | ---: | ---: | --- |
| [Hearth](Prefabs/Hearth.prefab) | 7.00 × 7.80 | 7.54 × 8.58 | 4.80 | 1 | 1.16 | Low side-gable roof, hearth shaft, screened sleeping nook |
| [Gable](Prefabs/Gable.prefab) | 7.80 × 7.80 | 8.40 × 8.55 | 5.45 | 1 | 1.16 | Steep front gable, masonry walls, sleeping alcove |
| [Sample House C02](../../Simulation/Scenes/V1_2_SampleHouse/Sample%20House%20C02.prefab) | 8.00 × 8.00 | 9.35 × 9.38 | 5.65 | 1 | — | Original single-room sample with open north door |
| [Longhouse](Prefabs/Longhouse.prefab) | 9.00 × 7.80 | 9.54 × 8.58 | 5.20 | 1 | 1.16 | Side-gable form, offset door, separate living and sleeping zones |
| [Townhouse](Prefabs/Townhouse.prefab) | 8.80 × 7.80 | 9.40 × 8.55 | 8.01 | 2 | 1.16 | Front gable, upper bedroom and stairwell landing |
| [Lodging](Prefabs/Lodging.prefab) | 13.80 × 11.80 | 14.34 × 12.58 | 8.66 | 2 | 1.16 | Long side-gable roof, common room, three upper guest rooms |
| [Workshop](Prefabs/Workshop.prefab) | 11.80 × 9.80 | 12.34 × 10.58 | 5.56 | 1 | 1.56 | Low side gable, wide entrance, open work area and perimeter benches |
| [Store](Prefabs/Store.prefab) | 9.80 × 9.80 | 10.40 × 11.11 | 5.25 | 1 | 1.56 | Masonry shell, covered entrance, central aisle and side storage |
| [Hall](Prefabs/Hall.prefab) | 11.80 × 9.80 | 12.40 × 11.11 | 6.70 | 1 | 1.56 | Tall front gable, timber portico, central aisle and meeting benches |

All prefabs face local +Z, with X/Z zero at the center of the deck and Y zero at the nominal ground-floor walking datum. North sites can use yaw 0° and south sites yaw 180°. Upper floors are at Y +3.06 m. The new slabs extend about 0.20 m below the pivot, C02 about 0.43 m, and the two stair stringers extend 0.23 m below it within their buildings.

The new residence and lodging entries have 1.16 × 2.22 m clear openings, and the wider workshop, store and hall entries have 1.56 × 2.22 m. C02 passed the 0.54 m capsule entry sweep and its visual frame clearance was left unmeasured. Both enclosed stair flights have a 1.18 m clear nominal width, 17 risers at 0.18 m, 0.28 m treads and a continuous 32.7° walking collider. The rendered steps can sit up to one riser above the smooth collision surface. The stair clearance test sampled a 2.10 m capsule along the centerline.

## Proposed site mapping

Site envelopes and fronts follow V1.2 v0.2. All shell footprints fit their proposed site. The table also shows the difference between the full measured width/depth and the site width/depth. Positive numbers need extra room beyond the nominal footprint. Porches and thresholds project toward the stated front, so check the min/max Z values for asymmetric clearance. Terrain elevations, shared paths and final placement need review in the settlement.

| Site | Planned W × D (m) | Front | Proposed prefab | Full W × D minus plan (m) |
| --- | --- | --- | --- | --- |
| A01 | 8 × 8 | N | Gable | +0.40 × +0.55 |
| A02 | 9 × 8 | N | Townhouse | +0.40 × +0.55 |
| A03 | 7 × 8 | N | Hearth | +0.54 × +0.58 |
| A04 | 8 × 9 | S | Gable | +0.40 × −0.45 |
| A05 | 10 × 8 | S | Longhouse | −0.46 × +0.58 |
| A06 | 8 × 8 | S | Sample House C02 | +1.35 × +1.38 |
| B01 | 8 × 8 | N | Sample House C02 | +1.35 × +1.38 |
| B02 | 7 × 9 | N | Hearth | +0.54 × −0.42 |
| B03 | 9 × 8 | N | Longhouse | +0.54 × +0.58 |
| B04 | 8 × 8 | S | Gable | +0.40 × +0.55 |
| B05 | 9 × 9 | S | Townhouse | +0.40 × −0.45 |
| B06 | 8 × 10 | S | Gable | +0.40 × −1.45 |
| C01 | 8 × 8 | N | Gable | +0.40 × +0.55 |
| C02 | 9 × 8 | N | Sample House C02 (retain existing) | +0.35 × +1.38 |
| C03 | 7 × 8 | N | Hearth | +0.54 × +0.58 |
| C04 | 8 × 9 | S | Gable | +0.40 × −0.45 |
| C05 | 10 × 8 | S | Longhouse | −0.46 × +0.58 |
| C06 | 8 × 8 | S | Sample House C02 | +1.35 × +1.38 |
| Hall | 12 × 10 | S | Hall | +0.40 × +1.11 |
| Lodging | 14 × 12 | N | Lodging | +0.34 × +0.58 |
| Workshop1 | 12 × 10 | S | Workshop | +0.34 × +0.58 |
| Workshop2 | 12 × 10 | S | Workshop | +0.34 × +0.58 |
| Store1 | 10 × 10 | N | Store | +0.40 × +1.11 |
| Store2 | 10 × 10 | N | Store | +0.40 × +1.11 |

## Authoring and source

The FBX and texture dependency is Quaternius's locally imported **Medieval Village MegaKit [Standard]**, whose bundled `License_Standard.txt` lists CC0 1.0. New prefabs reference the imported meshes and C02's project-owned URP finish materials. Studio-specific finishes are in the Architecture folder. Wall panels, deck sections, fittings, stairs and roofs remain individual child objects. The framed openings have local jamb/lintel collision, window panels follow their mesh, and flat floor slabs and partitions use box colliders.

`Game > Architecture > Rebuild Studio Assets` regenerates the studio-owned prefab/scene outputs from `Editor/ArchitectureStudio.cs` and captures camera PNGs to `Logs/Architecture`. The command updates generated assets in place, so create a prefab variant for art revisions you want to keep across rebuilds.

## Verification

| Check | Result |
| --- | --- |
| Unity 6000.6.11f1 compilation and final Console | Compiled, 0 errors and 0 warnings after the final studio rebuild |
| Isolated geometry checks | 9/9 types passed entry, floor and wall probes. New interiors passed the designated routes, including both stair flights, guards and all three lodging room entries. |
| All project EditMode tests | 87/88 passed. `V11SpatialTests.SceneBuilderReproducesHierarchyAndSharedAssetBindings` failed because the saved V1.1 light has `UniversalAdditionalLightData` and the rebuilt preview light does not. The V1.1 scene's pre-work hash matches. |
| PlayMode automated suites and physical input | Not run. This delivery adds prefabs, a gallery scene and editor tooling. |
| Assembly graph | Existing assembly definitions and dependencies preserved. The builder runs from the editor-only predefined assembly. |
| Final open scene | `V1_2_Settlement` in Edit Mode |

## Review checklist

1. Compare the two roof orientations and portico silhouettes from the gallery camera, then view ground-facing elevations from street height.
2. Inspect entry thresholds, window reveals and partition openings from inside. Start with Longhouse and the workshop.
3. Check the Townhouse and Lodging stairwell guards, top landing, bedroom access and all three lodging rooms.
4. When using the settlement's first-person observer in a later placement pass, walk both stairs up and down, step through the thresholds, and push into the rails and outer walls in Play Mode. Confirm terrain approaches and eaves clearance on the chosen sites.
