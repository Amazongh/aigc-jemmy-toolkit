#!/usr/bin/env node
/**
 * 浜戠 MiniMax H3 骞挎挱绾ч珮淇濈湡澹扮嚎鍏嬮殕鐢熸垚鍣紙HiFi_C 浼樿儨閰嶆柟锛? * 鏈哄埗锛?4x64 鏋侀€熺函闊崇敾骞?+ MiniMaxH3SigmaShift(shift_video=12.0, shift_audio=3.0) + 30姝?res_multistep/simple + 妫氭劅EQ涓嶭UFS瑙勮寖
 * 杩愯鐜锛欴:\codex\node\node.exe锛堥浂澶栭儴渚濊禆锛? */
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import { execFileSync, spawnSync } from 'node:child_process';

const DEFAULT_BASE = 'http://127.0.0.1:8188';
const FFMPEG_CANDIDATES = [
  'D:\\CosyVoice\\.cache\\bin\\ffmpeg.exe',
  'D:\\MovedFromC\\Dot-dsh\\bili-whale\\bin\\ffmpeg.exe',
  'D:\\jijidown\\OrderEXE\\ffmpeg.exe',
  'D:\\oopz\\oopz\\ffmpeg.exe',
];
const FFMPEG = FFMPEG_CANDIDATES.find((p) => fs.existsSync(p)) || 'ffmpeg';
const CLIENT_ID = crypto.randomUUID();
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

function parseArgs(argv) {
  const opts = {};
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a.startsWith('--')) {
      const k = a.slice(2);
      const next = argv[i + 1];
      if (!next || next.startsWith('--')) opts[k] = true;
      else { opts[k] = next; i++; }
    }
  }
  return opts;
}

async function api(base, urlPath, options = {}) {
  const res = await fetch(base + urlPath, options);
  const text = await res.text();
  if (!res.ok) throw new Error(`HTTP ${res.status} ${urlPath}: ${text.slice(0, 600)}`);
  try { return JSON.parse(text); } catch { return text; }
}

async function uploadAudio(base, localPath) {
  if (!fs.existsSync(localPath)) throw new Error(`鍙傝€冨共澹颁笉瀛樺湪: ${localPath}`);
  const buf = fs.readFileSync(localPath);
  const hash = crypto.createHash('md5').update(buf).digest('hex').slice(0, 8);
  const ext = path.extname(localPath) || '.wav';
  const remoteName = `vo_ref_${hash}${ext}`;
  const form = new FormData();
  form.append('image', new Blob([buf], { type: 'audio/wav' }), remoteName);
  form.append('overwrite', 'true');
  form.append('type', 'input');
  const out = await api(base, '/upload/image', { method: 'POST', body: form });
  return out.name || remoteName;
}

function measureAudio(wavPath) {
  const r = spawnSync(FFMPEG, ['-hide_banner', '-i', wavPath, '-af', 'ebur128,volumedetect', '-f', 'null', '-'], { encoding: 'utf8' });
  const out = (r.stderr || '') + '\n' + (r.stdout || '');
  const sum = out.includes('Summary:') ? out.slice(out.lastIndexOf('Summary:')) : out;
  const lufs = parseFloat((sum.match(/I:\s*([-\d.]+)\s*LUFS/) || [])[1] || '-18');
  const maxDb = parseFloat((out.match(/max_volume:\s*([-\d.]+)\s*dB/) || [])[1] || '-3');
  return { lufs, maxDb };
}

function polishStudioVoice(rawWav, outMp3, targetLufs = -14.8) {
  const pre = rawWav + '.pre.wav';
  execFileSync(FFMPEG, [
    '-y', '-hide_banner', '-loglevel', 'error', '-i', rawWav,
    '-af', 'highpass=f=45,equalizer=f=130:t=q:w=0.9:g=1.2,equalizer=f=850:t=q:w=1.2:g=-1.2,highshelf=f=7500:g=1.2',
    '-acodec', 'pcm_s16le', '-ar', '48000', '-ac', '2', pre,
  ]);
  const m = measureAudio(pre);
  const gain = Math.max(-8, Math.min(8, targetLufs - m.lufs));
  const args = [
    '-y', '-hide_banner', '-loglevel', 'error', '-i', pre,
    '-af', `volume=${gain.toFixed(2)}dB,alimiter=limit=0.841:level=disabled:attack=5:release=50`,
  ];
  if (outMp3.toLowerCase().endsWith('.wav')) {
    args.push('-acodec', 'pcm_s16le', '-ar', '48000', '-ac', '2', outMp3);
  } else {
    args.push('-c:a', 'libmp3lame', '-b:a', '256k', outMp3);
  }
  execFileSync(FFMPEG, args);
  fs.unlinkSync(pre);
  return measureAudio(outMp3);
}

function buildHiFiPrompt({ text, lang = 'Chinese', timbre, delivery }) {
  const timbreDesc = timbre || 'deep, warm, velvety, chest-resonant broadcast vocal timbre and dignified stately cadence';
  const deliveryDesc = delivery || 'an unhurried, magnetic, authoritative broadcast documentary cadence with clear natural pauses';
  return `subject_definitions:
<Audio 1> is the voice-timbre and delivery reference for the narrator (S1), providing the ${timbreDesc}.

summary:
[audio reference] A static close-up inside a flagship soundproof mastering studio booth framing a Neumann U87 large-diaphragm condenser microphone while an off-screen narrator (S1), referencing strictly the vocal timbre and delivery of <Audio 1>, records an ultra-clean, uncompressed, studio-mastered voiceover.

retention_analysis:
<Audio 1>: reference - only the speaker's vocal timbre, pitch register, and phrasing cadence are transferred to the narrator (S1); no original words, background sounds, or compression artifacts are copied.

detailed_description:
The target video uses a minimalist, dark, live-action flagship broadcast recording studio style with soft warm lighting and total acoustic isolation.
[Shot 1] A static close-up frames a flagship Neumann U87 large-diaphragm condenser studio microphone with dual-layer pop filter inside an acoustically treated mastering booth. The camera remains completely still throughout the clip. Using the exact vocal timbre referenced from <Audio 1>, rendered with pristine crystal-clear 48kHz studio condenser microphone fidelity, lush warm low-end resonance, silky smooth midrange, airy natural high frequencies, and razor-sharp consonants, the narrator (S1) speaks in an off-screen voiceover with ${deliveryDesc}: <d>[${lang}] ${text}</d> After the final syllable finishes cleanly, the acoustically dead studio booth remains completely silent through the end of the clip.

overall_soundscape:
Dead-silent acoustically treated broadcast mastering booth stillness with ultra-clean, uncompressed close-mic flagship studio condenser vocal fidelity.

non_diegetic_music:
N/A`;
}

async function main() {
  const opts = parseArgs(process.argv.slice(2));
  if (opts.help || opts.h || !opts.ref || !opts.out || (!opts.text && !opts['text-file'])) {
    console.log(`浜戠 MiniMax H3 骞挎挱绾ч珮淇濈湡澹扮嚎鍏嬮殕鑴氭湰 (cloud_h3_vo.mjs)
鐢ㄦ硶: node cloud_h3_vo.mjs --ref <骞插０閿氱偣.wav> --text <鍙拌瘝> --sec <绉掓暟> --out <杈撳嚭.wav> [鍙€夊弬鏁癩
鍙€?
  --text-file <txt>     浠庢枃浠惰鍙栧彴璇?  --lang Chinese        璇█鏍囩锛堥粯璁?Chinese锛?  --timbre "..."        鍙傝€冮煶鑹茶嫳鏂囨弿杩?  --delivery "..."      鎯呯华涓庡仠椤胯妭濂忚嫳鏂囨弿杩?  --steps 30            閲囨牱姝ユ暟锛堥粯璁?30锛岄珮淇濈湡鎺ㄨ崘锛?  --seed <int>          闅忔満绉嶅瓙
  --audit-mp3 <mp3>     椤哄甫瀵煎嚭妫氭劅 EQ + -14.8 LUFS 瀹″惉绮句慨鐗?  --url <comfy_url>     瑕嗙洊浜戠 ComfyUI 鍦板潃`);
    process.exit(opts.help || opts.h ? 0 : 1);
  }

  const base = (opts.url || process.env.COMFY_URL || process.env.COMFY_BASE || DEFAULT_BASE).replace(/\/+$/, '');
  const text = opts['text-file'] ? fs.readFileSync(opts['text-file'], 'utf8').trim() : String(opts.text).trim();
  const sec = parseFloat(opts.sec || '6.5');
  const length = Math.max(48, Math.round(sec * 24));
  const steps = parseInt(opts.steps || '30', 10);
  const seed = parseInt(opts.seed || String(Math.floor(Math.random() * 1e9) + 1), 10);

  const refRemote = await uploadAudio(base, opts.ref);
  const prompt = buildHiFiPrompt({ text, lang: opts.lang || 'Chinese', timbre: opts.timbre, delivery: opts.delivery });

  const graph = {
    '1': { class_type: 'UNETLoader', inputs: { unet_name: 'minimax_h3_ref2va_pruned_int8_convrot.safetensors', weight_dtype: 'default' } },
    '2': { class_type: 'MiniMaxH3MemoryEfficientSageAttentionPatch', inputs: { model: ['1', 0] } },
    '20': { class_type: 'MiniMaxH3SigmaShift', inputs: { model: ['2', 0], shift_video: 12.0, shift_audio: 3.0 } },
    '3': { class_type: 'CLIPLoader', inputs: { clip_name: 'qwen3vl_32b_minimax_h3_int8_convrot.safetensors', type: 'minimax', device: 'default' } },
    '4': { class_type: 'VAELoader', inputs: { vae_name: 'minimax_h3_audio_vae_fp32.safetensors' } },
    '13': { class_type: 'LoadAudio', inputs: { audio: refRemote } },
    '5': {
      class_type: 'MiniMaxH3ReferenceToVideo',
      inputs: { clip: ['3', 0], prompt, width: 64, height: 64, length, ref_image_size: 'match', audio_vae: ['4', 0], 'ref_audios.ref_audio_1': ['13', 0] },
    },
    '6': { class_type: 'BasicGuider', inputs: { model: ['20', 0], conditioning: ['5', 0] } },
    '7': { class_type: 'KSamplerSelect', inputs: { sampler_name: 'res_multistep' } },
    '8': { class_type: 'BasicScheduler', inputs: { model: ['20', 0], scheduler: 'simple', steps, denoise: 1.0 } },
    '9': { class_type: 'RandomNoise', inputs: { noise_seed: seed } },
    '10': { class_type: 'SamplerCustomAdvanced', inputs: { noise: ['9', 0], guider: ['6', 0], sampler: ['7', 0], sigmas: ['8', 0], latent_image: ['5', 1] } },
    '11': { class_type: 'VAEDecodeAudio', inputs: { samples: ['10', 0], vae: ['4', 0] } },
    '12': { class_type: 'SaveAudio', inputs: { audio: ['11', 0], filename_prefix: opts.prefix || 'audio/CloudSkill_HiFiVO' } },
  };

  console.log(`[H3 HiFi VO] ref=${refRemote} | ${sec}s (${length}f) | steps=${steps} | seed=${seed}`);
  const pRes = await api(base, '/prompt', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ prompt: graph, client_id: CLIENT_ID, extra_data: {} }),
  });
  if (pRes.node_errors && Object.keys(pRes.node_errors).length) {
    throw new Error('node_errors: ' + JSON.stringify(pRes.node_errors));
  }

  let item = null;
  const t0 = Date.now();
  while (Date.now() - t0 < 12 * 60 * 1000) {
    const hist = await api(base, `/history/${pRes.prompt_id}`);
    if (hist && hist[pRes.prompt_id]) {
      item = hist[pRes.prompt_id];
      if (item.status?.status_str === 'error') throw new Error(JSON.stringify(item.status));
      break;
    }
    await sleep(2500);
  }
  if (!item) throw new Error('绛夊緟瓒呮椂');

  const outNode = item.outputs?.['12'];
  const aud = (outNode?.audio || outNode?.files || [])[0];
  if (!aud) throw new Error('鑺傜偣 #12 鏃犻煶棰戣緭鍑? ' + JSON.stringify(outNode));

  const params = new URLSearchParams({ filename: aud.filename, subfolder: aud.subfolder || '', type: aud.type || 'output' });
  const aRes = await fetch(`${base}/view?${params}`);
  fs.mkdirSync(path.dirname(path.resolve(opts.out)), { recursive: true });
  fs.writeFileSync(opts.out, Buffer.from(await aRes.arrayBuffer()));
  const rawM = measureAudio(opts.out);
  console.log(`[RAW SAVED] ${opts.out} | I=${rawM.lufs} LUFS | peak=${rawM.maxDb} dB | ${((Date.now() - t0) / 1000).toFixed(1)}s`);

  if (opts['audit-mp3']) {
    fs.mkdirSync(path.dirname(path.resolve(opts['audit-mp3'])), { recursive: true });
    const pm = polishStudioVoice(opts.out, opts['audit-mp3']);
    console.log(`[POLISHED] ${opts['audit-mp3']} | I=${pm.lufs} LUFS | peak=${pm.maxDb} dB`);
  }
}

main().catch((e) => {
  console.error('[ERROR]', e.message);
  process.exit(1);
});
