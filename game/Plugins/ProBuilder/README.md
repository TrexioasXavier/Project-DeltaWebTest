# ProBuilder

Build and texture level geometry in the Scene view, as Unity's ProBuilder does - and model, rig
and animate characters and creatures.

## Two workspaces

Switch at the top of the ProBuilder window, or with **Map / Character** on the Scene view bar.

| Workspace | For |
|---|---|
| **Map Editing** | level geometry: new shapes, extrude, merge, materials and per-face UV tiling |
| **Character Modeling & Rigging** | characters and creatures: the creature builder, box-modelling tools with symmetry and soft selection, bones, weights, auto-rig and generated animation clips |

Characters stand on y = 0, face +Z, and their left side (bones named `.L`) is +X.

## Getting started

1. Install the package: in the Plugin Manager window, press **Install from Folder** and pick
   `Packages\ProBuilder` in the engine folder (where the dialog opens). Make sure it is enabled.
2. Open **Window > ProBuilder > ProBuilder Window**.
3. Under **New Shape**, pick a shape, set its size, and press **Create**. It appears on the ground
   where the Scene view is looking, selected.

## Selection modes

A bar at the top of the Scene view switches modes. The same modes are in the ProBuilder window.

| Mode | Key | What a click picks |
|---|---|---|
| Object | G (toggles with Face) | whole objects; the editor's own tools |
| Vertex | H | vertices, shown as dots |
| Edge | J | edges |
| Face | K | faces (the one under the mouse is highlighted) |

- Shift or Ctrl adds to the selection, and a drag box selects many elements.
- Clicking empty space clears the elements; the object stays selected.
- The handle at the middle of the selection moves, turns or scales the selected elements. The
  Scene view's **Move (W)**, **Rotate (E)** and **Scale (R)** tool decides which.
- Grid snapping applies to the handle.
- Clicking another object switches to it.

## Editing

| Action | Mode | What it does |
|---|---|---|
| Extrude | Face, Edge | Pushes the selected faces out by the distance; neighbouring faces move as one. For border edges, grows new faces from them. |
| Delete (or the Delete key) | Vertex, Edge, Face | Removes the selected faces, or the faces that use the selected vertices or edges. |
| Flip Normals | any | Turns the selected faces (or all faces) inside out. |
| Subdivide | Face | Cuts each selected face into quads through its centre. |
| Weld | Vertex, Edge, Face | Merges the selected vertices into one. |

## Character Modeling & Rigging

**Creature builder.** Pick a template, set its sliders and colours, and press **Build**. The result
is one object with a mesh, a skeleton, weights and animation clips.
- Templates: humanoid, quadruped, dragon, bird, spider, insect, snake, fish, blob. Each has its own
  sliders (height, bulk, leg length, ears, horns, tail, wings...).
- **Skin** blends the parts into one smooth body, weighted smoothly across the joints (people,
  animals, monsters). **Pieces** keeps each part its own low-poly mesh moving rigidly with its
  bone (robots, stylised creatures).

**Modelling tools** (Face / Edge / Vertex modes as usual):

| Tool | What it does |
|---|---|
| Symmetry (X/Y/Z) | moving a vertex moves its mirror image too |
| Soft selection | vertices near the selection follow the handle, less the further they are |
| Extrude+Scale | pushes faces out and scales the new end (limbs, necks, fingers) |
| Inset / Bevel | a smaller face inside each face / and pushed out |
| Loop Cut | a loop of edges across the ring of quads the selected edge is in |
| Mirror | makes the mesh symmetric across an axis |
| Smooth | Catmull-Clark subdivision: rounds the whole mesh |
| Relax, Fill Holes, Weld Close, Detach | smoothing, closing open borders, joining close vertices, splitting faces off |
| Deform | bend, twist, taper, spherize, inflate or noise, on the selection or all |
| Add Shape | an ellipsoid, capsule, sphere, box or cone added at the selection |

**Rig and animate:**
- **Bones** as before: Add Bone at the selection, parents, joints, keys.
- **Fit Skeleton** fits a template's skeleton to any mesh and weights it smoothly.
- **Mirror Bones L > R** makes the right side from the left.
- **Show Weights** colours the mesh by the selected bone's weights. **Assign to Bone** sets the
  selected vertices' weights by hand.
- **Generate Clip / Generate All** make Idle, Walk, Run, Attack, Jump, Hit, Death, Fly, Swim,
  Slither or Wave, from the bones' names and placement. Walks follow the skeleton: two legs, four
  (walk and trot), six or eight (alternating), wings flap, snakes and fish wave.
- A game plays them by name: `SkinnedModel.Get(obj).Play("Walk")`.

## Texturing

- **Click a material or a texture** in the window's list. It goes on the selected faces in Face
  mode, or on the whole selected object otherwise.
  - Clicking a texture makes a material for it under `Assets/ProBuilder/Materials`.
  - This works for any primitive or model, ProBuilder or not.
- **Drop a material or texture** from the Project window onto a face in the Scene view.
- **UVs:** with faces selected, set **Tiling**, **Offset** and **Rotation** for them, or press
  **Reset UVs**.
  - UVs are projected onto each face's own plane, so a texture stays upright and unstretched on
    walls, floors and slopes.
- **Default material:** new shapes use a grid material, so you can see how the UVs run.

## Primitives and models

Select a primitive (cube, sphere, capsule, cylinder, plane, quad, cone, torus) or a loaded model
(`.obj`, `.fbx`, Half-Life `.mdl`). In an element mode, press **ProBuilderize** on the Scene view
bar (or in the window).

The object becomes an editable ProBuilder mesh and keeps:
- its shape and transform;
- its UVs, per face;
- its materials, per submesh.

A model's coplanar triangle pairs are joined into quads, so a box arrives with six faces.

## How it is stored

A ProBuilder object is a normal Model object:
- **The mesh** is saved in the scene, in the object's `PROBUILDER:` token. Saving, undo,
  duplicate, copy and paste carry it with the object.
- **The `.obj`** is written to `Assets/ProBuilder/Meshes` from that token and kept in step with it.
- **Play mode and game builds** draw that `.obj` with its materials like any model.
  - The build ships it (in `Game.econtent` when bundling is on).
  - The game needs nothing from this plugin.

Disabling the plugin leaves the objects as ordinary models.

## AI bridge

| Command | Does |
|---|---|
| `probuilder.status` | mode, selection, the edited mesh |
| `probuilder.mode {mode}` | object, vertex, edge or face |
| `probuilder.shape {shape, size, segments, steps, position}` | a new shape |
| `probuilder.convert {name}` | ProBuilderize |
| `probuilder.select {name, faces, vertices, all}` | elements |
| `probuilder.move {delta}` | moves the selected elements |
| `probuilder.action {action, distance}` | extrude, delete, flip, subdivide, weld |
| `probuilder.material {material \| image}` | texturing |
| `probuilder.uv {scale, offset, rotation}` | the selected faces' UVs |

Character modelling and rigging (`probuilder.help` describes them all, with examples):

| Command | Does |
|---|---|
| `probuilder.help` | a full guide with examples, the templates, clip kinds, part shapes |
| `probuilder.workspace {mode, symmetry, softSelection, showWeights}` | map or character |
| `probuilder.templates {template?, params?}` | the templates and their sliders, or one template's full description (to edit and send back) |
| `probuilder.creature {template, params, style, colors, clips, name, position}` | a whole creature in one call; or `bones` + `parts` for a custom one; `addParts`, `removeParts` |
| `probuilder.add {target?, shape, ..., color}` | a capsule, ellipsoid, box, cone, sphere or tube added to a mesh (or a new object) |
| `probuilder.modify {name, op, faces \| select \| all, ...}` | extrude (scale), inset, bevel, loopcut, mirror, subdivide, relax, deform, fillholes, weld, detach, flip, delete, shade, translate, scale, rotate |
| `probuilder.paint {name, color \| material, faces \| select}` | colours or materials on faces |
| `probuilder.autorig {name, template, clips}` | a template's skeleton fitted to a mesh |
| `probuilder.animate {name, clips, gait?, speed?}` | generated clips |
| `probuilder.weights {name, assign: [{bone, vertices \| faces \| select, weight}] \| reset}` | weights by hand |
| `probuilder.pose {name, clip, time}` | shows a clip's pose in the Scene view |
| `probuilder.inspect {name}` | vertices, faces, bounds, materials, bones, clips |

`select` picks faces in the object's own space: `{normal: [x,y,z], minDot, above, below, min, max, material}`.
