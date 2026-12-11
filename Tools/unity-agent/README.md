# unity-agent — 把 Unity 编辑器变成 Agent 可调用的工具层

一个**可运行、可评测**的 LLM 工具调用（tool-use）样例：让模型通过结构化工具操作真实的 Unity 编辑器，
而不是停留在"聊天"层面。

- **MCP 服务器**：把工具以 MCP 协议暴露给任意 MCP 客户端（Claude Desktop / Cursor / VS Code）
- **Agent 循环**：OpenAI 兼容 function calling，支持并行 tool_calls、错误回灌、步数上限
- **评测集**：9 个任务覆盖查询 / 修改 / 多对象 / 视觉校验 / 失败恢复，跑完输出成功率与平均步数

```
┌──────────────┐   tools schema   ┌──────────────────┐   POST /command   ┌────────────────────────┐
│  LLM (任意)   │ ───────────────▶ │  unity_agent      │ ────────────────▶ │ Unity Editor           │
│              │ ◀─────────────── │  agent loop       │ ◀──────────────── │ UnityToolBridge (C#)    │
└──────────────┘   tool results   │  + tool dispatch  │   JSON (ok/data)  │ 主线程队列 + 9 个 op     │
                                  └──────────────────┘                   └────────────────────────┘
                                          ▲
                                          │ 同一批工具也能以 MCP 暴露
                                  ┌───────┴────────┐
                                  │ mcp_server.py  │  ◀── Claude / Cursor / VS Code
                                  └────────────────┘
```

## 为什么要自己写桥接，而不是直接用现成插件

- **工具粒度可控**：底层 op 是"命令"，上层工具是"意图"。`find_objects` 比 `scene.hierarchy` 更贴近模型要做的决定，
  评测里工具选择准确率 100% 就是靠这一层语义化。
- **可离线评测**：桥接是纯 .NET + Editor API，不依赖第三方插件版本，评测结果可复现。
- **主线程安全**：Unity API 非线程安全，所有调用经队列回到 `EditorApplication.update` 执行；
  HTTP 线程只负责收发，20 秒超时兜底。

## 工具清单

| 工具 | 对应 op | 用途 |
| --- | --- | --- |
| `get_scene_tree` | `scene.hierarchy` | 读场景层级（可指定根节点与展开层数） |
| `find_objects` | `object.find` | 按名字片段查找对象 |
| `get_object` | `object.info` | 读单个对象的位置 / 旋转 / 缩放 / 组件 |
| `set_position` | `object.setTransform` | 设置世界坐标（带 Undo 记录） |
| `set_component_property` | `component.set` | 改序列化属性（`m_Enabled`、`m_Convex` …） |
| `get_compile_errors` | `compile.errors` | 读编辑器日志中的编译错误 |
| `capture_camera` | `camera.capture` | 相机渲染 PNG 落盘 |
| `compare_images` | `image.diff` | 两图逐像素比较，返回差异比例 |

> 另有 `component.get`（读单个属性，用于 agent 修改后自检）。

## 快速开始

1. **启动 Unity 端**：用 Unity 打开本项目，桥接会在域重载后自动启动并监听 `127.0.0.1:7877`
   （菜单 `Tools > FPS > Agent Bridge > Restart` 可手动重启；日志在 `Temp/agent-bridge/bridge.log`）。
2. **验证连通**：
   ```bash
   curl -s -X POST http://127.0.0.1:7877/command \
     -d '{"op":"ping","args":"{}"}'
   ```
3. **跑评测（离线，无需 API Key）**：
   ```bash
   python Tools/unity-agent/evals/run_evals.py
   ```
4. **接真实模型**：
   ```bash
   set AI_API_KEY=sk-xxx
   set AI_BASE_URL=https://api.deepseek.com/v1
   set AI_MODEL=deepseek-chat
   python Tools/unity-agent/evals/run_evals.py --provider openai
   ```
5. **接 MCP 客户端**（stdio）：
   ```bash
   python -m unity_agent.mcp_server
   ```

## 评测结果

当前场景（`Assets/Scenes/SampleScene.unity`），脚本化 LLM（验证管线本身）：

```
[PASS] count-spawnpoints      steps=1 tools=find_objects
[PASS] describe-hesco         steps=1 tools=get_object
[PASS] raise-pallette         steps=1 tools=set_position
[PASS] move-two-boxes         steps=2 tools=set_position,set_position
[PASS] disable-animator       steps=1 tools=set_component_property
[PASS] compile-check          steps=1 tools=get_compile_errors
[PASS] capture-and-compare    steps=3 tools=capture_camera,capture_camera,compare_images
[PASS] error-recovery         steps=1 tools=set_position
[PASS] restore-scene          steps=4 tools=find_objects,set_position,set_position,set_position

success=9/9 (100%)  tool_accuracy=9/9  avg_steps=1.7
```

评测不是"看输出像不像"，而是**回查世界状态**：

- `raise-pallette` 跑完后用 `object.info` 校验 `position == -4.37,3,9.26`（容差 0.05）
- `disable-animator` 用 `component.get` 校验 `m_Enabled == false`
- `error-recovery` 要求至少 1 次工具失败，且最终回答明确说明"找不到"

## 离线测试

```bash
python Tools/unity-agent/tests/test_smoke.py
```

覆盖工具层的未知工具 / 错误参数兜底，以及用本地假网关验证 function calling 的请求构造与多轮 tool 消息回灌。

## 目录

```
Assets/Editor/
  UnityToolBridge.cs     # TCP + 最小 HTTP/1.1、主线程队列、看门狗自启
  CommandRouter.cs       # 9 个 op 的实现与手写 JSON 序列化
Tools/unity-agent/
  unity_agent/
    bridge.py            # Unity 桥接客户端
    tools.py             # 工具 schema（OpenAI function 格式）+ 参数归一 + 分发
    llm.py               # OpenAI 兼容客户端 + 脚本化客户端（离线）
    agent.py             # tool-calling 循环
    mcp_server.py        # MCP stdio 服务器
  evals/
    tasks.json           # 9 个任务：指令 + 前置状态 + 期望工具 + 状态检查
    run_evals.py         # 评测执行器与指标
  tests/
    test_smoke.py        # 离线冒烟测试
```

## 已知限制

- 目前只支持"单场景、单步操作"，没有事务回滚；批量修改失败时可能留下部分变更。
- 工具参数是扁平结构，复杂对象（如 Prefab 引用）暂不支持。
- `capture_camera` 依赖场景里有 Camera；编辑模式下渲染不会执行 `OnPreRender` 之类的运行时逻辑。
- 没有做多 agent 协作与长程任务分解，评测集规模也偏小（9 条）——下一步是扩到 30+ 条并加入"需要计划"的多步任务。
