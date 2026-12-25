# Unity UI Index

只读扫描 Unity 文本序列化的 prefab、动画和控制器，建立本机 SQLite 索引。适合查找挂件、布局字段、组件来源与嵌套复用。仅需要 Python 3.10+ 标准库，不启动 Unity。

## 使用

在工具目录运行下面的命令。三个参数依次为工程根目录、Assets 下的扫描目录和一个尚不存在的库文件。运行前确保源文件已保存且没有正在进行的资源更新。

```powershell
python -B .\unity_ui_index.py "D:\Game" "D:\Game\Assets\UI" "D:\LocalReports\ui-v1.sqlite"
```

每次用新文件名。扫描器会拒绝已存在的目标及工程内的输出。扫描过程中请勿中断或读取为完整结果。成功时控制台打印计数，并执行 SQLite quick_check。若出现异常，请保留旧版，重新选择输出名运行。结果包含项目路径与序列化数据，仅供本地使用，不随工具发布。

## 查询

SQLite 中可用下列查询查看节点挂接及被引用最多的组件。

```sql
SELECT c.type, n.prefab, n.path, c.enabled, c.fields
FROM component c JOIN node n ON n.prefab=c.prefab AND n.id=c.node_id
WHERE c.type='HorizontalLayoutGroup' LIMIT 20;

SELECT a.path, count(*) AS placements, count(DISTINCT i.prefab) AS parents
FROM instance i JOIN asset a ON a.guid=i.source_guid
GROUP BY a.path ORDER BY parents DESC LIMIT 20;
```

- prefab 与 node 表仅统计文件自身完整定义的节点，路径包含根节点。active 为自身开关，未计算继承。路径遇到无法在本文件展开的父级时保留 @ 和本地编号。按 prefab 和 id 识别节点，同名路径不合并。
- component 含原生组件和脚本。type 对脚本采用脚本文件名，保留 script_guid。无法解析的脚本保留 MonoBehaviour。fields 仅提取部分短单行属性，省略正文、空字段和嵌套内容，不用于回写。
- instance 记录嵌套或变体来源。stripped 是序列化占位引用。override_value 记录常规单行属性覆盖，不计算最终继承值。asset 收录范围内的元数据和工程 Assets、Packages 及本机包缓存下的脚本元数据。范围外的资源可能无法解析。
- reference 是序列化外部引用的出现次数，包括覆盖目标。binding 为动画文档中 path 字段的线索，可包含数字哈希、空根路径和重复曲线。不能直接判定动画有效性。
- issue 记录检测到的异常，空表不等于运行时验证通过。限常规 Unity YAML 格式，不支持二进制资产语义分析。对特殊字段、跨文件继承和实际显示效果须回查原文件或编辑器。
