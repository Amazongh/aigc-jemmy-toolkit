# 商业宣传片多模板 AE 精装包装与去 AI 味实战手册

本手册沉淀了经过商业宣传片实战验收（V4 ➔ V5 迭代定稿）的 **真商业 AE 模板接入、反 AI 伪 HUD 美学红线、多模板中文改造、原生三格分屏/宽银幕包装及 `aerender.exe` 稳态渲染规范**，适用于科技/商业/高校/品牌旗舰宣传片全本地零云端后期精装。

---

## 一、 商业级“去 AI 味”包装四条铁律（高审美品控底线）

1. **人脸与真实纪录镜 100% 纯净**：严禁在人物面部特写、访谈/讲师口播或情感高潮镜头（如击掌、眼神特写）上叠加伪科技 HUD 圈线、`NODE 04` 节点编号、数据解释框或悬浮引线——所有说明字与数据框一上人脸立刻廉价出戏。
2. **默认零 `AI 辅助生成` 水印**：除非甲方或平台明确要求，严禁自带右上角 `AI 辅助生成` 角标；如需合规标注应仅放片尾致谢或按平台上传勾选。
3. **用“真设计师商业模板”替代手写几何线框**：现代大厂商业高级感来自**真实商业 AE 转场模板 + 现代排版开场/章节/动能大字模板 + 实拍镜头光学漏光/散景粒子 + 电影宽银幕画幅开合 + 多格分屏**，绝不用代码硬画发光青色圆环与扫描线。
4. **模板克制分流（绝不与人声/底字幕打架）**：
   - **大型全屏动能大字**：仅放在**无旁白纯音乐爬坡段 / 纯建筑空境 / 片头 0–2.5s 无字幕窗口**；
   - **极简章节角标**：统一压在**左上安全区**，与底部 ASS 单行字幕物理隔离，且在人物面部特写到来前 `≥ 0.8s` 干净退场；
   - **2.39:1 宽银幕收口黑边**：必须晚于**最后一句 ASS 字幕结束后**再合拢，严禁黑条切掉底部字幕。

---

## 二、 Mixkit 免登录免费商用 AE 模板与光学素材直连库

### 1. 直连 CDN 规律与选型防坑
- **AE 模板 ZIP 直链**：`https://assets.mixkit.co/video-templates/<ID>/mixkit-<ID>.zip`
- **预览缩略图直链**：`https://assets.mixkit.co/video-templates/<ID>/thumbnails/preview-0002.jpg`（可选 `0001`/`0003`）
- **实拍光效视频直链**：`https://assets.mixkit.co/videos/<ID>/<ID>-720.mp4`（注意：`-1080.mp4` 返回 `HTTP 403`，失焦光学漏光下载 `720p` 在 1080p 合成中放大至 `scale: [152, 152]` + `Screen` `28%–40%` 效果极佳且体积小）
- **下载前必筛两类雷区**：先批量拼缩略图接触表目视筛选，避开婚庆/巨型垃圾合集（如 `#594` 317 MB 婚庆包、`#625` 含 80+ 垃圾合成的旧包、`#609` 高饱和粉块）。

### 2. 已实战验证 14 套即战商业 AE 模板速查表

#### A. 八种不重样商业转场矩阵（严禁相邻切点重复同一种转场）
> **统一接入铁律**：全部为调整层型预合成，挂入主合成后**必须开启 `collapseTransformation: true`**；导入后必进模板合成内部关闭 `Guide` 图层与自带 `.wav` 音轨（音效交由真实录音室母带统一铺设）。

| Mixkit ID | `.aep` / 合成名 | 视觉特征 | 切点对齐（`startTime`） | 特殊调优 |
| :-: | :--- | :--- | :--- | :--- |
| **`#580`** | `Transition_Zoom.aep` / `Zoom` | 3D 扭转缩放模糊 | `cut - 0.46s` | 适配 Drop 1 / Drop 2 核爆主转场 |
| **`#578`** | `Transition_Shutter.aep` / `Shutter` | 竖向网格快门甩镜 | `cut - 0.48s` | 适配高速 FPV / 俯冲航拍切入 |
| **`#599`** | `Transition_Fade.aep` / `Transition_Fade` | 胶片柔光过渡 | `cut - 0.48s` | **必调**：将内部 `ADBE Glo2-0004` 峰值从 `3.0` 压至 **`0.85`** 防过曝洗白 |
| **`#579`** | `Transition_Slide.aep` / `Slide` | 干脆横向滑移甩镜 | `cut - 0.48s` | 适配快剪中段横向推进 |
| **`#600`** | `Transition_Smooth.aep` / `Transition_Smooth` | 竖向动态模糊推拉 | `cut - 0.48s` | 适配高楼俯冲 / 人物起势 |
| **`#601`** | `Transition_Wipe.aep` / `Transition_Wipe` | 建筑百叶窗分割擦除 | `cut - 0.48s` | 适配现代商业空间 / 城市玻璃幕墙 |
| **`#598`** | `Transition_Circular.aep` / `Transition_Circular` | 空间圆周旋转甩镜 | `cut - 0.48s` | 适配大纵深智能仓 / 宏大空境 |
| **`#597`** | `Transition_Bounce.aep` / `Transition_Bounce` | 干脆弹性冲击落镜 | `cut - 0.48s` | 适配桌面交互特写 / 鼓点重落 |

#### B. 六套商业开场 / 章节 / 动能排版 / 粒子 / 落版模板

| Mixkit ID | `.aep` 与核心合成 | 推荐用途与实测改造配方 |
| :-: | :--- | :--- |
| **`#545`** | `Title_01 (fast typography).aep`<br>主用 `unit_01` (`2.00s`) | **片头超大镂空视频大字**（`0.00–2.00s`）：`Photo/Video` 关占位层换成首镜实拍视频并可挂 `ADBE Exposure2 (+0.65)` 提亮字内建筑；`TEXT_01_comp` 的 `BG` 层挂 `ADBE Fill` 改为深曜石暗底 `[0.035, 0.045, 0.065, 1]` 避免刺眼白屏；`TEXT_01` 换 `NotoSansSC-Black` 4 字主标（`fontSize 380`），末尾 `1.45–1.98s` 微推放大 `100% ➔ 118%` 并淡出进正片。 |
| **`#636`** | `312-AE-Version.aep`<br>渲染 `LowerThird_08` (4K) | **极简方块扫出章节标（全片分幕王牌）**：需多幕不同文案时**多次 `project.import_file` 建独立副本**防串台；`Lower third 08` 内仅改 `MainText`（`NotoSansSC-Bold 148`）与 `Subtext`（`NotoSansSC-Medium 44`）；对 `MainText` 追加顶层 `ADBE Fill`（**`effectIndex: 2`**，覆盖自带带关键帧的青色特效）改纯象牙白 `[0.97, 0.98, 1, 1]`；主合成挂柔影 `ADBE Drop Shadow`、设 `scale: [42, 42]` + `position: [650, -195]` 精准落左上安全区（动画 `1.05s` 入画，设 `startTime = appear - 1.05s`）。 |
| **`#546`** | `Title_01 (kinetic typography).aep`<br>主用 `Title_01 (kinetic typography)` (`2.30s`) | **无旁白鼓点爬坡 3D 动能大字**：**必关 `Part_02` 内全部 `Typing text` 图层**（内含拉丁文 Lorem Ipsum！）；关闭 `Part_01`/`Part_02` 中全部 `BG White`/`BG_Black`/`BG Gradient` 改为透明叠加 + 底层轻黑纱 `44%`；`Text_01` 补 `ADBE Fill` 纯白；`Text_02` 三词保持原 `justification: "left"` 防偏移，主合成整层 `scale: [90, 90]` 保左右安全边距。 |
| **`#544`** | `Title_01 (bold typography).aep`<br>主用 `Part_01` (`1.67s`) | **高潮空境叠排商业大字**：关闭 `Part_01` 内 `BG_01` 与 `Exclusion_sc06` 改为透明叠在暗调航拍/夜景上；`Text_01` / `Text_02`（6 层）保持 `justification: "left"`，`Text_03` 主标居中，精准压在无旁白转折段。 |
| **`#568`** | `Explosive_Title.aep`<br>直用 `Explosive_Particles_01.mp4` (`24fps`) | **原生 24fps 金色电影散景粒子**：直接取其内置粒子素材以 `Screen` 轻混（`34%–42%` 不透明度渐入渐出）铺在 Drop 2 航拍与片尾落版，瞬间提升奢华电影氛围。 |
| **`#567` + `#626`** | `Cinematic_Titles.aep` + `490-AE-Version.aep` | **商业双拍片尾落版**：`#567` 镜头曲面汇聚主标（`NotoSansSC-Bold`），`#626` 关闭 `TEXT_02` 仅用 `TEXT_01` 单行写全副标，用单帧像素边界实测校准 `position`（如 `[638, 495]`、`scale [106, 106]`）确保主副标像素级同轴居中。 |

#### C. 已验证 3 条实拍镜头光学漏光叠加素材
- `OV_48011_warm_light_leaks.mp4`（暖金漏光，适配情感高潮 / 击掌 / 片尾）
- `OV_48013_blue_light_leaks.mp4`（冷蓝光学漏光，适配科技破局 / Drop 1）
- `OV_48494_sunlight_flare.mp4`（自然暖阳眩光，适配晨光转折 / Drop 2 航拍）

---

## 三、 原生高质感电影包装两件套（AE MCP 一键搭建）

### 1. 三格商业竖向分屏（Triptych Split-Screen）
适合在钢琴抒情段尾声、高潮 Drop 前把 3 位人物或 3 个关联场景同屏收束，瞬间拔高商业大片感：
- 新建 `1920×1080` 独立预合成（背景深黑 `[0.03, 0.035, 0.045]`），导入 3 条独立切片片段；
- 每层设 `scale: [104, 104]`，加图层本地中心矩形遮罩 `mask.add({ shape: "rect", center: [960, 540], size: [606, 1080] })`（3×630px + 两条 `12px` 建筑深黑竖缝）；
- X 坐标锁定 **`316 / 960 / 1604`**，Y 轴交错滑入（左 `1520➔540` `0.00–0.42s`、中 `-440➔540` `0.06–0.48s`、右 `1520➔540` `0.12–0.54s`），终点挂 **`inInfluence: 88, outInfluence: 15`** 惯性刹停，末尾直撞 `Transition_Zoom` 炸入航拍！

### 2. 2.39:1 电影宽银幕呼吸遮幅（零吃字幕规避）
- 顶层建上下两根 `1920×126` 纯黑固态层（`CinemaBar_Top` / `CinemaBar_Bot`）；
- **片头开合**：`0.00–1.75s` 保持 `y=63 / 1017`（2.39:1 电影宽幅）➔ `1.75–2.45s` 以 `85% Expo Out` 丝滑滑出画外（`y=-65 / 1145`），在首句旁白前完全展开 16:9 全屏；
- **片尾收口**：严格查清 ASS 字幕最后一句结束时间（如 `72.73s`），遮幅从 **`last_sub_end + 0.12s`** 开始合拢至 `y=52 / 1028`，与落版主副标完美共振且零遮字。

---

## 四、 第三方 AE 模板改造与 `aerender.exe` 稳态出片避坑

1. **改字前必扫全层防占位泄漏**：任何外部 `.aep` 导入后先对内部预合成调 `ae_comp_info`，彻底清掉隐藏的 `Guide`、`Comp_Size`、`Placeholder_Text`、`Typing text`（拉丁文）与自带 `.wav`。
2. **严禁盲改带关键帧文字的对齐方式**：设计师原设为左对齐（`left`）且带位置关键帧的文字层，改为 `center` 会整段偏出左边界；应保留原对齐方式并改用合适的 `fontSize` 或整体缩放预合成。
3. **已有特效图层覆盖颜色看 `effectIndex`**：若原图层自带带关键帧的 `Fill`/着色特效（`effectIndex: 1`），调用 `effect.add("ADBE Fill")` 返回 **`effectIndex: 2`**，直接改 `effectIndex: 2` 即可无报错覆盖原色，切忌写回已 K 帧的 `1` 号特效。
4. **先接触表目视审计再全片渲染**：正式长渲染前必须先对核心节点（片头、章节标安全边距、人脸特写纯洁度、动能大字、分屏、片尾）跑 `ae_render_frame({ analyze: true, contactSheet })`，核验 `meanRgb < 0.90`、零边缘裁切、零遮人脸，一次微调到位后再渲染。
5. **弹窗自愈 + `aerender.exe` 稳态渲染兜底（防 15.2 GB 内存爆仓）**：
   - 若 `ae_context` 返回 `[DIALOG_OPEN]`，直接调 `ae_do({ operation: "instance.dismiss_dialog", args: { id } })` 自动清理卡死弹窗；
   - 多模板 40+ 层长合成（`> 60s`）若 GUI `render.start` 假完成或易吃满内存，先 `ae_save_project` + `project.purge({ target: "all" })` 释放 RAM，直接改走本机命令行 `aerender.exe` 稳态直出：
     ```powershell
     & 'D:\Adobe\ae\Adobe After Effects 2025\Support Files\aerender.exe' `
       -project '<绝对路径.aep>' -comp '<主合成名>' `
       -RStemplate '最佳设置' -OMtemplate 'H.264 - 匹配渲染设置 - 40 Mbps' `
       -output '<输出绝对路径.mp4>' -mem_usage 30 45 -v ERRORS_AND_PROGRESS
     ```
6. **大版本全链路隔离保留**：每次大升级（如 V4 ➔ V5）独立另存 `.aep`、`.prproj`、`.xml`、`mix_vN/` 与成片文件名，保留旧版随时供甲方/用户 A/B 对比。
