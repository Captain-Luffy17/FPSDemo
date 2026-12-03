# FirstFPS

一个基于 Unity 和 Photon PUN 的多人第一人称射击游戏项目。项目包含在线房间、第一人称移动、枪械与近战武器、玩家生命值和排行榜等功能。

## 功能

- 通过 Photon PUN 连接大厅、浏览房间，并加入或创建房间
- 第一人称视角、鼠标视角控制、移动、冲刺和跳跃
- 枪械射击、弹药与换弹、后坐力、命中效果及音效
- 多种武器切换，以及近战武器攻击动画
- 多人玩家名称、生命值、击杀/死亡数据和得分排行榜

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

仓库还包含 Photon、TextMesh Pro、Cartoon FX 等第三方资源；请在使用、修改或再分发这些资源时遵守各自随附的许可证和使用条款。
