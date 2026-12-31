---
name: ae-pr-auto-production
description: >-
  本机 Windows Adobe After Effects 2025 (zh_CN) MCP、Premiere Pro 2025 (zh_CN) MCP 与 FFmpeg 电影级后期全自动制片、商业宣传片多模板精装包装、动漫 MAD/AMV 剧情向高燃剪辑与出片质检规范。
  涵盖中文版 MCP 语言无关 matchName、精确预设与中文效果索引、15.2 GB 内存防炸与 aerender.exe 稳态直出、窗外自动唤起+窗内亮屏+侧栏透视三位一体施工直播视角、
  Mixkit 14 套免费商用 AE 模板改造与去 AI 味红线（禁人脸伪 HUD/禁 AI 水印/三格分屏/宽银幕呼吸遮幅）、MAD/AMV 五幕因果叙事闭环、98 层电影级 MV 透明包装体系、ARRI/BBC 零色偏调色、ASS 字幕双出母带、B站投稿打包及一键成片质检脚本。
  凡涉及驱动本地 AE/PR MCP 建工程/套商业模板/做动效/做 MAD 或 AMV/剪辑导出，或用 FFmpeg 批产封装成片、调色烧录字幕与终审质检时，必须激活本技能。
---

# 本机 AE 2025 / PR 2025 MCP 与 FFmpeg 工业级后期自动化手册

本技能统一沉淀了本机 Windows 环境的全部后期实测参数与避坑红线，让任意题材（商业宣传片、科幻炫技、科普纪录片、AIGC 动画/漫剧）的后期施工一次跑通、零反复试错、绝不撑爆内存。

---

## 一、 双轨后期路由选型（开工先定管线）

| 任务特征 | 推荐后期管线 | 核心原因 |
| :--- | :--- | :--- |
| **需要动态图形、3D 摄像机、镂空穿屏、多格分屏包装、转场特效或用户手动微调工程** | **路线 A · `AE 2025 MCP` + `PR 2025 MCP` 联动** | 实时在 AE/PR 界面可见，保留完整 `.aep` / `.prproj` 可编辑工程，支持复杂关键帧、表达式与 ProRes 4444 Alpha 叠加 |
| **AIGC 动画 / 科普纪录片多镜已出齐，需极速批量拼接、电影感调色、高光柔辉、标题卡叠加与烧录字幕** | **路线 B · `FFmpeg (h264_nvenc p7 hq)` 单次滤镜双出管线** | 10 秒级极速渲染、零内存爆仓风险，**单次滤镜分流同时输出「无字幕母带」+「烧录字幕终版」** |

---

## 二、 全程可视“施工直播视角”铁律（三位一体，默认强制开启）

只要任务进入本地 `AE 2025` / `PR 2025` 自动化施工（除非用户明确要求“纯后台静默跑”），必须落实**“窗外自动现身 + 窗内亮屏切活 + 侧栏思维透视”**三步联动，确保用户无需手动翻任务栏或找面板就能全程看见制作过程：

1. **窗外自动唤起（开工必跑，打破最小化/被遮挡）**：
   - 刚切入 AE 或 PR 正式建工程/搭合成前，以及大阶段完工展示时，先执行本技能内置窗口唤起脚本 [scripts/show_live_window.ps1](./scripts/show_live_window.ps1)，自动取消最小化并将软件主窗口瞬间提层到桌面可见（不锁死置顶，不影响用户切回其他窗口）：
     ```powershell
     powershell -NoProfile -ExecutionPolicy Bypass -File C:\Users\Amazon\.gemini\config\skills\ae-pr-auto-production\scripts\show_live_window.ps1 -App AE
     ```
   - 驱动 PR 时改为 `-App PR`；AE+PR 联动时用 `-App Both`。如用户要求并排看画面，可追加 `-Mode split-right`（自动贴靠屏幕右半边）或 `-Mode pin`（临时置顶，结束后 `-Mode unpin`）。
   - **节制防抢焦**：仅在**刚进软件开工、切新工程/新主合成、阶段完工**等关键节点执行一次，严禁每跑一个小工具就反复弹窗抢焦点。
2. **窗内实时切活画面（防停在旧序列或 0s 黑场，纯原生软件内呈现，不启外部悬浮窗）**：
   - **AE**：每次新建合成或完成一轮 `batch.run` 图层/特效搭建，在同批调用末尾顺手追加 `timeline.set_active_comp` + `timeline.set_time`（拨到有实质画面的中段/高光帧，避开 `0.0s` 黑场）。
   - **PR（每一次工作必显「节目」监视器工作序列，严防出现 `节目: (无序列)` 或停在旧序列）**：PR 2025 不仅默认保留旧项目标签，更存在一个底层大坑——仅赋值 `app.project.activeSequence = seq`（甚至单独 `openSequence`）仍可能让 UI 的「节目」与「时间线」面板停在 **`(无序列)`**，必须联合调用 **`openSequence(seqID)` + `qeSeq.makeCurrent()`** 才能真正让「节目」监视器显示正在工作的序列！
     - 本地 `premiere-pro-mcp`（`script-builder.js` 中 `__ensureSequenceVisibleInMonitor`）已打入永久补丁：`set_active_sequence`、`open_project`、`import_fcp_xml`、`create_sequence`、`set_playhead_position`、`add_to_timeline`、`add_to_timeline_batch`、`overwrite_clip` 会自动把目标序列拉进时间线并绑定到「节目」监视器。
     - **开工、导入 XML、切换序列或每完成一个剪辑阶段后，仍须严格执行四步切活锁**（纯 PR 原生界面呈现，严禁自建外部悬浮窗）：
       1. **核验并切活新工程**：新项目一律独立建工程（`create_project` 或 `import_fcp_xml({ mode: "new_project" })`），紧接着调 `get_project_info` 确认当前活跃路径等于新 `.prproj`；若仍指向旧工程，立即补调 `open_project({ path: "<新.prproj>" })` 强行切过去；
       2. **强制切活并显示到「节目」监视器**：调 `list_sequences` 取出工作序列 `id` ➔ 显式调用 `set_active_sequence({ sequence_id })`（自动触发 `openSequence + qeSeq.makeCurrent()` 接管时间轴与「节目」监视器）➔ 如当前 MCP 会话未返回 `monitorVisible: true`（例如重装包或未重启 MCP），补跑一次 [scripts/focus_pr_sequence.mjs](./scripts/focus_pr_sequence.mjs)：
          ```powershell
          D:\codex\node\node.exe C:\Users\Amazon\.gemini\config\skills\ae-pr-auto-production\scripts\focus_pr_sequence.mjs --show
          ```
       3. **刷新「节目」监视器亮画**：首批片段铺轨或导入 XML 后，立即调用 `set_playhead_position({ time_seconds })` 移到有实质画面的中段/高光帧（避开 `0.0s` 黑场），强制「节目」监视器刷出新项目画面；
       4. **PR 主窗提至最前**：执行 `show_live_window.ps1 -App PR` 将 PR 原生主窗口调到桌面最上方可见。
3. **侧边栏实时工作台透视（多步/长渲染主动递入口）**：
   - 进入多步骤自动化制片、Python/FFmpeg 长时间预处理或跨软件施工时，在首轮进度播报里附带一次思维透视镜胶囊 `[打开思维透视镜](sidecar://mind-radar/monitor/)`（若用户查询其他后台对话，附加 `?target=<conversation-id>`），让用户在 Antigravity 侧边栏也能实时看见思维链、工具执行轨迹与当前步骤进度（同一次施工只给一次，不重复刷屏）。

---

## 三、 After Effects 2025 (`zh_CN`) MCP 施工铁律

1. **首轮探活、唤窗与工程隔离**：先调 `ae_context` 读取活实例与工程状态，并执行 `show_live_window.ps1 -App AE` 让 AE 窗口现身；新建独立 `.aep` 工程，**绝不覆盖用户正在打开的旧工程**。
2. **零查表直接动工 + 禁偏航雕花（防拖慢红线）**：
   - 高频 `ae_do` 操作名、参数字段与本机中文字体均已固化在 [references/mcp-zh-cn-cheatsheet.md](./references/mcp-zh-cn-cheatsheet.md)，**开工严禁对常见分类批量狂调 `ae_catalog` 或 `font.list` 查字典**（仅对未收录的生僻操作按需查一次）。
   - 用户要求进 AE/PR 处理时，**必须首轮直接建合成、导素材、在软件里出可见画面**；若确实需要 Python/FFmpeg 辅助预处理（如提坐标/预处理底片），最多 1 轮自动产出后立即进 AE，**严禁在 Python 里 V1 ➔ V2 ➔ V3 串行渲染雕花把 AE 晾在一边**。
   - 多帧抽检预览优先用 `ae_render_frame({ compNameOrId, times: [...], outPath, contactSheet: {} })` 单次出接触表，禁止循环单帧渲染读图。
3. **批处理降额度 + 施工直播视角**：
   - 将一组图层创建、关键帧、特效、属性设置全部合并进单次 `ae_do({ operation: 'batch.run', ... })`，禁止几十次零散单步调用；
   - 每次新建合成或完成阶段搭建，在 `batch.run` 末尾顺手追加 `timeline.set_active_comp` + `timeline.set_time`（拨到有实质画面的中段/高光帧，避开 `0.0s` 黑场）。
4. **语言无关 `matchName` 与防过曝红线**：本机为中文版 AE，查询/添加特效与属性必须用 `matchName`（高燃动效矩阵含 `ADBE Tile`、`ADBE Optics Compensation`、`CC Radial Fast Blur`、`ADBE Exposure2`、`ADBE Motion Blur`、`ADBE Channel Blur`、`ADBE Glo2`、`ADBE Drop Shadow` 等，完整子属性索引见速查表）；特效 K 帧路径用 `["ADBE Effect Parade", "<特效名>", "<子属性matchName>"]`；`layer.create_solid` 宽高须为整数；高潮严禁叠高不透明度白屏与过强曝光（`Exposure ≤ +0.90`、`Glow ≤ 1.20`），渲染前必用 `ae_render_frame({ analyze: true })` 抽检核心爆点确认 `meanRgb < 0.90` 零死白、零黑边；`meanRgb` 只防死白，**不能代替光敏安全检查**——高潮段大面积亮度突变 / 饱和红色闪烁须控制在 **每秒 ≤ 3 次**。
5. **精确中文渲染预设与防超时**：
   - 渲染设置模板：`"最佳设置"`
   - 实底成片模块：`"H.264 - 匹配渲染设置 - 40 Mbps"`
   - 透明通道叠加素材：`"具有 Alpha 的高品质"`（ProRes 4444 + Alpha，长于 60s 拆 ~54s 半段渲染）
   - 含 `render.start` 的 `ae_do` 顶层显式传 **`timeoutMs: 240000`** 避开默认 60s 超时；抽帧预览参数名必须是 **`outPath`**（不是 `outputPath`）。
6. **15.2 GB 主机内存防炸与 `aerender.exe` 稳态直出红线（必须严格执行）**：
   - 单次批量渲染 **绝不超过 3 个合成**；`project.new` 须单独调用不可塞入 `batch.run`；遇 `[DIALOG_OPEN]` 卡死先调 `instance.dismiss_dialog { id }` 清理；
   - 每批渲染前/结束后执行 `ae_do({ operation: 'project.purge', args: { target: 'all' } })` 释放全部 RAM 缓存；
   - **长合成 / 多模板（30+ 层）首选命令行 `aerender.exe` 稳态直出**（若 GUI `render.start` 秒返空文件或内存逼近红线时立即切换）：先 `ae_save_project` + `project.purge`，再运行 `aerender.exe -project "<.aep>" -comp "<主合成>" -RStemplate "最佳设置" -OMtemplate "H.264 - 匹配渲染设置 - 40 Mbps" -output "<.mp4>" -mem_usage 30 45 -v ERRORS_AND_PROGRESS`。
7. **平面跟踪、运动惯性与抠像工艺红线（源自影视飓风实战规范）**：
   - **惯性曲线**：除刻意定格/闪切外，关键帧禁用纯线性匀速，优先用速度图 `80%–85% Expo Out`（冲击弹窗）或 `S-Curve`（平滑推拉）+ **180° 运动模糊**；
   - **实景平面跟踪**：先封装高分辨率预合成并留足时长余量，务必勾选 **`连续栅格化（Collapse Transformations）`** 杜绝斜视角锯齿；小屏幕/小目标采用 `Mocha AE` 跟踪清晰平面 + `Null` **偏移悬浮至物体外侧**，跟踪区间严格止于物体**离画帧**；特效加在内部文字层而非外层追踪平面；
   - **去底口诀**：去黑底（光斑/粒子/火焰）用 **`滤色 / 线性减淡`**，去白底（水墨/纸纹/白底 Logo）用 **`正片叠底 / 线性加深`**；绿幕抠像先加钢笔**垃圾蒙版**裁除穿帮灯架再走 `Keylight + 高级溢出抑制器`。

---

## 四、 Premiere Pro 2025 (`zh_CN`) MCP 施工铁律

1. **探活、唤窗与预设路径（免重复扫描）**：
   - 开工先跑 `verify_premiere_connection`，并执行 `show_live_window.ps1 -App PR` 将 PR 窗口调至前台可见；
   - 1080p30 序列预设（同目录另有 `DSLR 1080p24.sqpreset` 供 AIGC 为主项目、`DSLR 1080p25.sqpreset` 供广电交付）：`D:\Adobe\pr\Adobe Premiere Pro 2025\Settings\SequencePresets\Legacy\Digital SLR\1080p\DSLR 1080p30.sqpreset`
   - H.264 高码率导出预设：`D:\Adobe\pr\Adobe Premiere Pro 2025\MediaIO\systempresets\4E49434B_48323634\00 - Match Source - High bitrate.epr`
2. **批量铺轨与防挤推铁律 + 真余量丝滑转场（核心避坑）**：
   - **防挤推与「节目」监视器常亮工作序列**：`add_to_timeline_batch` 属于插入编辑，**仅用于空 `V1` 主轨**（时间戳精确到 `frame / fps` 防帧边界拒收）；**所有 `V2`/`V3` 透明叠层与 `A1`/`A2` 音轨必须串行调 `overwrite_clip`（单次 1 条）**，严禁对非空序列再跑 `add_to_timeline_batch` 导致 `V1` 被切碎挤推；铺轨/剪辑阶段开工及完成后，必确保「节目」监视器与时间线正在显示当前工作序列（绝非 `节目: (无序列)`）——调 `set_active_sequence`（已内嵌 `openSequence + qeSeq.makeCurrent()`）➔ `set_playhead_position`（停在高光有画帧）➔ `show_live_window.ps1 -App PR`（必要时补跑 `scripts/focus_pr_sequence.mjs --show`）。
   - **真动态余量（Handles）丝滑转场**：本机 PATH 无 `ffprobe`（`trim_clip`/`set_clip_duration` 会被拒收），对 0 余量片段直接加转场易定帧闪烁。标准解法：先用 FFmpeg 混合精准定位（`-ss max(0,t-5) -i src -ss post` 消除 GOP 1–4s 漂移）给每个镜头前后各多切 **`±15 帧（0.50s）`** 真实余量，输出 FCP 7 XML（`in=15, out=15+vis`）——**全新项目必须用 `import_fcp_xml({ mode: "new_project", path, project_path })` 独立建工程并按上方四步切活锁切到新项目新序列**（仅在**同项目内追加新版本序列**时才用 `mode: "into_open_project"`），再隔一选一调 **`add_transition_to_clip({ transition_name: "胶片溶解", position: "both" })`**（1 次覆盖双侧切点，零定帧光化学融合）。
   - **Alpha 叠加与画面纯净红线**：中文版 PR 调 `set_blend_mode` / `opacity` 易引发 `HOST_RECOVERY_REQUIRED`，透明叠层一律预渲染为 **ProRes 4444 + Alpha（`yuva444p10le`）** 并先抽查中心像素 `alpha == 0`；**严禁用低清数学糊脸光团冒充胶片烧灼转场，严禁把横贯光条或灰白大颗粒叠在人物面部特写上**。
3. **中文版精确效果、调色与参数避坑**：
   - 调色：**禁止调用 `color_correct`**（中文版 PR 无英文 `"Lumetri Color"` 会拒收）；正确姿势是用 `batch_apply_effect({ effect_name: "Lumetri 颜色", target: "track", track_type: "video", track_index: 0 })` 一键挂全轨作为**统一风格层**，再并行调 `set_effect_property`（已实测索引：`14` 色温、`15` 色彩、`16` 饱和度、`19` 曝光、`20` 对比度、`41` 锐化、`42` 自然饱和度）。**注意**：整轨同参只能统一风格，消除不了镜头间的曝光 / 白平衡差异——跨源素材须先对问题片段单独 `apply_effect("Lumetri 颜色")` 逐镜校正，再上整轨风格。
   - **多工程 QE DOM 串行防串工程红线**：当 PR 同时保留多个旧工程标签时，**严禁把 `add_marker` 等 QE DOM 写操作与 `save_project` 并行发包**（并发易触发活跃项目焦点跳回相邻旧工程）；必须**串行单发**，并在 `save_project` 返回中强验 `name`/`path` 等于当前新 `.prproj`（偏航立即 `open_project` 切回）。
   - **PR 打开态 WAV 文件锁与 2 秒无损换音**：PR 打开工程时会锁定时间轴 `.wav`，音频返修严禁原地覆盖（报 `EACCES/4294967283`），应导出新文件（如 `*_v2.wav`），对已调色终版 MP4 用 `-c:v copy -map 0:v:0 -map 1:a:0` 2 秒无损换音重封，再用 `import_media` + `overwrite_clip({ audio_track_index: 0 })` 同步 PR 音轨。
   - 精确参数名与工程隔离：`import_fcp_xml({ mode: "new_project", path, project_path })` 独立建工程不碰旧工程；`set_active_sequence` / `list_sequence_tracks` / `get_sequence_structure` 参数名为 `sequence_id`，`set_playhead_position` 参数名为 `time_seconds`。
   - 透明与音量：`"不透明度"`（index `0`）；`"音量"` ➔ `"级别"`（index `1`，**线性值换算 `0 dB = 0.177828`**）
   - 已验证内置转场：`"胶片溶解"`（剧情幕间转场首选，柔滑不刺眼）、`"白场过渡"`、`"急摇"`、`"VR 漏光"`、`"VR 光线"`、`"VR 色度泄漏"`、`"VR 默比乌斯缩放"`、`"VR 随机块"`。
4. **工业级目录、帧率变速、音频收尾与多平台交付规范**：
   - **标准 9 级目录**：新建工程统一按 `01_工程文件 / 02_素材 / 03_音乐 / 04_音效 / 05_特效 / 06_字幕 / 07_导出 / 08_封面 / 09_归档` 建树，杜绝 `Media Offline`；成片命名 `YYYY_MM-DD_项目名_分辨率_版本_平台.mp4`；审片期先出 `1080p` 小样定剪，过审再导 `4K` 母带。
   - **无损慢放与光流法红线**：`无损播放速度 = 序列fps ÷ 拍摄fps`（`60→30` 稳 `0.5x`，`60→24` 稳 `0.4x`）；**严禁全片开 AI 智能补帧/光流法伪造高帧率**（易出扭曲、拖影与边缘撕裂），仅限单段慢镜局部补救；曲线变速采用「陡升 ➔ `4x–8x` 高速平台 ➔ 陡降踩高光」平顶山峰模型。
   - **BGM 截断、无缝转场与交响微变速红线**：
  - 严禁把原曲极轻引子（如 `-40 dB` 单乐器）强拉 `+20 dB` 以上（会放大尖刺与底噪），开篇优先取原曲醇厚弦乐段；
  - 严禁在 `-40 dB` 静音谷底叠加硬瞬态高频电火花（听感像静电破音）；幕间起势优先用 **`1.5–1.6s` 等功率余弦交叉淡化**直接滑入原曲自带的合唱/管弦渐强乐句，零断层直撞重拍；
  - 交响/合唱微变速卡终章重拍**严禁用 `atempo`**（WSOLA 算法易产生相位抖动发虚），必须改用本机内置的 **`librubberband`**（`rubberband=tempo=<r>:transients=crisp:detector=compound:phase=laminar:pitchq=consistency`）；
  - 音乐中途急停采用**尾段嵌套 + 2–3s 静音余量 + `工作室混响（Studio Reverb）`** 错轨收尾，或用 `PR` `重新混合工具（Remix Tool）` 重编时长。
   - **三示波器调色顺序**：严守 **技术还原（Log→Rec.709）➔ 一级校准（亮度波形 `0–100` + RGB 分量白平衡 + 矢量肤色线）➔ 三向色轮（阴影/中间调/高光）+ RGB/HSL 曲线风格化**（PR Lumetri 无“Log 色轮”，那是 DaVinci 专有）；先逐镜校正，再用顶层调整图层统一 look，叠 `2.5%` 微颗粒可减轻 8-bit 断层并统一质感（颗粒修复不了锐度与色差）。
   - **平台交付基准**（`H.264 MP4 / Rec.709 SDR / 48kHz`；帧率跟随时间线：实拍为主 `25/30fps`，AIGC 为主（H3 固定 24fps）用 `24fps`，电视台/大屏广电播出用 `25fps` 且响度改 `-24 LKFS`）：抖音/快手 `1080p 9:16`｜小红书 `1080p 9:16 或 3:4`｜微信视频号 `1080p/4K 9:16 或 16:9`｜B站 `1080p/4K 高码率 16:9`。

---

## 五、 FFmpeg NVENC 电影级单次双出管线（纪录片/动画封装王牌）

需要极速无损成片封装时，直接基于 `D:\CosyVoice\.cache\bin\ffmpeg.exe` 走以下已验证标准（完整滤镜见 [references/mcp-zh-cn-cheatsheet.md](./references/mcp-zh-cn-cheatsheet.md)）：
- **编码参数**：`-c:v h264_nvenc -preset p7 -tune hq -rc vbr -cq 15 -b:v 0 -maxrate 30M -bufsize 60M -spatial-aq 1 -temporal-aq 1 -pix_fmt yuv420p -movflags +faststart`，音频 `-c:a aac -b:a 256k -ar 48000 -ac 2`。
- **ARRI/BBC 零色偏电影调色 + 高光柔辉**：`curves` + 轻冷暗暖亮 `colorbalance` + 1/2 分辨率提取高光高斯模糊 `blend=all_mode=screen:all_opacity=0.14` + `vignette=angle=PI/6.5` + 35mm 微粒 `noise=c0s=2.6:c0f=t+u`。
- **单行无标点大字 ASS 字幕规范（防双行遮脸/土味）**：
  - 竖屏 `1080×1920` 推荐 `Microsoft YaHei` `Fontsize=54`、`MarginV=635`（黄金阅读区，避开抖音/视频号底部按钮）；
  - **每屏严格 ≤ 13 个汉字、去掉句末标点用空格断气口**、加 `{\fad(75,75)}` 柔和淡入淡出，确保 100% 单行不折行；
  - 用 `split=2` 一次编码并行产出 **`无字幕母带.mp4`** 与 **`烧录字幕终版.mp4`**！

---

## 六、 强制交付前独立体检（一键脚本）

无论从 PR、AE 还是 FFmpeg 导出，交付前**必须执行一次本技能质检脚本 [scripts/qc_export.ps1](./scripts/qc_export.ps1)**，独立校验分辨率、帧率、时长、响度（网络平台目标 `-14 LUFS ±1 LU / 峰值 ≤ -1.0 dB`；电视台/大屏广电交付改按 `-24 LKFS`（GY/T 282）人工复核，脚本 PASS 判定不适用），并生成 `< 350 KB` 接触表供低流量目视终审：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File C:\Users\Amazon\.gemini\config\skills\ae-pr-auto-production\scripts\qc_export.ps1 -Path "<成片绝对路径.mp4>" -Grid 3x3
```

---

## 七、 扩展参考

- 完整本机字体库、AE `matchName`（含高燃动效五件套与防过曝参数）、PR 中文版调色索引与 FFmpeg 模板：见 [references/mcp-zh-cn-cheatsheet.md](./references/mcp-zh-cn-cheatsheet.md)
- **商业宣传片多模板 AE 精装包装（Mixkit 14 套已验证真商业模板速查、去 AI 味反伪 HUD 红线、三格竖向分屏、2.39:1 宽银幕呼吸遮幅、中文改造避坑与 `aerender.exe` 稳态渲染）**：见 [references/commercial-template-packaging-playbook.md](./references/commercial-template-packaging-playbook.md)（凡做商业/科技/高校宣传片套模板包装必读！）
- **动漫 MAD / AMV 剧情向高燃制片、打击乐踩点、护眼动效矩阵、98 层电影级 MV 包装与 B 站投稿发布包全流程 SOP**：见 [references/mad-amv-production-playbook.md](./references/mad-amv-production-playbook.md)（凡接手 MAD / AMV / 音乐混剪 / 高燃踩点项目必读！）
