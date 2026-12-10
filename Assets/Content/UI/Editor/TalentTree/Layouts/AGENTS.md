# Talent Tree Layout Assets

- Store `TalentTreeLayout` `.asset` files here. Normally name each asset `<definition-name>Layout.asset` and set its `definition` reference to the matching graph asset in `../Definitions/`. If that filename already belongs to another definition, preserve it and use `<definition-name>Layout_<first-8-definition-GUID>.asset`. Lookup resolves the match by the `definition` reference.
- Keep node positions, icon references, and editor preview styles in the layout. Match nodes by stable key. The graph owns directed edges. Previously serialized curve fields are obsolete.
- Store the optional start background flag with each node's position and icon. It controls decoration only.
- Keep `guideMode` here as an editor-only visual choice. New empty layouts use Horizontal1080; older or migrated layouts use SixSectors until a user switches them. Guide switching does not move nodes and does not change export bounds. Every export uses a fixed 1080-unit content height and requires all visual geometry inside Y=±540; the lines at Y=±420 mark the recommended safe area.
- Store the editor alignment grid visibility, scale, world offset, and opacity in this layout. The editor draws the grid from these settings and excludes it from the generated prefab, JSON, and line sprites.
- Use the position sync action to fill missing node records. Append entries without reordering existing records.
- Do not place generated prefabs, JSON, temporary previews, or copied game art here. Remove a retired layout only after confirming its logic definition is retired.
