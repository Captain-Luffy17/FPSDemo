# FPSDemo

**基于 Unity 2022 LTS + Photon PUN 2 的多人第一人称射击项目**  
*A multiplayer first-person shooter built with Unity 2022 LTS and Photon PUN 2*

[演示](#演示--demo) · [功能](#功能--features) · [技术难点](#技术难点--technical-challenges) · [架构](#架构--architecture) · [打开项目](#打开项目--getting-started) · [待改进](#待改进--known-issues--roadmap)

![Unity](https://img.shields.io/badge/Unity-2022.3.62f2c1-000000?logo=unity&logoColor=white)
![Photon PUN 2](https://img.shields.io/badge/Photon-PUN%202-0B5FFF)
![C#](https://img.shields.io/badge/C%23-Unity-239120?logo=csharp&logoColor=white)
![Platform](https://img.shields.io/badge/Platform-Windows-0078D6?logo=windows&logoColor=white)

![Gameplay](docs/media/gameplay.gif)

> 9 秒节选：瞄准、射击、命中特效与换弹；完整 34 秒录屏见 [gameplay.mp4](docs/media/gameplay.mp4)。  
> 9-second highlight: aiming, firing, hit VFX and reloading. Full 34-second recording: [gameplay.mp4](docs/media/gameplay.mp4).

## 演示 / Demo

| 房间大厅 Room Lobby | 创建房间 Create Room |
| :---: | :---: |
| ![Lobby](docs/media/lobby.png) | ![Create room](docs/media/create-room.png) |
| **昵称与加入 Nickname / Join** | **连接中 Connecting** |
| ![Nickname](docs/media/player-name.png) | ![Connecting](docs/media/connecting.png) |

近战攻击（刀）/ Melee attack (knife):

![Knife](docs/media/knife.gif)

## 功能 / Features

- 通过 Photon PUN 连接大厅、浏览房间，并加入或创建房间
- 第一人称视角、鼠标视角控制、移动、冲刺和跳跃
- 枪械射击、弹药与换弹、后坐力、命中效果及音效
- 多种武器切换，以及近战武器攻击动画
- 多人玩家名称、生命值、击杀/死亡数据和得分排行榜
- AI 敌人：MasterClient 权威生成与同步，LLM（DeepSeek）给出高层战术意图，本地状态机兜底，没有 API 也能打

## 技术难点 / Technical challenges

- **房间与玩家状态同步**：`RoomList` 维护 Photon 推送的 `RoomInfo` 增量更新（新增、变更、移除），统一重绘房间列表；玩家昵称通过 `RPC(AllBuffered)` 广播，保证中途加入的客户端也能正确显示已有玩家名称。
- **命中判定与伤害结算**：射击在本地用 `Physics.Raycast` 判定命中点与目标，命中特效通过 `PhotonNetwork.Instantiate` 同步到所有客户端；伤害通过 `PhotonView.RPC("TakeDamage", RpcTarget.All)` 广播，使各端的血条、血量文本和死亡表现保持一致。
- **击杀与排行榜数据**：击杀/死亡数写入 Photon `CustomProperties`，排行榜按 `Player.GetScore()` 排序后每秒从 `PlayerList` 重建，实时反映多人对局中的名次变化。
- **武器表现与射速控制**：用 `nextFire` 做射速节流，弹匣与备弹分离；后坐力通过 `SmoothDamp` 驱动枪模位移并按 `recoverLength` 回弹；切换武器、开火与换弹通过动画播放状态互斥，避免动作叠加。

## AI 敌人 / AI enemies

```mermaid
flowchart LR
    A[AIDirector<br/>MasterClient] -->|每 2.5s 轮询| B[LlmBrain<br/>DeepSeek chat/completions]
    B -->|JSON 高层意图| A
    A -->|ApplyIntent| C[AIEnemyController<br/>本地执行器]
    D[LocalBrain<br/>状态机] -->|超时 / 401 / 非法动作| C
    C -->|PhotonView · IPunObservable| E[其他客户端]
```

**决策链路 / Decision pipeline**

1. `AIDirector` 在 MasterClient 上生成 AI，并轮流为某个 AI 组装战场快照（自身血量与状态、可见玩家、掩体距离、**上一轮执行结果**）。
2. `LlmBrain` 请求 DeepSeek（OpenAI 兼容 `/chat/completions`），要求输出**结构化 JSON 意图**：
   `{"action":"Flank","target":"player-1","speech":"从侧翼包抄！"}`
3. 意图只决定「去哪 / 打谁 / 压制还是撤退」，寻路、瞄准、点射全部由本地执行器完成，因此不受网络延迟影响。
4. 请求超时、鉴权失败、返回非法动作时自动回退 `LocalBrain`（巡逻 → 逼近 → 交火 → 残血撤退），AI 不会变成木头人。
5. 名字变**琥珀色**表示该 AI 当前由 LLM 驱动；`speech` 会显示在头顶 4 秒，同时写入 Console。

### 决策闭环 / Closed loop

`AIIntentTracker` 在每次意图下达时记录起点（距离、血量），2.5 秒后自动判定结果并写入 4 条滚动历史，随快照一起回灌给模型：

```json
{
  "self": "AI-02", "hp": 88, "state": "Attack",
  "lastAction": "Flank -> player-1",
  "lastOutcome": "[LLM] Flank->player-1 : 被阻挡/未前进 (0.2m) (距 12.0->11.8m, HP 100->88)",
  "history": ["[本地] FocusFire->player-1 : 命中 8 点 ...", "..."],
  "enemies": [ ... ], "covers": [ ... ]
}
```

判定规则：`FocusFire/Hold` 看是否造成伤害，`Advance/Flank` 看距离是否缩短，`Retreat` 看是否拉开距离或未受伤，目标丢失 / 被新指令取代会单独记录。
于是模型能读到「上次绕侧被墙挡住」，下一轮改走另一侧 —— 这就是从开环变成闭环。

### 输出校验与容错 / Validation & resilience

| 层 | 检查 | 失败处理 |
|---|---|---|
| 语法 | `JsonUtility` 解析 + 从 Markdown/前后缀中抠出 JSON 对象 | `Fatal` → 降级 `LocalBrain` |
| 结构 | `action` 必填且在 `allowedActions` 内（大小写不敏感）、`speech` 超长自动截断 | `Repairable` → **带修正提示重试 1 次** |
| 语义 | `Advance/Flank/FocusFire` 必须指定 `target`，且 target 必须存在于 `enemies`；`Flank/FocusFire` 还要求目标可见 | `Repairable` → 同上 |

- **修复重试**：第二次请求会追加一条 user 消息，说明上次为什么被拒（附可用 action 与可见 target 列表），模型通常一次就能改对。
- **熔断**：连续 5 次失败后暂停请求 60 秒（`LlmRetryPolicy`），期间全部走本地状态机，避免无效计费与日志刷屏。
- 校验器、追踪器、重试策略都是**纯 C#**（不依赖 UnityEngine），配套 50 条断言可脱离编辑器运行：
  `dotnet run --project Tests/AiLogicTests`

### 实测 / Verified

| 场景 | 结果 |
|---|---|
| LLM 首轮返回非法 action（`"绕侧"`） | 校验拒绝 → 带修正提示重试 → 第二次成功（`repairAttempts=1, repaired=1`） |
| 闭环回灌 | 快照中出现真实结果：`[LLM] Advance->player-1 : 推进 7.9m (距 15.2->7.2m, HP 100->100)`，历史滚动 4 条 |
| 服务端持续 500 | 5 次失败后熔断，6 秒内请求数不再增长，AI 仍用本地状态机正常移动作战 |

**同步与权威 / Authority & sync**

- 只有 MasterClient 跑 AI 逻辑，位置 / 朝向 / 血量 / 状态通过 `IPunObservable` 序列化，客户端做插值。
- 伤害统一走 `PhotonView.RPC("TakeDamage", RpcTarget.All)`，由权威端结算；死亡后 MasterClient 销毁并在 3 秒后补位。
- `OnMasterClientSwitched` 时新 Master 自动 `TransferOwnership` 接管，AI 不会因为主机离开而卡死。

**预制体 / Prefab**

`Assets/resources/AIEnemy.prefab` 由 `Tools > FPS > AI > Rebuild AI Enemy Prefab` 生成（含 Rigidbody、胶囊碰撞、PhotonView、名称/台词 TMP、枪口点），可随时重建。

**相关项目 / Related project**

把 Unity 编辑器本身包装成 LLM 可调用工具（MCP + function calling + 离线评测）的部分已拆分为独立仓库：
[Captain-Luffy17/unity-tool-agent](https://github.com/Captain-Luffy17/unity-tool-agent)。

## 架构 / Architecture

```mermaid
flowchart LR
    subgraph Client[客户端 / Client]
        RL[RoomList<br/>连接 · 大厅 · 房间列表]
        RM[RoomManager<br/>加入房间 · 生成玩家 · 计分]
        P[Player Prefab<br/>Movement · Weapon · Health]
        LB[LeaderBoard<br/>Tab 计分板]
    end

    RL -->|ConnectUsingSettings| M[(Photon Master)]
    M -->|OnConnectedToMaster| L[(Lobby)]
    L -->|OnRoomListUpdate| RL
    RL -->|JoinOrCreateRoom| R[(Room)]
    R -->|OnJoinedRoom| RM
    RM -->|PhotonNetwork.Instantiate| P
    P <-->|PhotonView / PunRPC| R
    LB ---|CustomProperties: kills / deaths| P
```

| 模块 Module | 职责 Responsibility | 关键实现 Key implementation |
| --- | --- | --- |
| `Movement` | 第一人称移动、跳跃、冲刺、空中控制 | Rigidbody + VelocityChange、地面检测、手部动画切换 |
| `MouseLook` | 鼠标视角、俯仰角限制、平滑 | 目标朝向 + 插值、`clampInDegrees` |
| `Weapon` | 射击、弹药、换弹、后坐力 | Raycast、动画换弹、`SmoothDamp` 回正、命中粒子 |
| `WeaponSwitcher` | 武器切换 | 数字键/滚轮、切换动画、RPC `setTPWeapon` |
| `Health` | 生命值、血条、重生 | `[PunRPC] TakeDamage`、死亡计数 |
| `LeaderBoard` | 计分板 | `PlayerList` 排序、`CustomProperties` 读写 |
| `RoomList` / `RoomManager` | 大厅与房间流程 | PUN 回调、房间列表 UI、随机出生点 |
| `PlayerPhontonSoundManager` | 音频同步 | RPC 广播脚步/枪声，随机 pitch/volume |
| `knivecontroller` | 近战攻击 | 左右手动画 + 冷却 |
| `Sway` / `FaceObjectToCamera` | 表现细节 | 武器摆动、名称牌朝向相机 |

## 开发环境 / Environment

- Unity **2022.3.62f2c1**
- Photon Unity Networking (PUN)，已包含在 `Assets/Photon/` 中

## 打开项目 / Getting started

1. 安装 Unity Hub 和 Unity 2022.3.62f2c1。
2. 在 Unity Hub 中选择 **Add project from disk**，打开本仓库目录。
3. 等待 Unity 导入资源，然后打开 `Assets/Scenes/SampleScene.unity`。
4. 点击 **Play** 运行。该场景已配置为项目的启动场景。

## Photon 联机配置 / Photon setup

项目使用 Photon PUN 的 Photon Cloud 联机。运行前请在 Photon Dashboard 创建或选择 Realtime 应用，并在 Unity 中通过 **Window > Photon Unity Networking** 配置该应用的 App ID。不要将个人凭据或仅供个人使用的 App ID 提交到公开仓库。

进入游戏后，可在房间界面选择已有房间，或输入房间名创建/加入房间。多个客户端使用同一个 Photon 应用配置即可互相连接。

## 默认操作 / Controls

| 操作 Action | 按键 Key |
| --- | --- |
| 移动 Move | `W` `A` `S` `D` |
| 视角 Look | 鼠标移动 Mouse |
| 跳跃 Jump | `Space` |
| 冲刺 Sprint | `Left Shift` |
| 射击 Fire | 鼠标左键 LMB |
| 换弹 Reload | `R` |
| 切换武器 Switch weapon | `1` / `2` / `3` 或鼠标滚轮 |
| 近战攻击 Melee | 鼠标左键 / 右键 |
| 显示排行榜 Leaderboard | 按住 `Tab` |

## 项目结构 / Project structure

```text
Assets/
├── Scenes/                 # 游戏场景
├── Scripts/                # 玩家、武器、房间、排行榜逻辑
│   ├── AI/                 # AIDirector / AIEnemyController / LlmBrain / LocalBrain
│   ├── Config/             # GameSecrets（本地密钥加载）
│   ├── Editor/             # AI 预制体生成工具
│   └── ...
├── Resources/              # Player / AIEnemy 预制体，Secrets.local.example.json
├── Photon/                 # Photon PUN 及其示例资源
├── SFX/                    # 游戏音效
└── source/                 # 武器模型和动画等资源
docs/media/                 # README 演示截图、GIF 与录屏
Tests/AiLogicTests/         # 纯 C# 逻辑测试（dotnet run 即可，不依赖 Unity）
Packages/                   # Unity 包依赖清单
ProjectSettings/            # Unity 项目设置
```

## 待改进 / Known issues & roadmap

- 命中判定目前由客户端发起：高延迟下可能出现“打中了但对方没掉血”，下一步改为 MasterClient 或服务器侧命中判定，客户端只负责表现与预测。
- 伤害通过 `RpcTarget.All` 广播，击杀计数也在射击端本地累加；后续应把结算收敛到单一权威端，避免多端重复计算。
- 房间列表更新时整表销毁重建，房间数量多时会产生 GC 峰值，可改为对象池或增量更新。
- 排行榜每秒无条件刷新并直接修改文本，可改为事件驱动，只在分数变化时更新。
- Photon SDK、音频与模型资源未使用 Git LFS，仓库体积较大，克隆较慢。
- UI 仍为原型占位级别：HUD 的弹药与血量文本贴近屏幕边缘，部分分辨率下会被裁切。
- `Assets/Photon/PhotonUnityNetworking/Resources/PhotonServerSettings.asset` 里的 App ID 已清空，本地运行时由 `Secrets.local.json` 注入；忘记配置会直接报错提示。
- AI 只用到高层意图，还没有做「听觉感知 / 队友协同 / 掩体寻路」；`LocalBrain` 的移动也是直线避障，复杂关卡需要接 NavMesh。

## 敏感信息 / Secrets

Photon App ID 与 AI API Key 都不再写进仓库（`PhotonServerSettings.asset` 里已清空）：

1. 复制 `Assets/Resources/Secrets.local.example.json` 为 `Assets/Resources/Secrets.local.json`（该文件已被 `.gitignore` 忽略）。
2. 填入 `photon.appId` 与 `ai.apiKey`（DeepSeek 的 Key）。
3. 也可以用环境变量 `PHOTON_APP_ID` / `AI_API_KEY`，优先级高于文件。

`offlineMode: true` 时会跳过 Photon 大厅、直接开本地房间，**不需要联网也不需要 Photon App ID** 就能单独试玩 AI；要联机时改成 `false` 并填 App ID。

> 历史提交里曾经包含过一个 Photon App ID，该提交已被重写清除；仍在别处克隆过仓库的话建议直接删掉重新克隆，并在 Photon Dashboard 重置 App ID。

## 第三方资源 / Third-party assets

仓库还包含 Photon、TextMesh Pro、Cartoon FX 等第三方资源；请在使用、修改或再分发这些资源时遵守各自随附的许可证和使用条款。