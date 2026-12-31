# ComfyUI 0.46.0 全量实装工作流矩阵与参数速查手册

> 数据基准：云端 `ComfyUI 0.46.0` 实例实装的 **36 套用户工作流（`W01`–`W36`）** + **11 套 `MiniMax H3` 内置模板（`T01`–`T11`）** + EP01 实战验证参数（更新日期：2026-12-16）。

---

## 一、 效率 × 质量 场景决策速查（先看这里选工作流）

| 任务目标 | 极速抽卡 / 草稿验证 | 均衡量产（推荐主力） | 极致画质 / 终版交付 |
| :--- | :--- | :--- | :--- |
| **中文/风格化文生图** | `W18`（25 步，细节 LoRA `0.7`） | `W18`（40 步） | `W18`（50 步）+ `W22` SeedVR2 |
| **纯净英文控材质/防加戏** | `W32`（Flux2 9B，6 步极速） | `W32`（6 步） | `W32` + `W22` SeedVR2 |
| **创意光影扩写探索** | `W25`（FLUX 3，16 步内置扩写） | `W25`（16 步） | 仅限写实/氛围图，**卡通/水墨禁用** |
| **真人写实 4K 短剧图** | `W06`（Krea2 单采 8 步） | `W01`（Krea2 双采 `1.34x` 直出 2K） | `W01`（默认 4K + SeedVR2） |
| **角色四视图锁资产** | `W21`（Flux2 9B 6 步） | `W17`（Qwen2.1 文生）/ `W30`（单图转四视图，40 步） | 切记：**关闭提示词重写**，防不稳定 |
| **分镜多图合成 / 局部返修** | `W33`/`W36`/`W15`（Flux2 4~6 步） | `W20`（Qwen2.1 最多 10 图，内置一致性 LoRA） | `W02`/`W03`/`W16`（FLUX 3 支持 1920 长边） |
| **严格首帧锁底图 I2V / 首尾帧** | `W11`（`fl2va` + Turbo 8 步，低 MP 草稿） | **`W11`（仅接 `first_frame` 即真 I2V，0.9 MP）** | `W11`（关 Turbo 走 24 步）或 `T05` 批量导演台 |
| **多图参考生视频（短剧/自由构图）** | **`W24`（Pika 6 步 `lcm` 极速抽卡）** | **`W23`（`ref2va` + Turbo 8 步，0.9 MP）** | **`W13`（Latent 放大双采，`0.5×1.4=736p` 8+2 步或 `0.9×1.5=1080p` 8+2/3 步）** |
| **多段长镜头 / 续写 / 批量排队** | `W14` / `T10`（时间线导演台 8 步） | `T05`（I2V 批量）/ `T06`（R2V 批量） | `T04`（导演台二采加速，3D Latent Upscaler 直出 1088p） |
| **角色对口型 / 数字人** | `W28`（图片数字人，可开 Turbo 测） | `W12`（音频驱动数字人，24 步） / `W28`（24 步） | 尽量关 Turbo 保音画与口型精度 |
| **视频超分放大交付** | **`W35`（RelayVSR 1 步极速 2x/4x，首选）** | **`W35`（默认 4x，限长边 1920）** | `W07`（SeedVR2 视频修复，单段 ≤15s） |

---

## 二、 MiniMax H3 核心机制与硬红线（必守）

### 1. 严格首帧锁底图：`W11` vs `W27`（极易踩坑！）
- **`W27 MiniMax H3 图生视频`**：底层节点是 `#270 MiniMaxH3ReferenceToVideo`（配 `fl2va` 权重，标签 `<Picture 1>`）。它把输入图当作“参考图”，**会重新构图，首帧不严格锁定底图**。适合单图自由发挥动态。
- **`W11 MiniMax H3 首尾帧生视频`**：底层节点是 `#8 MiniMaxH3ImageToVideo`（配 `fl2va` 权重）。**只连 `first_frame`、留空 `last_frame` 才是严格锁定首帧等于分镜底图的真 I2V**；首尾都连则是 FL2V。

### 2. 分辨率 32 网格约束 & EP01 补边裁切法
- `MiniMax H3` 所有宽、高必须严格为 **32 的倍数**。常用 16:9 对应表（竖屏 9:16 对调宽高）：
  | 像素档 (MP) | 16:9 尺寸 (32 倍数) | 适用定位 |
  | :--- | :--- | :--- |
  | `0.4` | `864 × 480` | 极速抽卡 / 导演台一采底图 |
  | `0.5` | `960 × 544` | `W13` 双采黄金一采（×1.4 → 736p） |
  | `0.9` | `1280 × 736` | **官方推荐最优性价比质量档** |
  | `0.98` | `1344 × 768` | 常用高清档 |
  | `1.5` | `1664 × 928` | 高精单采（耗显存） |
  | `2.0` | `1920 × 1088` | 2K 极限档 |
- **非 32 倍数画幅避坑（如竖屏 `720×1280`）**：`720` 不是 32 倍数，在 `MiniMaxH3ImageToVideo` 中会直接触发 sampler latent 形状报错。标准解法：
  1. 底图左右各镜像补 `8px` → `736 × 1280`；
  2. 以 `736 × 1280` 跑 `W11` 生成；
  3. 后期执行 `ffmpeg -i in.mp4 -vf crop=720:1280:8:0 -c:a copy out.mp4` 无损裁回 `720 × 1280`。

### 3. 帧率、帧数网格与时长策略
- **帧率固定 `24fps`**，严禁修改。
- **帧数遵循 `17k + 5` 网格**：`5s ≈ 124 帧`、`10s ≈ 243 帧`、`15s ≈ 362 帧`（短于 5s 如 `3s ≈ 73 帧`）。
- **时长铁律**：宁短不长（单镜 `4~6s` 质量最稳）；秒数越长画质与稳定性衰减越明显；但秒数过短会导致人物语速过快、跳动作。

### 4. 提示词与标签铁律
- **标签语法**：ComfyUI 本地节点必须使用 **`<Picture 1>` / `<Video 1>` / `<Audio 1>`**，编号严格与左侧连线槽位顺序一致（未传图的槽位必须旁路/关闭）。若从外部工具迁移含 `@图片1` 的提示词，**必须映射为 `<Picture 1>`**。
- **无负向提示词入口**：H3 链路全部采用 `BasicGuider`（无 Negative Prompt / CFG 入口）。所有防崩、禁字、锁脸、稳机位规则**必须转化为全正向描述**写在正文内。
- **参考图尺寸策略（`ref_image_size`）**：`match`（缩放到生成分辨率，快）；`max`（短边保留至 2048px，锁脸与服饰细节极强，略降速）。
- **调度器偏好**：重参考图（Ref2V）任务中，`res_multistep` + `beta` / `normal` 往往优于 `simple`；配合 Turbo LoRA 时通常走 `8 步`（`W24` Pika LoRA 走 `lcm` `6 步`）；追求音质和精细画质可旁路 Turbo LoRA 走 `24 步`。

### 5. 原生音画同出与显存优化
- **原生立体声**：`SamplerCustomAdvanced` 输出的联合 AV Latent 同时送入 `minimax_h3_video_vae_fp16` 与 `minimax_h3_audio_vae_fp32`，由 `CreateVideo` 封装成带原生音轨的 MP4。若项目走 `Kitta Audio` 独立配音，后期直接剥离/静音原生音轨即可；若保留原生声音，注意 **Turbo LoRA 会轻微降低音频质感**。
- **显存保护开关**：多数 H3 工作流预置了旁路节点 `MiniMaxLowVRAMAttention`、`MiniMaxChunkFeedForward`、`MiniMaxH3MemoryEfficientSageAttentionPatch`；常规高显存保持默认，遇 OOM 时开启 `SageAttentionPatch` 或取消低显存节点旁路。

### 6. `W13` Latent 双采黄金参数表
- 一采 + `H3LatentUpscaleByJingchen573` 放大 + 二采（二采步数 **≤3 步**，超过 3 步易损失画质；出现纹路减至 2 步；放大倍率 **`1.3~1.5` 最稳**）：
  - `0.5 MP × 1.4 = 736p`（8 步 + 2 步）：**速度、质量、稳定性综合首选**
  - `0.9 MP × 1.5 = 1080p`（8 步 + 2~3 步）：**最高质量**
  - `0.5 MP × 2.0 = 1088p`（8 步 + 2 步）：高分辨率提速档
  - `0.2 MP × 1.5 = 512p`（8 步 + 3 步）：低配测试档

---

## 三、 36 套用户实装工作流全量索引（`W01`–`W36`）

### A. 图像生成与角色资产（14 套）
| 编号 | 工作流名称 | 核心模型 / LoRA | 关键默认参数与要点 |
| :--- | :--- | :--- | :--- |
| `W01` | Krea2 高真实文生图-双采工作流-4K(真人首选) | `krea2_turbo_fp8` + `qwen3vl_4b` + `SeedVR2 3B` + 写真/素人感 LoRA 槽 | 1采 8 步（最长边≤1536）→ `LatentUpscaleBy 1.34` → 2采 6 步（`er_sde`, denoise `0.6`）→ SeedVR2/RTX 4K；性价比模式可直出 2K。 |
| `W06` | Krea2 高真实文生图-单采工作流(真人次选) | `krea2_turbo_fp8` + `qwen3vl_4b` | 单采 `8 步` `er_sde`，真人快速试错。 |
| `W18` | Qwen image 2.1 官方文生图工作流 | `qwen_image_2.1_bf16` + `qwen3vl_8b` + `detailer-v1(0.7)` | **中文与多风格主力**；`25 步`快 / `40 步`均衡 / `50 步`极致，`euler`+`simple`，`TextEncodeQwenImage21`。 |
| `W17` | Qwen image 2.1 文生图短剧人物四视图 | 同 `W18` + `detailer-v1(0.7)` | 文生四视图；**禁开提示词重写**。 |
| `W30` | Qwen image 2.1 单人图转短剧人物四视图 | `qwen_image_2.1_bf16` + `detailer(0.6)` + `SmartphoneSnapshot(0.9)` | **单图锁脸转四视图**；默认 `40 步`（内置 `QwenImage21Cache`）；卡通项目注意检查或调低写实拍照 LoRA `#534`。 |
| `W20` | Qwen Image 2.1 多图编辑(最多 10 张) | `qwen_image_2.1_bf16` + `consistency(0.7)` | **分镜多图合成主力**；支持最多 10 张参考图（未用图槽旁路），`40 步` + `QwenImage21Cache`。 |
| `W32` | Flux2 Klein 9B 文生图 | `flux-2-klein-9b` + `qwen_3_8b` | **极速纯净控图**，`6 步` `euler`+`simple`，无自动扩写污染。 |
| `W21` | Flux2 Klein 9B 文生图短剧人物四视图 | 同 `W32` | `6 步` 极速出横版四视图（默认 `2048×896`）。 |
| `W33` | Flux2 Klein 9B 单图编辑 | `flux-2-klein-9b` + `consistency-V2(1.0)` | `4 步` `Flux2Scheduler`，单图快速精修。 |
| `W36` | Flux2 Klein 9B 双图编辑 | 同 `W33` | `6 步` `Flux2Scheduler`，双图合成/换景。 |
| `W15` | Flux2 klein 9B 一、二、三、四图编辑 | 同 `W33` | `4 步` `euler_ancestral`，默认启 2 图，图 3/4 旁路按需开。 |
| `W25` | FLUX 3 Klein 文生图带提示词优化 | `flux3-image-klein-bf16` + `qwen3.5_9b_flux3_prompt_upsampler` | `16 步` 带自动扩写；**极简 2D 扁平/少儿/传统水墨慎用**。 |
| `W16` | FLUX 3 Klein 单图编辑 | `flux3-image-klein-bf16` + `qwen3vl_4b` | `ReferenceMultiLatent`，输入长边缩至 `1920`，高保真单图精修。 |
| `W03` | FLUX 3 Klein 双图编辑 | 同 `W16` | 双图高保真编辑，长边 `1920`。 |
| `W02` | FLUX 3 Klein 多图编辑 | 同 `W16` | 支持最多 6 图（默认开 3 图、旁路 3 图），长边 `1920`。 |

### B. MiniMax H3 视频生成与编辑（15 套，含 1 套废弃）
| 编号 | 工作流名称 | 核心模型 / 节点 | 关键默认参数与要点 |
| :--- | :--- | :--- | :--- |
| `W11` | MiniMax H3 首尾帧生视频 | `fl2va` + `turbo_v4(1.0)` + `#8 MiniMaxH3ImageToVideo` | **严格首帧锁底图 I2V / 首尾帧 FL2V 唯一主力**；`8 步` `res_multistep`+`simple`，`1344×768`，`124 帧`；注意 32 倍数约束。 |
| `W27` | MiniMax H3 图生视频 | `fl2va` + `turbo_v4(1.0)` + `#270 MiniMaxH3ReferenceToVideo` | 单图参考自由生视频（会重构图，不严格锁首帧）；`8 步`，标签 `<Picture 1>`。 |
| `W26` | MiniMax H3 文生视频 | `fl2va` + `turbo_v4(1.0)` + `#225 MiniMaxH3ReferenceToVideo` | 纯文生音视频；`8 步` `res_multistep`+`simple`（注意检查 `#223 CreateVideo` 帧率应为 24）。 |
| `W23` | MiniMax H3 多图参考生视频(短剧常用) | `ref2va` + `turbo_v4(1.0)` + `#136 MiniMaxH3ReferenceToVideo` | **短剧多图主力**；最多 9 图+3 音（未用槽旁路），`8 步`，`1280×736`；内置旁路 `Motion_Repair_V2(0.5)` 按需开。 |
| `W24` | MiniMax H3 多图参考生视频-Pika六步加速 | `ref2va` + `pika_flex_ref2va_v1(1.0)` + `lcm` | **极速 6 步抽卡首选**，结构同 `W23`，适合快速测分镜节奏。 |
| `W13` | MiniMax H3 latent放大双采 全能参考工作流 | `fl2va` + `#136 MiniMaxH3ReferenceToVideo` + `#218 H3LatentUpscaleByJingchen573` | **高画质双采全能工作流**；一采低分 + 1.3~1.5x 放大 + 二采 ≤3 步；`ref_image_size` 默认 `max` 保细节。 |
| `W14` | MiniMax H3 时间线导演台工作流 | `ref2va` + `turbo_v4(1.0)` + `#184 MiniMaxH3TimelineDirector` | 可视化时间线精准选段/续写（默认 `12.5s`，`8 步` `euler`+`simple`）。 |
| `W12` | MiniMax H3 音频驱动数字人说话唱歌对口型 | `ref2va` + `#172 VRGDG_MiniMaxH3AudioDrive` + `#247 Ref2V` | **配音对口型主力**；`24 步` `res_multistep`+`simple`，内置 `AudioCrop` 截取音频段 + `Qwen3-VL` 自动反推底图描述。 |
| `W28` | MiniMax H3 图片数字人 | `ref2va` + `#136 Ref2V` + `#142 AudioCrop` | 图片 + 音频驱动数字人；`24 步` `euler`+`beta`，支持 60s 内音频裁切。 |
| `W04` | MiniMax H3 视频人物换头 | `ref2va` + `turbo_v4(1.0)` + `#136 Ref2V` | `8 步` `euler`+`beta`，内置 `Qwen3-VL` 辅助描述；注意检查 `#150 VHS_VideoCombine` 帧率对齐源视频 24fps。 |
| `W05` | MiniMax H3 视频人物替换 | `ref2va`（Turbo 旁路）+ `#136 Ref2V` | `24 步` `euler`+`beta` 高精度替换（可取消 `#148` 旁路提速）。 |
| `W08` | MiniMax H3 视频动作迁移 跳舞模仿 | `ref2va`（Turbo 旁路）+ `#136 Ref2V` | `24 步` `euler`+`beta` 动作迁移。 |
| `W10` | MiniMax H3 视频换背景 | `ref2va`（Turbo 旁路）+ `#136 Ref2V` | `24 步` `euler`+`beta` 换背景。 |
| `W19` | MiniMax H3 视频人物换装 | `ref2va` + `turbo_v4(1.0)` + `#136 Ref2V` | `8 步` `euler`+`beta` 快速换装。 |
| `W31` | ~~MiniMax H3 MontionContext长视频(废弃不用了)~~ | 旧版 MotionContext | **已废弃，严禁推荐**。长视频请改用 `T05`/`T06`/`W14`。 |

### C. 超分放大与反推工具（6 套）
| 编号 | 工作流名称 | 核心模型 / 节点 | 关键默认参数与要点 |
| :--- | :--- | :--- | :--- |
| `W35` | RelayVSR 2倍4倍极速高清放大(首选) | `relayvsr_x4_int8`（默认启）/ `relayvsr_x2_lightx2v`（旁路） | **视频超分绝对首选**：仅 `1 步` 极速高清放大，自动限长边 `1920`，输出 H.264 30fps（可改 24fps）。 |
| `W07` | SeedVR2 视频高清修复和放大 | `seedvr2_ema_3b_fp8` + `ema_vae_fp16` | 高精重绘修复（默认 1080p，batch 21）；**单段视频 ≤15 秒**，爆显存调高 `blocks_to_swap`。 |
| `W22` | SeedVR2 图片高清修复和放大 | `seedvr2_ema_3b_fp8` | 分镜图/关键帧提清放大（默认长边 `2500`），爆显存调高 `blocks_to_swap`。 |
| `W09` | RTX 视频极速超分放大到4K | `RTXVideoSuperResolution` | **只放大尺寸不提细节清晰度**，仅用于特定分辨率封装兜底。 |
| `W29` | Qwen3.5 最强开源视频反推 | `Qwen3.5-9B-Uncensored-Q8_0.gguf`（`llama_cpp`） | 样片 1:1 拆解与镜头反推（默认最多读 `450 帧`）。 |
| `W34` | Qwen3.5 最强开源图片反推 | 同 `W29` | 参考图画风与提示词逆向提取。 |

---

## 四、 11 套 MiniMax H3 内置模板速查（`T01`–`T11`）

当需要**批量多镜排队**、**分段导演台控制**或**3D Latent 放大二采**时，可调用以下内置模板：
- **`T01` (`director_fl2v`)**：导演台首尾帧（`fl2va`，25 步，支持多组首尾帧拼接）。
- **`T02` (`director_rv2v`)**：导演台参考图改视频（`ref2va`，25 步，源视频自动为 `<Video 1>`）。
- **`T03` (`director_加速版`)**：导演台 R2V 分段加速版（`ref2va`，20 步）。
- **`T04` (`director_二采_加速`)**：**高质高效导演台**——一采 `fl2va`+8 步 Turbo → `#38 MiniMaxH3DirectorRefine`（`minimax_h3_latent_upscaler_3d_bf16`）→ 二采 `ref2va`+4 步 Turbo（`beta` 3 步 denoise `0.2`）直出 `1920×1088`。
- **`T05` (`director_external_groups_i2v`)**：**外部多组 I2V 批量排队**（接多个 `MiniMaxH3DirectorGroupImageToVideo` 一次出多镜）。
- **`T06` (`director_external_groups_r2v`)**：**外部多组 R2V 批量排队**（支持图文/视频多参考分组批产）。
- **`T07` (`director_t2v`)** / **`T08` (`director_v2v`)** / **`T09` (`director_r2v`)**：标准单模导演台。
- **`T10` (`TimelineDirector`)**：新版时间线导演台（`ref2va` + 4 步 `lightx2v` Turbo LoRA，8 步出 10s）。
- **`T11` (`h3-motion-context`)**：新版 MotionContext 音画续接链（`context_length=22` 帧 / `audio_context_length=24` 帧；续写提示词**开头必须先衔接上一段结尾状态约 1.5~2s 再转折**，否则画面叠加冲突；需关 Spectrum）。

---

## 五、 MiniMax H3 导演级三流程节奏规范（5s / 10s / 15s）

撰写出片级中文/英文自然语言 H3 提示词时，按题材匹配节奏预算（全正向描述、时间段无缺口覆盖）：
1. **文戏模式（关系转折 + 表演微表情 + 口型）**：
   - `5s`：2~4 段，1 句核心台词或 2 句极短交锋，结尾留 `0.3~0.6s` 情绪余波。
   - `10s`：4~6 段，2~4 句短台词，结尾留 `0.4~0.8s` 余波。
   - `15s`：5~8 段，完整“建立 → 证据/触发 → 反应 → 决定 → 行为结果 → 余波（`0.5~1.2s`）”。
   - 要点：中近景只保留 2~3 个协同微表情信号（目光停顿、呼吸、手部动作、重心），写清说话人、台词原文、语种、声线与口型同步。
2. **武戏模式（高速可读连续攻防）**：
   - `5s`：起势 `0.15~0.25s`，6~10 个有效动作，慢动作 0~1 次（`0.12~0.20s`），收尾受力 `0.15~0.25s`。
   - `10s`：起势 `0.2~0.35s`，10~16 个有效动作，慢动作 0~2 次（`0.2~0.35s`）。
   - `15s`：起势 `≤0.5s`，14~20+ 个有效动作，慢动作 0~2 次（`≤0.6s`）。
   - 要点：上一招未收下一招已起，格挡受力直接转化为反击动量；写清起手方向、接触点、受力反应，禁止用“激烈打斗”一笔带过。
3. **九宫格模式（3×3 关键状态故事板 → H3 视频）**：
   - 先生成 `16:9`（`2048×1152`）3×3 九宫格母版（1–9 格构图各不相同，主角服饰材质一致）；
   - **必须先审阅实际生成的九宫格成图**，再逐格分配无缺口时间段（写清每格进入方式、主动作、离开方式，允许硬切与匹配剪辑，默认不强制一镜到底）。
