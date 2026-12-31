# 本机 AE / PR 2025 (`zh_CN`) & FFmpeg 电影级封装速查表

---

## 一、 本机已验证中文字体库（AE / ASS / Pillow 通用）

| 风格定位 | PostScript / 字体名 | 字体文件（`C:\Windows\Fonts\`） | 适用场景 |
| :--- | :--- | :--- | :--- |
| **豪放毛笔书法** | `STXingkai`（华文行楷） | `STXINGKA.TTF` | 诗意片头、国风/政务宣讲主标 |
| **厚重碑楷/典礼** | `STXinwei` / `STLiti` | `STXINWEI.TTF` / `STLITI.TTF` | 荣誉盛典、历史纪念大字 |
| **柔美手写体** | `FZShuTi`（方正舒体） | `FZSTK.TTF` | 校园抒情短句、拍立得手写题字 |
| **现代黑体主力** | `NotoSansSC-Black` / `Bold` / `Medium` / `Regular` | `NotoSansSC-VF.ttf` | 现代商业花字、章节卡、毛玻璃标签 |
| **庄重人文衬线** | `NotoSerifSC-Bold` | `NotoSerifSC-VF.ttf` | 纪录片无框标题卡、年份地点标 |
| **活力波普粗体** | `STHupo`（华文琥珀） | `STHUPO.TTF` | 体育课程/综艺章节撞色大字 |
| **英文跑马灯/数据** | `Bahnschrift-BoldCondensed` / `Consolas-Bold` | 系统内置 | 英文滚动边框、超大缩略字母、跳数器 |
| **清晰单行字幕** | `Microsoft YaHei`（微软雅黑） | `msyh.ttc` / `msyhbd.ttc` | ASS 单行无标点烧录字幕 |

---

## 二、 After Effects 2025 (`zh_CN`) 常用语言无关 `matchName` 与表达配方

- **Transform**：`ADBE Anchor Point`、`ADBE Position`、`ADBE Scale`、`ADBE Rotate Z`、`ADBE Opacity`
- **常用特效（本机 AE 2025 `zh_CN` 实测零报错 `matchName` 与子属性索引）**：
  - 发光：`ADBE Glo2`（`-0002` 发光阈值建议 `186–208`、`-0003` 半径 `34–42`、`-0004` 强度基底 `0.32–0.42` / 爆点护眼上限 **`≤ 1.20`**，严禁 `3.0+` 洗白画面）
  - 投影：`ADBE Drop Shadow`
  - 金属扫光：`CC Light Sweep`
  - 动态拼贴（防缩放 `<100%`/甩镜/震屏露黑边必挂）：`ADBE Tile`（`-0004` 输出宽度 `200`、`-0005` 输出高度 `200`、`-0006` 镜像边缘 `1`）
  - 鱼眼反向冲击形变（MAD/高燃卡点王牌）：`ADBE Optics Compensation`（`-0001` 视场 FOV `0 ➔ 66..102 ➔ 0`、`-0002` 反转镜头扭曲 `1`）
  - 径向高速光束：`CC Radial Fast Blur`（`-0002` Amount `0 ➔ 42..64 ➔ 0`、`-0003` Zoom `2`=Brightest 动漫神光射线）
  - 曝光脉冲：`ADBE Exposure2`（`-0003` 曝光度护眼上限 **`+0.45 ~ +0.90`**，严禁叠加高不透明度纯白闪层导致死白刺眼）
  - 方向甩镜模糊（注意不是 `ADBE Directional Blur`！）：`ADBE Motion Blur`（`-0001` 方向 `90` 水平/`0` 垂直、`-0002` 模糊长度 `0 ➔ 46..54 ➔ 0`）
  - 零插件 RGB 棱镜色散：`ADBE Channel Blur`（`-0001` 红色模糊度 `38..60`、`-0003` 蓝色模糊度 `32..52`、`-0005` 边缘特性 `1` 重复边缘像素、`-0006` 模糊方向 `2` 水平）
  - 粒子系统：`CC Particle World` / `CC Particle Systems II`（实测常用索引：`-0001` Birth Rate、`-0002` Longevity、`-0004` Position、`-0005` Radius X **上限 1000**、`-0006` Radius Y、`-0009` Animation `6`=Twirly、`-0010` Velocity、`-0012` Gravity 如 `-0.26` 向上飘升、`-0018` Type `6`=Faded Sphere、`-0019/-0020` Birth/Death Size、`-0021` Size Variation **`0..1`**、`-0023` Max Opacity **`0..1`**、`-0025/-0026` Birth/Death Color；注意 **Type `4` 会渲染成泡泡，文艺/剧情片禁乱用**）
  - 线性擦除：`ADBE Linear Wipe`
  - 高斯模糊：`ADBE Gaussian Blur 2`
  - 填充换色：`ADBE Fill`
  - 分形杂色（丝绸/烟雾底）：`ADBE Fractal Noise`
- **AE MCP 高频踩坑红线（实测固化）**：
  - `eval.run` 已禁用，批量操作全走 `batch.run`；但 **`project.new` 不可放进 `batch.run`**，必须单独调用。
  - `ae_do` 顶层支持 **`timeoutMs`**（默认 `60000`），含 `render.start` 的长渲染调用直接传 **`timeoutMs: 240000`** 彻底避免 60s 假超时。
  - `layer.create_solid` 的 `width`/`height` **必须为整数**（传 `1.5` 会报 `addSolid` 错误，细线统一用 `2`）。
  - 特效属性批量 K 帧用 `keyframe.set_batch`，`property` 写语言无关路径 **`["ADBE Effect Parade", "<特效名>", "<子属性matchName>"]`**；`keyframe.set_batch` **不接受 `replace` 参数**，如需彻底重做旧调节层关键帧，直接禁用旧调节层并新建一个更干净；已 K 帧的 Transform 属性不可再用 `transform.set` 改静态值。
  - **渲染前数值+目视防过曝门禁**：长渲染前先调 `ae_render_frame({ compNameOrId, times: [...], outPath, analyze: true, contactSheet: { columns: 2, thumbWidth: 480 } })`，毫秒级核查各爆点 `meanRgb < 0.90`、`coverage == 1`、`edges == 0`。
- **变形宽银幕光丝（Anamorphic Streak）防裁切规范**：切忌对极细（如 `6px` 高）固态层挂大半径高斯模糊（会被图层边界硬截断），须建 `1920×160` 固态层配羽化椭圆/矩形 Mask。
- **本机 Python/FFmpeg 工具链、零跳剪切片与音频避坑**：
  - 完整科研/多媒体环境（已装 `PIL`/`librosa`/`whisper`/`torch`/`yt-dlp`）：`D:\CosyVoice\.venv\Scripts\python.exe`（注：`D:\codex\python\python.exe` 无 PIL）；FFmpeg 9.0.2 位于 `D:\CosyVoice\.cache\bin\ffmpeg.exe`（内置 `--enable-librubberband`，不在全局 PATH，调 `whisper` 前需拼入 `$env:PATH`）。
  - PowerShell 5.1 传多行 Python 脚本一律用 `@' ... '@ | D:\CosyVoice\.venv\Scripts\python.exe -`，杜绝双引号被壳层吞噬；调用 `ffmpeg` 时勿开 `$ErrorActionPreference = 'Stop'` 或配 `-hide_banner -loglevel error`，防止 FFmpeg stderr 信息触发 PowerShell 假报错。
  - **切片防跳剪铁律（先 `trim` 后 `setpts` + 帧差核验）**：慢放/变速切片严禁输出端 `-ss` 与 `setpts` 混用，必须在滤镜链最前端写 `trim=start=<rel_ss>:duration=<sd>,setpts=(PTS-STARTPTS)*<ratio>`，再自动对 `160×90` 灰度相邻帧跑 `maxDiff` 检测（常规阈值 `18.0`，高频机械/霓虹闪灯镜头如 SMT 贴片与楼体灯光放宽至 `34.0` 并抽帧复核），彻底杜绝内部跳切与角落文字泄漏。
  - **电影交响无缝混音与 `librubberband` 配方**：
    - 严禁强拉 `-40 dB` 低电平短笛/气音引子 `+20 dB` 以上；严禁在静音谷底叠高频硬瞬态电火花（`delta > 0.14` 像静电爆音）；
    - 用 `cos(0.5*pi*t)` / `sin(0.5*pi*t)` 做 `1.5–1.6s` 等功率交叉淡化，直接滑入原曲自带的合唱/弦乐渐强乐句撞响重拍；
    - 管弦/合唱微调速卡点（±5%）禁 `atempo`（WSOLA 发虚），必用 `rubberband=tempo=<r>:transients=crisp:detector=compound:phase=laminar:pitchq=consistency`；
    - PR 锁住旧 `.wav`（`EACCES/4294967283`）时，写新版 `*_v2.wav` 并用 `-c:v copy -map 0:v:0 -map 1:a:0 -c:a aac -b:a 320k` 2 秒无损重封母带。
  - 若遇本机显卡驱动 NVENC API `13.0 < 13.1` 报错，切片直接切 CPU 4 线程并发 `libx264 -preset fast -crf 15 -g 15 -pix_fmt yuv420p`（BT.709），极速且视觉无损；银盐抽红配方：`colorhold=color=0xC41624:similarity=0.23:blend=0.12` + `eq=gamma=1.32:contrast=1.12`。
- **PR 2025 (`zh_CN`) MCP 实测避坑补丁**：
  - **`color_correct` 工具在中文版 PR 会报找不到英文 `"Lumetri Color"`**！全轨调色必须改用：`batch_apply_effect({ effect_name: "Lumetri 颜色", target: "track", track_type: "video", track_index: 0 })` 一键挂全轨，再并行调 `set_effect_property`（已实测索引：`14` 色温、`15` 色彩、`16` 饱和度、`19` 曝光、`20` 对比度、`41` 锐化、`42` 自然饱和度）。
  - **多工程 QE DOM 串工程避坑**：`add_marker` / `save_project` 不可并行发包（PR 多项目标签会漂移焦点到旧工程）；须**串行单发**并核验 `save_project` 返回的 `name`/`path` 等于当前新 `.prproj`。
  - 精确参数名提醒：`set_active_sequence` / `list_sequence_tracks` / `get_sequence_structure` 参数名为 **`sequence_id`**，`set_playhead_position` 参数名为 **`time_seconds`**；建全新隔离工程优先用 `import_fcp_xml({ mode: "new_project", path, project_path })`，绝不覆盖用户正在打开的既有 `.prproj`。
- **表达式动态跳数器模板（`expression.set` 挂 `["ADBE Text Properties", "ADBE Text Document"]`，ES3 禁链式三目）**：
  ```javascript
  var v = Math.round(easeOut(time, 9.40, 11.40, 0, 10000));
  var s = "";
  if (v >= 10000) { s = "10,000+"; }
  else if (v >= 1000) { s = Math.floor(v / 1000) + "," + ("000" + (v % 1000)).slice(-3); }
  else { s = "" + v; }
  s;
  ```
- **B 站 `16:9` × `4:3` 双安全区高清封面（Pillow 变体字体避坑）**：
  - `1920×1080` JPG 封面须将全部主副标题与角标收束在 `4:3` 手机端安全区 **`x ∈ [240, 1680]`** 内，并用 3 合 1 带参考线预览图一眼验收；
  - Pillow 加载 `C:\Windows\Fonts\NotoSansSC-VF.ttf` 可变字体后**必须调用 `font.set_variation_by_axes([900])`**（`Black=900 / Bold=700`，失败则回退 `msyhbd.ttc`），否则默认细体在手机端缩略图几乎看不清。
- **高阶暴击缓动（Expo Out 甩入刹停）**：入帧高初速度 + 85%~92% 出点影响力（`AE.setEase(prop, keyIdx, 90, 15)`），配合合成 `Motion Blur`（快门角 `180°`）。

---

## 三、 FFmpeg NVENC ARRI/BBC 电影级双出母带滤镜模板

适用于竖屏 `1080×1920`（横屏将 `scale=540:960` 与 `scale=1080:1920` 改为 `960:540` 与 `1920:1080`）：

```text
[0:v]format=rgb24,split=2[base][hi];
[hi]scale=540:960,lutrgb=r='clip((val-184)*2.2,0,255)':g='clip((val-186)*2.05,0,255)':b='clip((val-194)*1.75,0,255)',gblur=sigma=9,scale=1080:1920:flags=bilinear[bloom];
[base]curves=master='0/0 0.16/0.150 0.50/0.528 0.82/0.862 1/1',colorbalance=rs=-0.010:gs=0.003:bs=0.010:rh=0.024:gh=0.010:bh=-0.022,eq=contrast=1.03:saturation=1.08,unsharp=5:5:0.38:3:3:0.0[graded];
[graded][bloom]blend=all_mode=screen:all_opacity=0.14,format=yuv420p,vignette=angle=PI/6.5,noise=c0s=2.6:c0f=t+u,split=2[v_nosub][v_sub_in];
[v_sub_in]ass=subtitles.ass,format=yuv420p[v_final]
```

### 黄金单行无标点 ASS 样式头（竖屏 `1080×1920`）
```ini
[Script Info]
ScriptType: v4.00+
PlayResX: 1080
PlayResY: 1920
WrapStyle: 2

[V4+ Styles]
Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding
Style: DocSub,Microsoft YaHei,54,&H00FAFCFD,&H000000FF,&H00121212,&H82000000,-1,0,0,0,100,100,1.5,0,1,2.5,1.4,2,44,44,635,1
```
*(横屏 `1920×1080` 建议改为 `PlayResX: 1920`, `PlayResY: 1080`, `Fontsize: 48`, `MarginV: 72`，每行 ≤ 18 汉字。)*

---

## 四、 AE MCP 高频 `ae_do` 零查表参数速查（免调 `ae_catalog`）

> **铁律**：以下 26 个高频操作已按本机实测 Schema 固化，直接包进单次 `ae_do({ operation: 'batch.run', args: { ops: [...], stopOnError: true } })` 执行，**严禁开工重复调 `ae_catalog` / `font.list`**；每个子操作里 `comp` 均可填合成名或 id，`layer` 均可填 1-based 索引或图层名，`color` 均为 `[r,g,b]`（`0–1`）。

| 分类 | `operation` | 核心 `args` 字段（`*` 必填） |
| :--- | :--- | :--- |
| **批处理** | `batch.run` | `ops*`: `[{ operation, args }, ...]`, `stopOnError` (bool) |
| **工程** | `project.new` / `project.open` | `save` (bool) / `path*` (`.aep` 绝对路径), `save` |
| **导入/清内存** | `project.import_file` / `project.purge` | `path*`, `name`, `sequence`, `importAs`(`footage\|comp`) / `target`(`all\|image\|undo`) |
| **合成** | `comp.create` / `comp.set_props` | `name*`, `width*`, `height*`, `fps*`, `duration*`, `bgColor` / `comp*`, `props*` |
| **建层** | `layer.create_footage` | `comp*`, `sourceItemId*` (导入返回的 item id), `name` |
| | `layer.create_solid` / `layer.create_adjustment` | `comp*`, `name`, `color`, `width`, `height` |
| | `layer.create_text` / `layer.create_null` / `layer.create_shape` | `comp*`, `name`, `text`, `boxSize` (`[w,h]`), `orientation` |
| **图层属性** | `layer.set_props` / `layer.set_parent` | `comp*`, `layer*`, `props*` (`{enabled,threeDLayer,label,...}`) / `parentLayer*`, `jump` |
| | `layer.set_blend_mode` / `layer.set_track_matte` | `mode*` (`normal\|add\|multiply\|screen\|overlay\|softLight\|hardLight`) / `matteLayer`, `matteType*` (`alpha\|alphaInverted\|luma\|none`) |
| | `layer.set_anchor` / `layer.set_timing` | `preset` (`center\|topLeft\|...`) 或 `point` / `startTime`, `inPoint`, `outPoint`, `shift` |
| **变换** | `transform.set` | `comp*`, `layer*`, `position`, `scale`, `rotation`, `opacity`, `anchorPoint`, `threeDLayer` |
| **文字** | `text.set_content` / `text.set_style` | `text*` / `font` (PostScript 名如 `NotoSansSC-Bold`), `fontSize`, `fillColor`, `strokeColor`, `strokeWidth`, `tracking`, `leading`, `justification` (`left\|center\|right`), `fauxBold` |
| **遮罩** | `mask.add` / `mask.set_path` / `mask.set_props` | `shape` (`ellipse\|rect`), `center`, `size`, `mode` (`Add\|Subtract`), `inverted` / `maskIndex*`, `vertices` 或 `shape+center+size`, `time` / `maskIndex*`, `feather` (`[x,y]`), `opacity`, `expansion` |
| **关键帧** | `keyframe.add` / `keyframe.set_batch` | `comp*`, `layer*`, `property*` (如 `["Transform","Position"]`), `time*`, `value*` / `times*`, `values*` |
| | `keyframe.set_easing` / `keyframe.set_interpolation` | `property*`, `keyIndex*`, `preset` (`linear\|ease\|easeIn\|easeOut\|hold`) 或 `inInfluence`/`outInfluence` / `inType`, `outType` |
| **特效** | `effect.add` / `effect.set_property` | `comp*`, `layer*`, `matchName*`, `name` / `effectIndex*` (1-based), `property*` (数组路径), `value*`, `time` |
| **表达式** | `expression.set` | `comp*`, `layer*`, `property*` (如 `["ADBE Text Properties","ADBE Text Document"]`), `expression*` (ES3 写法，禁链式三目) |
| **视图切活** | `timeline.set_active_comp` / `timeline.set_time` | `comp*` / `comp*`, `time*` (避开 `0` 秒黑场) |
| **渲染队列** | `render.add_to_queue` / `render.set_output` / `render.start` | `comp*`, `outputPath` / `queueIndex`, `renderTemplate`(`"最佳设置"`), `outputTemplate`(`"H.264 - 匹配渲染设置 - 40 Mbps"` 或 `"具有 Alpha 的高品质"`), `outputPath`, `timeSpanStart`, `timeSpanDuration` |
| **多帧预览** | `ae_render_frame`（独立 MCP 工具） | `compNameOrId*`, `outPath*`, `time` 或 `times: [1,3,5,8]`, `analyze` (bool，返回 `meanRgb`/`edges` 防过曝黑边), `contactSheet: { columns, thumbWidth }` |
| **超时控制** | `ae_do` 顶层字段 | `timeoutMs`: 长渲染（`render.start`）直接传 `240000` 避开默认 60s 超时 |
| **保存工程** | `ae_save_project`（独立 MCP 工具） | `path` (另存为绝对 `.aep` 路径；首次保存必填) |
