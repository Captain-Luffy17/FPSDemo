# FirstFPS

**基于 Unity 2022 LTS + Photon PUN 2 的多人第一人称射击原型**  
*A multiplayer first-person shooter prototype built with Unity 2022 LTS and Photon PUN 2*

[功能](#功能--features) · [演示](#演示--demo) · [技术实现](#技术实现--engineering-highlights) · [架构](#架构--architecture) · [运行](#运行--getting-started)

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

- **联机房间 / Online rooms** — Photon 大厅房间列表、创建或加入房间、随机出生点重生。
- **第一人称移动 / FPS locomotion** — 鼠标视角、行走、冲刺、跳跃，以及地面与空中的差异化加速度。
- **枪械 / Gunplay** — 射线检测射击、弹匣与备弹、自动/手动换弹、后坐力与回正、命中粒子与音效。
- **武器切换 / Weapon switching** — AK、手枪、近战刀，数字键或滚轮切换，第三人称模型通过 RPC 同步。
- **生命与重生 / Health & respawn** — `[PunRPC]` 伤害结算、血条 UI、阵亡后自动重生并累计死亡数。
- **计分板 / Leaderboard** — 按住 `Tab` 显示，按分数排序，展示击杀/死亡。
- **音效同步 / Synced SFX** — 脚步与枪声通过 RPC 广播，随机 pitch/volume 避免重复感。

## 技术实现 / Engineering Highlights

- **网络生命周期**：`RoomList` 负责 `ConnectUsingSettings → JoinLobby → OnRoomListUpdate`，`RoomManager` 负责 `JoinOrCreateRoom → OnJoinedRoom → PhotonNetwork.Instantiate`，客户端无需关心底层状态机。
- **状态同步**：伤害、昵称、第三人称武器、脚步与枪声全部走 `PhotonView` + `[PunRPC]`；击杀/死亡写入 `Player.CustomProperties`，分数使用 PUN 内置 `AddScore`，排行榜读 `PhotonNetwork.PlayerList` 后按分数降序排列。
- **武器手感**：`Physics.Raycast` 命中判定 → 命中点网络实例化粒子 → `SmoothDamp` 驱动的后坐力位移与回正；换弹由 `Animation` 片段驱动，弹药 UI 与状态机保持同步。
- **移动控制**：Rigidbody + `ForceMode.VelocityChange`，地面/空中两套速度上限与空气控制系数，移动状态切换手部行走/待机动画。
- **表现细节**：武器 `Sway` 摆动、名称牌 `LookAt(Camera.main)` 始终朝向玩家；脚步音效由 `SendAnimationToSFX` 在动画事件中触发并经 RPC 广播。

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

## 操作 / Controls

| 操作 Action | 按键 Key |
| --- | --- |
| 移动 Move | `W` `A` `S` `D` |
| 视角 Look | 鼠标 Mouse |
| 跳跃 Jump | `Space` |
| 冲刺 Sprint | `Left Shift` |
| 射击 Fire | 鼠标左键 LMB |
| 换弹 Reload | `R` |
| 切换武器 Switch weapon | `1` / `2` / `3` 或滚轮 |
| 近战 Melee | 鼠标左键 / 右键 |
| 计分板 Leaderboard | 按住 `Tab` |

## 运行 / Getting started

1. 安装 Unity Hub 与 **Unity 2022.3.62f2c1**。
2. 在 Unity Hub 中选择 **Add project from disk** 打开本仓库目录。
3. 等待资源导入完成，打开 `Assets/Scenes/SampleScene.unity`。
4. 点击 **Play**。该场景已配置为启动场景。

### Photon 配置 / Photon setup

项目使用 Photon PUN 的 Photon Cloud。运行前请在 [Photon Dashboard](https://dashboard.photonengine.com/) 创建 Realtime 应用，并在 Unity 中通过 **Window > Photon Unity Networking** 填入自己的 App ID。**不要将个人凭据或仅供个人使用的 App ID 提交到公开仓库。**

进入游戏后，可在房间界面选择已有房间，或输入房间名创建/加入房间；多个客户端使用同一个 Photon 应用即可互相连接。

## 项目结构 / Project structure

```text
Assets/
├── Scenes/                 # SampleScene 启动场景
├── Scripts/                # 移动、武器、玩家、房间、排行榜逻辑
├── Photon/                 # Photon PUN 2 及示例资源
├── SFX/                    # 音效
├── source/                 # 武器模型与动画
└── textures/               # 贴图
docs/media/                 # README 演示截图与录屏
Packages/                   # Unity 包依赖清单
ProjectSettings/            # Unity 项目设置
```

## 第三方资源 / Third-party assets

仓库还包含 Photon PUN 2、TextMesh Pro、Cartoon FX Remaster、Kino Bloom、Toony Colors Pro 等第三方资源，使用时请遵守各自随附的许可证与使用条款。

## 已知限制 / Known limitations

- UI 为原型占位级别；HUD 的弹药/血量文本贴近屏幕边缘，在部分分辨率下会被裁切。
- `Assets/Photon/PhotonUnityNetworking/Resources/PhotonServerSettings.asset` 保留了一个可用的示例 App ID，公开部署前请替换为自己的配置。
- 目前没有自动化测试与 CI 构建流程。