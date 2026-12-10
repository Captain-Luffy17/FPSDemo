# FPSDemo

一个基于 Unity 和 Photon PUN 的多人第一人称射击游戏项目。项目包含在线房间、第一人称移动、枪械与近战武器、玩家生命值和排行榜等功能。

## 功能

- 通过 Photon PUN 连接大厅、浏览房间，并加入或创建房间
- 第一人称视角、鼠标视角控制、移动、冲刺和跳跃
- 枪械射击、弹药与换弹、后坐力、命中效果及音效
- 多种武器切换，以及近战武器攻击动画
- 多人玩家名称、生命值、击杀/死亡数据和得分排行榜

## 技术难点

- **房间与玩家状态同步**：`RoomList` 维护 Photon 推送的 `RoomInfo` 增量更新（新增、变更、移除），统一重绘房间列表；玩家昵称通过 `RPC(AllBuffered)` 广播，保证中途加入的客户端也能正确显示已有玩家名称。
- **命中判定与伤害结算**：射击在本地用 `Physics.Raycast` 判定命中点与目标，命中特效通过 `PhotonNetwork.Instantiate` 同步到所有客户端；伤害通过 `PhotonView.RPC("TakeDamage", RpcTarget.All)` 广播，使各端的血条、血量文本和死亡表现保持一致。
- **击杀与排行榜数据**：击杀/死亡数写入 Photon `CustomProperties`，排行榜按 `Player.GetScore()` 排序后每秒从 `PlayerList` 重建，实时反映多人对局中的名次变化。
- **武器表现与射速控制**：用 `nextFire` 做射速节流，弹匣与备弹分离；后坐力通过 `SmoothDamp` 驱动枪模位移并按 `recoverLength` 回弹；切换武器、开火与换弹通过动画播放状态互斥，避免动作叠加。

## 开发环境

- Unity **2022.3.62f2c1**
- Photon Unity Networking (PUN)，已包含在 `Assets/Photon/` 中

## 打开项目

1. 安装 Unity Hub 和 Unity 2022.3.62f2c1。
2. 在 Unity Hub 中选择 **Add project from disk**，打开本仓库目录。
3. 等待 Unity 导入资源，然后打开 `Assets/Scenes/SampleScene.unity`。
4. 点击 **Play** 运行。该场景已配置为项目的启动场景。

## Photon 联机配置

项目使用 Photon PUN 的 Photon Cloud 联机。运行前请在 Photon Dashboard 创建或选择 Realtime 应用，并在 Unity 中通过 **Window > Photon Unity Networking** 配置该应用的 App ID。不要将个人凭据或仅供个人使用的 App ID 提交到公开仓库。

进入游戏后，可在房间界面选择已有房间，或输入房间名创建/加入房间。多个客户端使用同一个 Photon 应用配置即可互相连接。

## 默认操作

| 操作 | 按键 |
| --- | --- |
| 移动 | `W` `A` `S` `D` |
| 视角 | 鼠标移动 |
| 跳跃 | `Space` |
| 冲刺 | `Left Shift` |
| 射击 | 鼠标左键 |
| 换弹 | `R` |
| 切换武器 | `1` / `2` / `3` 或鼠标滚轮 |
| 近战攻击 | 鼠标左键 / 右键 |
| 显示排行榜 | 按住 `Tab` |

## 项目结构

```text
Assets/
├── Scenes/                 # 游戏场景
├── Scripts/                # 移动、武器、玩家、房间和排行榜逻辑
├── Photon/                 # Photon PUN 及其示例资源
├── SFX/                    # 游戏音效
└── source/                 # 武器模型和动画等资源
Packages/                   # Unity 包依赖清单
ProjectSettings/            # Unity 项目设置
```

## 待改进

- 命中判定目前由客户端发起：高延迟下可能出现“打中了但对方没掉血”，下一步改为 MasterClient 或服务器侧命中判定，客户端只负责表现与预测。
- 伤害通过 `RpcTarget.All` 广播，击杀计数也在射击端本地累加；后续应把结算收敛到单一权威端，避免多端重复计算。
- 房间列表更新时整表销毁重建，房间数量多时会产生 GC 峰值，可改为对象池或增量更新。
- 排行榜每秒无条件刷新并直接修改文本，可改为事件驱动，只在分数变化时更新。
- Photon SDK、音频与模型资源未使用 Git LFS，仓库体积较大，克隆较慢。

仓库还包含 Photon、TextMesh Pro、Cartoon FX 等第三方资源；请在使用、修改或再分发这些资源时遵守各自随附的许可证和使用条款。