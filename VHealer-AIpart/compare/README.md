# 保龄球动作比对（UTD-MHAD 标准数据 vs 实时 Kinect）

把 `data/Skeleton` 里的 UTD-MHAD 标准保龄球骨架做成"标准模板"，再把实时采集的
Kinect 骨架映射到同一套关节、做同样的归一化，用 DTW 对齐后逐关节、逐角度比对，
输出相似度、偏差（cm）、最像哪一次标准示范，以及哪里做得不一样。

## 1. 为什么不能直接拿两组坐标相减

两套数据在四个维度上都不一致，必须先统一：

| 差异 | UTD-MHAD 标准数据 | 实时 Kinect | 处理方式 |
|---|---|---|---|
| 关节数 | 20 个 | 25 个（v2 SDK） | 映射到 20 关节语义（`compare/joints.py:67`） |
| 站位/相机距离 | 固定机位，约 3 m | 任意距离、任意朝向 | 每帧减去髋中心 + 按髋部朝向绕 Y 旋转 + 除以躯干长 |
| 时长/节奏 | 64–101 帧（30 fps） | 时长、节奏因人而异 | 先裁掉首尾静立段，再用 DTW 对齐 |
| 噪声 | 录制质量稳定 | 遮挡、关节跳变 | 丢全零帧、±2σ 正常区间、可疑帧标记 |

归一化后长度的单位是"躯干长"（肩中心到髋中心的距离），换算成厘米时乘回被比对
序列自己的躯干长，所以不同身高的人可以直接比较。

## 2. 流程

```
UTD .mat ──┐
           ├─ 统一成 (T,20,3) ─ 去平移/朝向/尺度 ─ 裁静立段 ─ 时间对齐(DTW) ─ 指标
实时 25 关节┘
```

* **模板**：32 条标准录制各自归一化到 100 帧后全部保留（`refs`），另算平均骨架与
  逐点标准差。比对时取"DTW 距离最近的那一条"作参照——比拿平均骨架当参照更稳，
  因为平均会把不同人的合理动作差异抹平（同类动作对平均模板的平均偏差约 10 cm，
  对最近参考只有 5–7 cm）。
* **对齐**：带 Sakoe-Chiba 约束的 DTW（`compare/dtw.py`），把模板按患者的节奏
  重采样，只比较"同一个动作阶段"的姿态。
* **指标**：整体/逐关节 RMSE（cm）、是否落在参考 ±2σ 内、关键角度 MAE、右腕轨迹
  相位曲线、节奏比、可疑帧比例。

## 3. 快速开始

> 所有脚本都会按自身位置切到项目根目录，所以 **PyCharm 里直接右键运行**、或从任意
> 目录用绝对路径运行都可以，不需要手动设置 working directory。命令行用 `-m` 时
> 在项目根目录执行即可。

```powershell
# 1) 用 32 条标准录制建模板 -> compare/templates/bowling_utd_a12.npz
python -m scripts.build_bowling_template

# 2) 留一验证 + 示例报告/对比图（约 40 秒）
python -m scripts.compare_bowling_demo

# 3) 拿一段实时录制比对（.npy / .jsonl / .txt）
python -m scripts.compare_live_record --input recordings/rep1.npy --fps 30
```

代码里直接用：

```python
from compare import analyze_recording, plot_comparison, load_template
from compare.template import DEFAULT_TEMPLATE

result, canon, info = analyze_recording("recordings/rep1.npy", fps=30)
print(result["similarity"], result["verdict"])          # 82.5 / 基本一致
print(result["rmse"]["worst_joints"])                   # 哪些关节偏差最大
plot_comparison(canon, load_template(DEFAULT_TEMPLATE), result, "out/compare.png")
```

## 4. 接进现有实时链路

`core/kinect_data_parser.Kinect` 已经在 `record_flag` 打开时把每帧存进
`frames_record`（25 个关节，单位米），`endRecord()` 返回整段动作：

```python
from compare import analyze_kinect_frames

kinect.startRecord()
# ... 患者做一次保龄球动作 ...
frames = kinect.endRecord()
result, canon, info = analyze_kinect_frames(frames, fps=30)
```

边做边看（进度 + 当前偏差），在 `util/dispatcher.py` 的 `'kinect'` 分支里加：

```python
from compare.realtime import RealtimeComparator

comparator = RealtimeComparator()      # 服务启动时建一次

# dispatch() 内，'kinect' 分支：
feedback = comparator.push(kinect.latest_joint_frame, is_kinect=True)
if feedback:
    self.client_socket.sendData('Progress', feedback)
    # {"progress": 0.61, "deviation_cm": 9.8, "stage": "摆臂/出手", ...}

# 一段动作结束后：
report = comparator.finish()
comparator.reset()
```

单帧 `push` 约 3 ms，`finish` 约 190 ms（32 条参考、约 100 帧），30 fps 下留有余量。

## 5. 结果怎么读

`compare/out/loo_report.json` 是留一验证的原始数据，校准结果：

| 指标 | 同类动作（32 条留一） |
|---|---|
| 相似度 | 均值 82.8，中位 82.0，范围 75.4–89.3，标准差 3.1 |
| 整体偏差 | 3.5–13.5 cm，多数 5–7 cm |
| 落在参考 ±2σ 内 | 约 96% |

负样本（把同一条动作故意改坏）验证判别力：

| 改动 | 相似度 |
|---|---|
| 原样 | 97（模板里含自身，仅作上限参考） |
| 左右镜像（换成左手） | 28 |
| 摆臂幅度减半 | 44 |
| 时间反转（倒着做） | 66 |
| 下肢完全不动 | 75 |

判定阈值：≥85 动作标准，70–85 基本一致，55–70 偏差明显，<55 差异大。

常用字段：

* `similarity` / `verdict`：综合分与结论；
* `match.reference`：最接近的那条标准示范（可直接给患者回放对比）；
* `rmse.worst_joints`：偏差最大的关节，按 cm 排序，指向上臂/持球手/踝膝；
* `angles.mae_deg`：肘、肩、膝、躯干角度平均差，可与 RULA 的姿势评分对应；
* `phases.right_wrist`：持球手轨迹的最低点（引臂）、最高点（随挥）及其时机；
* `tempo.speed_ratio`：整体节奏相对标准是快了还是慢了；
* `reliability.suspicious_frame_ratio`：误差突增的帧占比，过高说明遮挡或丢帧，
  此时分数不宜直接采信。

## 6. 注意事项

* **动作编号**：模板默认取 `a12_*.mat`（本目录 32 条保龄球录制）。若换用官方编号
  的其他片段，改 `--pattern` 即可，例如 `--pattern "a11_*.mat"`。
* **手别**：标准数据都是右手持球。左手患者需先把关节左右对调（或单独用左手数据
  建模板），否则会像"左右镜像"那样得低分——这是设计使然。
* **坐标系**：两套数据都按 +Y 向上、米制处理；朝向由髋部连线估计，所以患者不必
  正对相机，但动作开始时要站定约 0.3 s 让朝向估计稳定。
* **关节映射**：UTD 的 `head / shoulder_center / spine / hip_center` 分别对应 Kinect
  的 `head / spine_shoulder / spine_mid / spine_base`；UTD 的 `*_hand` 用 Kinect 的
  `hand_tip`，不用贴着腕的 `hand`。
* **数据精度**：UTD-MHAD 是 Kinect v1、固定机位；实时是 Kinect v2，深度噪声和关节
  抖动不同。若分数整体偏低，先看 `reliability`，再考虑对实时序列做 3–5 帧滑动平均。
* **不要用平均骨架当唯一参照**：`mean` 只用于显示 ±2σ 区间和逐帧跟踪；打分用
  `refs` 里的最近样本。

## 7. 开关：从连续数据流里切出一次动作

实时骨架是持续不断送进来的，而比对需要"一次完整动作"，所以必须有一个边界。
`compare/session.py` 的 `ComparisonSession` 提供三件事：手动开始/结束、动作结束
自动收尾、状态查询。

`util/dispatcher.py` 已经接好了三条指令（客户端向 14850 端口发送同样的 JSON）：

| `Class` | 作用 |
|---|---|
| `CompareStart` | 从下一帧开始录入一次动作，清空旧缓存 |
| `CompareStop` | 立即结束录入，异步比对并输出报告 |
| `CompareStatus` | 查询当前状态（idle / recording / analyzing、已录帧数、是否检测到运动） |

自动收尾规则（任意一条满足即结束）：

* 检测到运动后，连续 `still_seconds`（默认 1.2 s）没有明显位移 → 视为做完动作；
* 总时长超过 `max_seconds`（默认 10 s）→ 兜底；
* 少于 `min_frames`（默认 30 帧）不允许结束，避免误触。

判定"在动"的标准：相邻两帧任一关节位移 > `MOTION_THRESHOLD_M`（0.012 m），
静止抖动通常只有 1–3 mm，不会误触发。

不用 Kinect 也能验证整条开关链路：

```powershell
python -m scripts.test_compare_switch
```

它把一条标准录制按真实 socket 协议（base64 的 25×12 坐标字节 + 25×16 四元数）
逐帧喂给 `Dispatcher`，先验证"开关没开时帧只是流过"，再测自动收尾和手动结束。

结果输出：控制台打印中文报告，同时写入 `compare/out/session_<时间>.json`。
注意 `net/socket.py` 的 `Socket.sendData` 目前只在 `active_client_conn` 存在时发送，
而 14849 端口的 accept 循环还没有实现，所以 `CompareResult` 的 socket 回传暂时是
空操作——报告以控制台和 JSON 文件为准。

## 8. 与 VR 配合

VR（Unity）需要的是"什么时候开始、做到哪一步、哪里不对、最后多少分"，而不是
一堆关节坐标。所以分工是：

* **采集端**继续走 14850 socket，逐帧发 `kinect`，用 `CompareStart`/`CompareStop`
  划出比对区间；
* **VR** 走 14851 HTTP，按需轮询比对状态和结果；
* **幽灵示范**只在场景加载时下载一次模板，之后 VR 本地按 `progress` 插值渲染，
  不需要每帧传坐标。

### 接口

| 方法 | 路径 | 频率 | 用途 |
|---|---|---|---|
| GET | `/compare/template` | 场景加载 1 次 | 100 帧 × 25 关节的标准动作骨架 |
| POST | `/compare/start` | 每次动作 1 次 | 开始录制（等价于 socket 的 `CompareStart`） |
| GET | `/compare/state` | 0.2–0.5 s 轮询 | `progress` / `stage` / `deviation_cm` / `scale_m` |
| POST | `/compare/stop` | 可选 | 提前结束（否则动作做完自动收尾） |
| GET | `/compare/result` | 结束后 1 次 | 相似度、结论、最差关节、关键角度、节奏 |

`/compare/state` 录制中的返回示例：

```json
{"state": "recording", "frames": 62, "progress": 0.727, "stage": "随挥",
 "deviation_cm": 7.2, "mean_deviation_cm": 6.1, "scale_m": 0.398}
```

`/compare/result` 返回的是精简过的报告（完整版仍在 `compare/out/session_*.json`）：

```json
{"similarity": 82.5, "verdict": "基本一致", "reference": "a12_s3_t3_skeleton.mat",
 "rmse_cm": 6.6, "inside_band": 0.96,
 "worst_joints": [{"joint": "right_foot", "name": "右脚", "error_cm": 15.2}],
 "key_angles": [{"angle": "right_elbow", "name": "右肘", "mae_deg": 9.6}],
 "tempo": {"speed_ratio": 0.97}, "reliability": {"suspicious_frame_ratio": 0.0}}
```

### 幽灵示范怎么渲染

`/compare/template` 的 `poses` 是 **髋中心为原点、躯干长为单位** 的 25 关节坐标：

* 原点：`poses[t][0]` 是 spine_base（髋），始终为 `[0,0,0]`；
* 单位：`1.0 = 一个躯干长`，乘 `/compare/state` 里的 `scale_m`（米）还原成真实尺寸；
* 轴向：`x = 人物左侧, y = 上, z = 前`（`axes` 字段里也带着）。

Unity 渲染时挂到患者髋关节下、按 `scale_m` 缩放、按患者当前帧的 `progress` 插值取帧：

```csharp
int i = Mathf.RoundToInt(progress * (poses.Length - 1));
ghostRoot.position = avatar.GetJointPosition(0);      // spine_base
ghostRoot.localScale = Vector3.one * scale_m;
// Unity 是左手系：x 取反即可，y/z 不变
joint[j].localPosition = new Vector3(-poses[i][j].x, poses[i][j].y, poses[i][j].z);
```

`progress` 每 10 帧回调一次（约 3 Hz），VR 侧做插值即可得到顺滑的示范动作；
如果想让幽灵更早出现，把 `ComparisonSession(progress_every=5)` 调小。

### 场景流程建议

```
进入保龄球场景
  → GET /compare/template（缓存到本地）
  → 倒计时 3 秒
  → POST /compare/start
  → 患者做动作（VR 用 progress 驱动幽灵 + 高亮偏差最大的关节）
  → 自动收尾（站定 1.2 s）或 POST /compare/stop
  → 轮询 /compare/state 直到 state == "idle"
  → GET /compare/result → 结果面板 / 评级 / 下一关
```

### 时序与性能

* 逐帧 `on_frame` 平均 1.7 ms（含进度跟踪），30 fps 下约占 5% CPU；
* 最终比对在后台线程完成，约 200 ms，不阻塞收帧；
* `state` 轮询是纯读内存，开销可以忽略。

### 验证

```powershell
python -m scripts.test_vr_bridge
```

它会用 Flask 的 test_client 扮演 VR，完整跑一遍：下载模板 → 开始 → 逐帧送骨架 →
轮询进度 → 自动收尾 → 取结果，并确认 socket 通道也同步收到了 `CompareResult`。

## 9. 只用 Kinect 的现场演示

不接 VR、不启 socket 服务，直接读 Kinect v2，做完一次动作立刻出分、出图：

```powershell
python -m scripts.kinect_demo              # 真机
python -m scripts.kinect_demo --simulate   # 没有硬件时回放标准数据
```

**硬件要求**：Kinect v2 + Kinect for Windows SDK 2.0 + USB 3.0。如果报
`打开数据源失败：kinect20`，是 SDK 的运行时 DLL 没装好（不是 Python 包的问题）。

**现场流程**：`3-2-1` 倒计时 → 患者做一次动作 → 站定约 1.2 秒自动结束 →
控制台打印报告、`compare/out/kinect_<时间>.png` 自动弹出。回车可继续下一位。

**站位**：人距相机 2.5–3.5 米、全身入镜、右手持球、身后留 2 米空间（这一条主要
影响的是 Kinect 本身，而不是比对算法）。

参数：

| 参数 | 作用 |
|---|---|
| `--simulate` | 回放 `data/Skeleton` 里的录制，等效于"假装有人在打" |
| `--case a12_s5_t1` | 指定回放哪条录制 |
| `--fast` | 回放时不按 30fps 等待，快速跑完流程 |
| `--no-open` | 跑完不自动打开对比图 |
| `--out` | 输出目录，默认 `compare/out` |

回放模式会自动用"排除被回放录制"的模板，避免自己比自己拿到接近满分；实测同一条
录制大约 **82 分**，和真人做出来的分数同量级，演示时不会显得假。

## 10. 扩展

* 换动作：`build_bowling_template(pattern="a11_*.mat", out_path="...")`，其余流程不变。
* 加指标：相位分割（助走/引臂/出手/随挥）、左右对称性、能量/平滑度，都可在
  `compare/evaluate.py` 里按同一份 `canon` 增加。
* 与 RULA 融合：`compare/angles.py` 输出的角度与 `core/scorer.py` 的 RULA 输入口径
  一致，可把"动作相似度"和" ergonomic 风险分"并列展示。
