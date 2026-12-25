# UI runtime audio
- Put reusable, player-safe UI component sources directly in this folder, one MonoBehaviour per matching .cs file. Keep UnityEditor dependencies under UI/Editor and leave generated builds and probes outside Assets.
- UISpineSound belongs beside SkeletonGraphic. Use enabled direct child AudioSources named sfx_<Spine animation name>. Set Play On Awake off, enable Loop only for repeating cues, and leave runtime nodes Untagged. Keep WAV assets beside their skeleton, outside this tool directory.
- Use the current track instead of a separate entrance timer. Stop owned playback and release any temporary listener on disable. Respect project Master and SFX RTPC values without changing the system or game mixer.
- Runtime and preview use the same sources. Existing EditorOnly children are reserved for preview-only sounds. Keep .meta files with Unity components. Remove obsolete sources only when their prefab references have been migrated.
