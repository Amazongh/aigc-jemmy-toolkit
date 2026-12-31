# AI 配音与成片音频母带实操配方库

---

## 一、 本地 `CosyVoice2-0.5B` 离线免费试音配方

- **安装路径**：`D:\CosyVoice\`（模型位于 `D:\CosyVoice\pretrained_models\CosyVoice2-0.5B`）
- **最小可复用调用范式**：
```python
import os, sys, torch, torchaudio
ROOT_DIR = r'D:\CosyVoice'
sys.path.append(ROOT_DIR)
sys.path.append(os.path.join(ROOT_DIR, 'third_party', 'Matcha-TTS'))
from cosyvoice.cli.cosyvoice import AutoModel
from cosyvoice.utils.common import set_all_random_seed

model = AutoModel(model_dir=os.path.join(ROOT_DIR, 'pretrained_models', 'CosyVoice2-0.5B'), fp16=True)
set_all_random_seed(202601)
instruct = '用低沉磁性、节奏沉稳克制的电影自然纪录片旁白语气说<|endofprompt|>'
chunks = [out['tts_speech'] for out in model.inference_instruct2(text, instruct, ref_wav, stream=False, speed=1.0)]
wav = torch.cat(chunks, dim=1) if len(chunks) > 1 else chunks[0]
torchaudio.save(out_path, wav, model.sample_rate)
if torch.cuda.is_available():
    torch.cuda.empty_cache()
```
- **避坑**：`instruct` 末尾必须紧贴 **`<|endofprompt|>`**，否则模型会把指令本身念出来；每跑完一条清一次 `torch.cuda.empty_cache()`。

---

## 二、 `Kitta Audio` 精细配音控制速查

- **平台地址**：`https://kittaaudio.com`（支持单句、批量、多人与精细情绪控制）
- **标准 Markdown 执行表模板**：
  | 镜号 | 预计时长 | 角色与音色 | 情绪与表演指导 | 可直接复制带标台词 | 重音与发音备注 |
  | :-: | :-: | :--- | :--- | :--- | :--- |
  | `S01` | `4.2s` | 元气吉祥物 | 开场明快惊喜 | `(excited) 快看！(break) 双耳金杯特等奖！` | “特等奖”尾音清亮不吞字 |
- **语速与时长换算基准**：
  - 纪录片沉稳播音腔：`3.2 ~ 3.8 字/秒`
  - 商业宣传片标准播报：`4.2 ~ 4.8 字/秒`
  - 少儿早教动画慢速：`3.0 ~ 3.5 字/秒`
  - 单镜生视频上限常规 `5 秒`（`124 帧`），建议台词时长控在 `4.0 ~ 4.5 秒`，留 `0.3 ~ 0.6 秒` 情绪余波。

---

## 三、 FFmpeg 人声微雕、侧链闪避与响度验收命令

> 本机 FFmpeg 绝对路径：`D:\CosyVoice\.cache\bin\ffmpeg.exe`

### 1. 演播室旁白微雕 EQ + 限幅（提升胸腔厚度、去 850Hz 鼻音盒感、提清亮空气感）
```powershell
& D:\CosyVoice\.cache\bin\ffmpeg.exe -y -i raw_vo.wav `
  -af "highpass=f=45,equalizer=f=130:t=q:w=0.9:g=1.2,equalizer=f=850:t=q:w=1.2:g=-1.2,highshelf=f=7500:g=1.2,alimiter=limit=0.841:level=disabled:attack=5:release=50" `
  -acodec pcm_s16le -ar 48000 -ac 2 polished_vo.wav
```

### 2. 人声触发 BGM 自动侧链闪避（Sidechain Ducking）+ 总线 `-14 LUFS` 规范
```powershell
& D:\CosyVoice\.cache\bin\ffmpeg.exe -y -i vo.wav -i bgm.wav -i ambience.wav `
  -filter_complex "[0:a]asplit=2[vo_mix][vo_sc];[1:a]volume=-3.2dB[bgm_lvl];[bgm_lvl][vo_sc]sidechaincompress=threshold=0.03:ratio=2.3:attack=25:release=350[bgm_duck];[2:a]volume=-26dB[amb];[vo_mix][bgm_duck][amb]amix=inputs=3:normalize=0,loudnorm=I=-14.0:TP=-1.0:LRA=9[out]" `
  -map "[out]" -acodec pcm_s16le -ar 48000 -ac 2 master_48k.wav
```

### 3. 响度与峰值独立体检（网络平台目标：`I ≈ -14.0 LUFS ±1 LU`，`max_volume ≤ -1.0 dB`；广电播出改 `loudnorm=I=-24` 并以台方规范为准）
```powershell
& D:\CosyVoice\.cache\bin\ffmpeg.exe -hide_banner -i master_48k.wav -af "ebur128,volumedetect" -f null NUL 2>&1 | Select-String "I:|max_volume|mean_volume"
```

---

## 四、 真实录音室电影音效（Mixkit）免登录直连库与峰值自动对轨母带配方

彻底取代 Python 数学合成音效，全本地零登录直连下载、亲耳筛选并精确对齐 AE 转场峰值：

### 1. 已亲耳过审 8 条高质感真实录音室电影音效白名单
- **直链格式**：`https://assets.mixkit.co/active_storage/sfx/<ID>/<ID>.wav`（或 `.mp3`）

| 角色标签 | Mixkit ID | 文件类型 | 听感质感与推荐用途 | 推荐混音电平 |
| :--- | :-: | :-: | :--- | :-: |
| `air_whoosh` | **`1489`** | `.wav` | 干净柔和空气扫过，适配常规转场 / 三格分屏滑入 | `-13.0 ~ -14.5 dB` |
| `fast_whoosh` | **`1492`** | `.wav` | 利落高速电影甩镜风声，适配 `Zoom` / `Shutter` 快切 | `-13.5 ~ -14.0 dB` |
| `swipe_whoosh` | **`1490`** | `.wav` | 丝滑短促掠风，适配动能大字进场 / 光效扫过 | `-14.0 ~ -14.5 dB` |
| `warm_sub` | **`498`** | `.wav` | 醇厚低频心跳重落，适配片头开场 / 静音破冰 / 抒情转折 | `-10.5 ~ -14.0 dB` |
| `deep_impact` | **`1143`** | `.mp3` | 丝滑吸入接深沉电影低音鼓，适配击掌 Hit Stop / 片尾落版 | `-9.5 ~ -11.5 dB` |
| `big_boom` | **`788`** | `.mp3` | 影院级浑厚重鼓，适配 Drop 1 主爆发切点 | `-9.0 dB` |
| `epic_impact` | **`2908`** | `.wav` | 史诗预告片恢宏定音重击，适配 Drop 2 航拍腾飞 | `-9.2 dB` |
| `logo_swell_hit` | **`2900`** | `.wav` | 自然管弦/低频渐强接撞击，适配 Drop 前有机起势 | `-10.5 dB` |

- **已踩雷淘汰黑名单（刺耳风噪/金属杂音/塑料感，勿选）**：`#1474`、`#1465`、`#1486`、`#175`、`#2782`、`#784`。
- **新引素材强制审听法**：新下载候选音效时先用 Python 拼出带编号间隔的 `< 250 KB` 单声道 24kbps MP3（`_sfx_audition_sheet.mp3`），用 `read_file` 亲耳盲听淘汰劣质条后再入轨。

### 2. 院线暖声 EQ + 30ms RMS 包络峰值自动对轨 + 双通线性 `loudnorm` 范式
1. **单条音效清洗与峰值定位**：
   - 加载时统一过 `highpass=f=30,lowpass=f=10500`（滤除 30Hz 以下闷震与 10.5kHz 以上刺耳嘶声），峰值归一至 `-1.0 dBFS`（`0.89`）加首尾 `15ms/180ms` 微淡入淡出防爆音；
   - 计算 `30ms` 滑动平均绝对值包络 `env`，取 `peak_idx = argmax(env)`，写入时间轴时按 `start_idx = target_idx - peak_idx` 自动对齐（让真实撞击瞬态或风声顶点严丝合缝咬死画面切点，彻底消除手填偏移误差）。
2. **抽真空静音保护**：在静音 Drop 区间（如高潮前 `0.4s`）强制把 SFX 音轨置零并加 `60ms` 淡入，确保静音爆发绝对干净。
3. **双通线性母带压制（零失真锁 `-14.0 LUFS`）**：
   - 四层混合（`A1 VO × 1.05 + A2 BGM × 1.04 + A3 实景拟音 × 0.85 + A4 真实电影 SFX × 0.90`）轻过 `tanh(x * 0.94) * 0.98` 软饱和；
   - 第一遍 `loudnorm=I=-14.0:TP=-1.2:LRA=10:print_format=json` 实测参数，第二遍带 `measured_*` + **`linear=true`** 输出 `24-bit / 48 kHz` 立体声 `.wav`，并顺手导出 `22050 Hz / 24 kbps` 整片审计 MP3 亲耳终审。
