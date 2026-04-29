# VRUnity — Quest 3 Unity client for vr-pepper-ros2

Quest 3 + Unity 6 客户端，给 [`vr-pepper-ros2`](https://github.com/chewing-void/peppermirror)
发关节命令，把 wizard 的头/手姿态镜像到 Pepper 机器人。

姊妹仓库 / sister repo: <https://github.com/chewing-void/peppermirror>

## 当前状态（2026-04-29）

- ✅ HMD 旋转 → Pepper HeadYaw/HeadPitch + >45° 触发底盘转向
- ✅ 双臂 v1 镜像（控制器位置 → ShoulderPitch + ShoulderRoll）
- ✅ 双手抓握（grip → 张合）
- ✅ 左摇杆控制底盘
- ✅ VR HUD 显示状态（ROS / HMD / Ctrl）
- ⏳ 完整 Jacobian IK 带肘弯
- ⏳ T-pose 校准流程

## Unity 版本

**`6000.4.0f1`**（Unity 6.0.4）。Editor 版本不一致打开会强制 upgrade，慎用旧版。

## 主脚本

`Assets/Scripts/PepperTeleop.cs` — HMD 镜像 + 双臂 IK + HUD + ROS 发包。

其它：
- `Assets/Scripts/PepperCameraPublisher.cs` — 相机帧 → ROS topic（暂未启用）
- `Assets/Scripts/PepperMaterialSetup.cs` — 材质初始化辅助
- `Assets/Scripts/Pepperroscontroller.cs` / `Pepperrospublisher.cs` — 早期 ROS 接入实验脚本

主场景：`Assets/Scenes/PepperVR_Main.unity`

---

## 在新电脑上从零部署（~30 min）

### 0. 前置

- Quest 3 + Quest Link 线
- Unity Hub
- Git
- 姊妹项目 `vr-pepper-ros2` 已经按它自己的 `docs/DEPLOYMENT.md` 部署好
  （Choregraphe + WSL2 + ROS 2 + bridge 这套），并且能用
  `scripts/start_teleop.bat` 一键拉起

### 1. 克隆本仓库

放哪都行，路径无要求（不会被脚本引用）：

```powershell
git clone git@github.com:chewing-void/VRUnity.git C:\path\to\VRUnity
# 或 HTTPS:
# git clone https://github.com/chewing-void/VRUnity.git C:\path\to\VRUnity
```

### 2. Unity Hub 打开

1. **装 Unity Editor 6000.4.0f1**（Unity Hub → Installs → Install Editor → Archive → 6.0.4）
   构建模块至少勾上：
   - **Android Build Support**（Quest 是 Android）
     - Android SDK & NDK Tools
     - OpenJDK
   - **Windows Build Support (IL2CPP)**（Quest Link / PCVR 模式用）
2. Unity Hub → Open → 选 `C:\path\to\VRUnity`
3. 第一次打开：**等很久**（10–20 min），Unity 会重建 `Library/`、解析所有 Package、
   把 `manifest.json` 里那两个 git 包 (`ROS-TCP-Connector` / `URDF-Importer`) 拉下来。
4. Console 里如果报 "missing prefab" / "missing script" 之类，多半是 §3 的可选资源没装。

### 3. 可选：再导入被 gitignore 掉的资源

下面这些目录在 `.gitignore` 里，仓库不带，按需自己加回去：

| 目录 | 用途 | 怎么拿回来 |
|---|---|---|
| `Assets/HighQualityBricks&Walls/` | 砖墙贴图（Asset Store） | Unity Asset Store 重新导入；记原作者/包名 |
| `Assets/ALP_Assets/` | Auto LOD Pro 等 | Asset Store 重新导入 |
| `Assets/Gauss/` `Assets/GaussianAssets/` | 3DGS 实验数据（共 ~1.4 GB） | 从外部存储（OneDrive / U 盘）拷回来 |
| `Assets/SourceFiles/` | 大型源资源 | 从外部存储拷回来 |
| `Assets/Tutorials/` | Unity 自带教学 | 不用导，可以丢 |

如果场景里有 missing reference，多半就缺上面其中一项；按需补回。
**主功能 (PepperTeleop / HUD / ROS / 双臂 / HMD)** 只用到 `Scripts/` `Scenes/` `Prefabs/`
`Materials/` `XR/` `XRI/` `RosMessages/` `pepper1.0_generated_urdf/`，这些都在仓库里。

### 4. 配 ROS 连接 IP

Hierarchy 里找到挂着 `PepperTeleop` 组件的 GameObject（一般在场景根上），Inspector 里：

- **ROS IP Address** = 跑 ROS 2 那台 Windows / WSL 主机的 LAN IP
  （单机本地开发就是 `127.0.0.1`，跨机就是真 LAN IP，比如 `192.168.0.49`）
- **ROS Port** = `10000`（默认，对应 `pepper_vr.launch.py` 里的 `ros_tcp_endpoint`）

### 5. 跑

1. 在跑 ROS 那台机器上启 `vr-pepper-ros2` 那一套（`scripts\start_teleop.bat`）
2. 戴 Quest 3 + Quest Link 连 PC
3. Unity Editor 打开 `Assets/Scenes/PepperVR_Main.unity`
4. Hierarchy 确认只有 **一个** `XR Origin (VR)`（之前出现过两个互相打架）
5. PepperTeleop 组件 Inspector → **HMD Transform** 拖入 `XR Origin → Camera Offset → Main Camera`
6. 点 Play，**等 ~20 秒**（OpenXR 异步注册控制器和 HMD pose）
7. HUD 应该出现在视野前下方，三行全绿就 OK：
   - `ROS  : OK <ip>:10000`
   - `HMD  : OK`
   - `Ctrl : L=✓ R=✓ (2/2)`
8. 戴上头盔（proximity sensor 触发 OpenXR session）开始动头/手

### 6. 重新校准

戴歪了 → 摆正头 → 按右手柄 **A 键**。HUD 上 `Body : θ=` 也会清零。

---

## 调试套路

| 现象 | 看哪 |
|---|---|
| HUD 上 `ROS : ...` 不绿 | (a) ROS 端 `ros_tcp_endpoint` 没起；(b) Unity 里 `ROS IP Address` 错；(c) 防火墙挡 10000 |
| `HMD : ...` 不绿 | TrackedPoseDriver 还没把 pose 写进 Camera。等 ~20 s；或者头盔还没戴上、proximity sensor 没触发 |
| `Ctrl : L=✗` | OpenXR 还没 bind 控制器。按一下手柄任意键、或重启 Editor Play |
| Pepper 不动 | 数值变了 → ROS 端 `ros2 topic hz /pepper/head/command` 看到了没 |
| 改了脚本没效果 | Editor 必须重新编译；改完场景没保存也会丢 |

更深一层的坑（Unity 6 OpenXR 输入子系统的几个 quirks、IK 公式、坐标系约定）参见
姊妹仓库的 `docs/VR_TELEOP_RESUME.md`。

---

## 同步回去

工作流程：

1. 在哪台机器上动了脚本/场景/prefab → 在那台机器上 `git add` + `git commit` + `git push`
2. 切到另一台 → `git pull`
3. Unity 自动重新 import 改动的 asset

**不要 commit `Library/` `Logs/` `Temp/` `UserSettings/`**——已经在 `.gitignore` 里了，
不会被 add。`UserSettings/` 含每台机器的本地视图状态，本来就是 per-machine 的。

如果以后想把 Gauss/HighQualityBricks 也纳入版本管理，需要先开 Git LFS：

```bash
git lfs install
git lfs track "*.fbx" "*.png" "*.tga" "*.psd" "*.wav" "*.mp3" "*.bytes" "*.unity3d"
git add .gitattributes
```

注意 GitHub 免费 LFS 配额：1 GB 存储 + 1 GB/月带宽，2 GB 的 3DGS 数据走 LFS 会很快爆掉，
更建议外部存储（OneDrive / Google Drive / 硬盘）。
