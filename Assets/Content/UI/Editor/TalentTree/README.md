# Talent Tree Editor

Open **Tools > UI > Talent Tree > Open**, then use **打开已有** or double-click a definition or layout in Project. **新建天赋树** creates both source assets and opens the new tree. The viewport opens at 1:1 on the last viewed position for that tree. Use **适应内容** to see the full layout.

- **逻辑数据** holds node IDs, Small/Core types, and directed prerequisite edges. Right-click a node to start a connection, then choose its target.
- **表现数据** holds node positions, icons, and preview styles. Drag to move nodes or box-select and drag a group. Right-click a line to insert a node at its midpoint. Deleting a node reconnects its surviving predecessors and successors.
- **对齐网格** draws horizontal, vertical, and diagonal guides. Adjust its scale, opacity, and offset in the toolbar. **横向 1080** shows the canvas boundaries at ±540 and the safe area at ±420.
- With the grid visible, drag a node near a grid corner or the crossing of two diagonals. Its center snaps to the intersection and a turquoise ring marks the snap. Drag farther away to release, or hold **Alt** while dragging for precise free placement. When moving a selection, the node you grab guides the whole group. Hiding the grid or setting opacity to zero disables snapping.

**生成 Prefab + JSON** writes a centered 1080-unit canvas under Assets/Content/UI/Prefab/talent_tree/. Its Content has empty Edges and Nodes layers for runtime mounting. Version 8 JSON lists authored node positions, sizes, prerequisites, edge endpoint IDs, and linePrefabPath. The game reads the JSON for the selected branch and mounts Assets/Content/UI/Prefab/idle_talent_tree/c_idle_talent_line.prefab once per edge. It rotates the line from start to end and sets its width to the distance between the node centers. Both endpoints must be lit to show root/active. Otherwise it shows root/bg. Adjust the line graphics on the line prefab.

Select a node and enable **显示起点背景图片** to preview the decoration. Save the layout and re-export to put the Image in Content/StartBackgrounds and include its size and asset path in JSON. The image uses the imported Sprite rectangle's width and height in canvas units. In game the decoration sits below the edges and nodes. The feature is optional for existing layout and JSON files.

Version 6 and 7 exports still use their original sprite resources in clients that support both formats. Deploy the updated client edge view before replacing a branch JSON with version 8. New exports generate only the prefab and JSON. Keep old images available for branches that still use them and for rollback.

Existing tree definitions and node layouts open in the new editor. Edges are displayed as straight segments using the saved endpoints. **补齐节点位置** fills missing node positions. Use **Run Graph Edit Checks** to validate midpoint insertion, reconnecting edges, centered bounds, and the version 8 export on disposable assets.

Keep C# scripts under an Editor folder. Preserve script .meta files for Unity assets that reference them. The shared SVN script-tool copy omits metadata and art. For game integration, provide the line prefab at the path above and use the version 8 client loader.
