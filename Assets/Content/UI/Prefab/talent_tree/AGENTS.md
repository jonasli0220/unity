# Generated Talent Tree Output Rules

- Generate a matching <definition-name>.prefab and <definition-name>.json from the tree definition and layout. Verify source GUID ownership before replacing existing outputs.
- Version 8 JSON contains the canvas size, centered origin, authored nodes and sizes, prerequisites, directed edges by endpoint ID, and linePrefabPath. For marked nodes also export startBackgroundAssetPath and per-node startBackgroundSize. Put the centered decorative Images in Content/StartBackgrounds before the empty Edges and Nodes layers. The client recreates the decorations in its existing content_bg layer. The embedding shell owns scrolling and clipping.
- The client mounts the line prefab between its two node centers and displays root/bg or root/active according to endpoint state. Adjust line art on the source prefab. Keep c_idle_talent_line.prefab in its own bundle so the client can load it by resource path.
- Keep exported height at 1080 with a centered origin. Validate node positions and sizes before writing outputs. Exclude editor guides, masks, runtime scripts, and baked images.
- Default the generated prefab and JSON to ui/prefabs/talent_tree/<definition-name>.ab when their importers have no bundle assignment. Keep existing bundle assignments.
- Leave former sprite outputs available while legacy version 6/7 content is in use. Remove old files separately after confirming they are no longer needed.
