# Effect Preview

在不进入 Play Mode 的情况下，从 Scene 视图的 `Prefab导航` 工具栏预览当前 UI Prefab 的运行时动效。

脚本入口集中在 `UIEffectPreview.cs`，这是一个独立编辑器工具文件。

## 使用方式

- 打开一个 UI Prefab。
- 打开 Prefab 后无需选择节点；工具会扫描当前 Prefab 里所有已开启节点的动效。
- 点击 `动态预览` 开始播放，再次点击停止并复位到点击前的临时预览状态。
- Scene 视图飘字只提示 `动态预览开始` / `动态预览已停止`；粒子、Spine、Animator 统计只写入 Console 日志。
- 默认预览粒子、Spine 和项目 UI shader 材质动态。需要把 `Animator` / legacy `Animation` 也纳入预览时，先勾选 `UITools/动态预览包含animator`。
- 普通 Scene 中必须先选择目标节点，工具不会自动播放整个场景的动效。
- 备用菜单：`Tools/UI/Effect Preview/Play or Stop Dynamic Effects`。

## Spine 音效

- 打开带有配套音效的 Prefab 时，默认一起预览动画与声音。再次点击「动态预览」即可停止。取消勾选「UITools/打开带音效的 Spine 时自动预览」后，仅在点击「动态预览」时播放。
- 在 Spine 节点下为每段动画创建一个直接子节点，名称用 `sfx_` 加动画名，例如 `sfx_in` 和 `sfx_idle`。挂 AudioSource，指定同目录配套 WAV，关掉 Play On Awake。要单独静音，可勾选该音源的 Mute。
- 只供预览时，子节点标记为 `EditorOnly`。需要游戏内播放时，把子节点设为 `Untagged`，在父级 SkeletonGraphic 上挂 `UISpineSound`，只给待机音源勾选 Loop。运行时按第 0 轨的实际动画选取音源，总音量与音效音量跟随 Wwise。预览工具在 Play Mode 中会自动停用。
- 登场播放一次，转入待机时自动换成循环音。一次预览一个音轨，优先跟随第一个启用且配有音效的 Spine。切换角色时先关闭旧节点，再开启新节点。
- 使用 Unity 编辑器的音频试听通道。音量由素材本身决定，循环跟随动画。不会调用游戏音频中间件，不需要进入 Play Mode。

## 当前支持

- Unity `ParticleSystem`，包含拖尾、Sub Emitters 等由粒子系统自身驱动的表现。
- Spine `SkeletonGraphic`、`SkeletonAnimation`、`SkeletonMecanim`。
- 项目 `UIShaderParamHelper_vx_common_shader` / `vx_common_shader` 材质动效；预览时会临时推进 `_UnscaleTime`，停止后恢复进入预览前的全局 shader 时间。
- 可选：Unity `Animator`。
- 可选：Legacy `Animation`。
- 如果节点上有 `UIPanelAnimation`，优先按项目运行时约定播放 `enter`，并在配置允许时自动转入 `loop`。
- 勾选 `动态预览包含animator` 后，如果 `Animator` 没有 `UIPanelAnimation`，会重新绑定并更新 Animator，让 Animator Controller 从 Entry/default state 自己开始走，并按 Controller 里的 transition 继续播放。

## 预览边界

- 工具只推进编辑器中的临时播放状态，不修改粒子、Spine、Animator 或 Animation 的源参数，不创建 Undo，不保存到 Prefab。
- `Animator` 和 legacy `Animation` 默认不参与预览；参与时会通过本工具的临时快照在停止时恢复到点击预览前的可见状态。
- 自定义脚本、其他 shader 全局时间、Timeline、通用场景音源、游戏音频中间件和 Visual Effect Graph 仍需要 Play Mode 或专用预览器。
- 脚本重编译、进入 Play Mode、退出 Unity、切换/关闭 Prefab 时，预览会自动停止并复位。
