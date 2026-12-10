# Building detail pass

`polish_models.py` brings the imported campus building FBX models up to the detail of the
procedurally polished Alumni Lawn buildings (`AlumniBuildingPolisher.cs`):

- stone parapet with a projecting coping round every exposed flat roof
- rooftop mechanical units (with curbs and vent stacks) on the big flat roofs
- 3D sills and flat lintels on the windows painted into the brick bay / atlas textures

New geometry is added to the existing mesh using each model's own trim/roof materials; no original
vertex moves, and FBX axis/unit settings match the originals, so prefabs, swapper placement and the
Rand/Sarratt shortcut tunnels keep working. Window rectangles per texture live in `CONFIG`.

Run (Blender's Python module: `pip install bpy`), on the *un-polished* FBX files:

    python3 polish_models.py <dir with original FBX> <output dir> [render dir]

The models in Assets/CommodoreCircuit/Environment/Models are already polished; running it on them
again would stack a second parapet. Use the git history for the originals.
