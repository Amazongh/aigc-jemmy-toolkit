/**
 * Generate clean, gentle, original 44.1kHz 16-bit PCM WAV sound effects for Jemmy Widget 2.0.
 * Includes: poke.wav, pet.wav, done.wav, eat.wav, shy.wav, timer.wav
 */
import { mkdirSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const __dirname = dirname(fileURLToPath(import.meta.url));
const outDir = join(__dirname, '..', 'assets', 'sounds');
mkdirSync(outDir, { recursive: true });

const SAMPLE_RATE = 44100;

function writeWav(filePath, samples) {
  const numSamples = samples.length;
  const dataSize = numSamples * 2;
  const buf = Buffer.alloc(44 + dataSize);

  buf.write('RIFF', 0);
  buf.writeUInt32LE(36 + dataSize, 4);
  buf.write('WAVE', 8);
  buf.write('fmt ', 12);
  buf.writeUInt32LE(16, 16);
  buf.writeUInt16LE(1, 20);
  buf.writeUInt16LE(1, 22);
  buf.writeUInt32LE(SAMPLE_RATE, 24);
  buf.writeUInt32LE(SAMPLE_RATE * 2, 28);
  buf.writeUInt16LE(2, 32);
  buf.writeUInt16LE(16, 34);
  buf.write('data', 36);
  buf.writeUInt32LE(dataSize, 40);

  for (let i = 0; i < numSamples; i++) {
    const clamped = Math.max(-1, Math.min(1, samples[i]));
    buf.writeInt16LE(Math.round(clamped * 32767), 44 + i * 2);
  }
  writeFileSync(filePath, buf);
}

// 1. poke.wav — cute soft Q-bounce bubble pop
function makePoke() {
  const dur = 0.125;
  const len = Math.floor(SAMPLE_RATE * dur);
  const out = new Float32Array(len);
  let phase = 0;
  for (let i = 0; i < len; i++) {
    const t = i / SAMPLE_RATE;
    const u = t / dur;
    const freq = 380 + 440 * Math.sin(Math.min(1, u * 1.15) * Math.PI * 0.65);
    phase += (2 * Math.PI * freq) / SAMPLE_RATE;
    const env = Math.min(1, t / 0.008) * Math.exp(-t * 24);
    out[i] = (Math.sin(phase) * 0.78 + Math.sin(phase * 2) * 0.14) * env * 0.55;
  }
  return out;
}

// 2. pet.wav — cheerful cute headpat dual-sparkle chime
function makePet() {
  const dur = 0.34;
  const len = Math.floor(SAMPLE_RATE * dur);
  const out = new Float32Array(len);
  const notes = [
    { start: 0.0, freq: 880.0, amp: 0.36, decay: 12 },
    { start: 0.075, freq: 1318.5, amp: 0.40, decay: 10 },
    { start: 0.14, freq: 1760.0, amp: 0.22, decay: 11 },
  ];
  for (let i = 0; i < len; i++) {
    const t = i / SAMPLE_RATE;
    let sum = 0;
    for (const n of notes) {
      if (t < n.start) continue;
      const lt = t - n.start;
      const env = Math.min(1, lt / 0.006) * Math.exp(-lt * n.decay);
      sum += (Math.sin(2 * Math.PI * n.freq * lt) + 0.22 * Math.sin(4 * Math.PI * n.freq * lt)) * env * n.amp;
    }
    out[i] = sum * 0.65;
  }
  return out;
}

// 3. done.wav — warm celesta/wind-chime completion triad
function makeDone() {
  const dur = 0.68;
  const len = Math.floor(SAMPLE_RATE * dur);
  const out = new Float32Array(len);
  const notes = [
    { start: 0.00, freq: 523.25, amp: 0.30, decay: 7.5 },
    { start: 0.07, freq: 659.25, amp: 0.32, decay: 7.2 },
    { start: 0.14, freq: 783.99, amp: 0.34, decay: 6.8 },
    { start: 0.22, freq: 1046.50, amp: 0.38, decay: 5.5 },
  ];
  for (let i = 0; i < len; i++) {
    const t = i / SAMPLE_RATE;
    let sum = 0;
    for (const n of notes) {
      if (t < n.start) continue;
      const lt = t - n.start;
      const env = Math.min(1, lt / 0.008) * Math.exp(-lt * n.decay);
      const bell =
        Math.sin(2 * Math.PI * n.freq * lt) * 0.78 +
        Math.sin(2 * Math.PI * n.freq * 2.0 * lt) * 0.16 * Math.exp(-lt * 10) +
        Math.sin(2 * Math.PI * n.freq * 3.0 * lt) * 0.06 * Math.exp(-lt * 16);
      sum += bell * env * n.amp;
    }
    out[i] = sum * 0.72;
  }
  return out;
}

// 4. eat.wav — adorable nibble-nibble + happy sparkle reward (feeding dried fish!)
function makeEat() {
  const dur = 0.48;
  const len = Math.floor(SAMPLE_RATE * dur);
  const out = new Float32Array(len);
  const pops = [
    { start: 0.00, f0: 520, f1: 760, amp: 0.34 },
    { start: 0.11, f0: 620, f1: 920, amp: 0.36 },
    { start: 0.23, f0: 987.77, f1: 1318.5, amp: 0.42 },
  ];
  for (let i = 0; i < len; i++) {
    const t = i / SAMPLE_RATE;
    let sum = 0;
    for (const p of pops) {
      if (t < p.start) continue;
      const lt = t - p.start;
      const freq = p.f0 + (p.f1 - p.f0) * Math.min(1, lt / 0.08);
      const env = Math.min(1, lt / 0.005) * Math.exp(-lt * 16);
      sum += (Math.sin(2 * Math.PI * freq * lt) * 0.8 + Math.sin(4 * Math.PI * freq * lt) * 0.2) * env * p.amp;
    }
    out[i] = sum * 0.72;
  }
  return out;
}

// 5. shy.wav — cute flustered bouncy double-squeak ("waa~!")
function makeShy() {
  const dur = 0.30;
  const len = Math.floor(SAMPLE_RATE * dur);
  const out = new Float32Array(len);
  let ph1 = 0, ph2 = 0;
  for (let i = 0; i < len; i++) {
    const t = i / SAMPLE_RATE;
    let sig = 0;
    if (t < 0.12) {
      const f = 560 + 260 * (t / 0.12);
      ph1 += (2 * Math.PI * f) / SAMPLE_RATE;
      sig += Math.sin(ph1) * Math.min(1, t / 0.006) * Math.exp(-t * 20) * 0.45;
    }
    if (t >= 0.10) {
      const lt = t - 0.10;
      const f = 820 - 180 * Math.min(1, lt / 0.15);
      ph2 += (2 * Math.PI * f) / SAMPLE_RATE;
      sig += (Math.sin(ph2) * 0.8 + Math.sin(ph2 * 2) * 0.18) * Math.min(1, lt / 0.006) * Math.exp(-lt * 15) * 0.48;
    }
    out[i] = sig * 0.7;
  }
  return out;
}

// 6. timer.wav — cozy gentle focus-timer completion chime (2-phrase bright melody)
function makeTimer() {
  const dur = 0.92;
  const len = Math.floor(SAMPLE_RATE * dur);
  const out = new Float32Array(len);
  const notes = [
    { start: 0.00, freq: 659.25, amp: 0.32, decay: 8.0 },  // E5
    { start: 0.11, freq: 783.99, amp: 0.32, decay: 8.0 },  // G5
    { start: 0.22, freq: 1046.50, amp: 0.36, decay: 6.5 }, // C6
    { start: 0.42, freq: 783.99, amp: 0.30, decay: 7.5 },  // G5
    { start: 0.54, freq: 1046.50, amp: 0.38, decay: 5.0 }, // C6
    { start: 0.66, freq: 1318.51, amp: 0.34, decay: 4.5 }, // E6
  ];
  for (let i = 0; i < len; i++) {
    const t = i / SAMPLE_RATE;
    let sum = 0;
    for (const n of notes) {
      if (t < n.start) continue;
      const lt = t - n.start;
      const env = Math.min(1, lt / 0.008) * Math.exp(-lt * n.decay);
      sum += (Math.sin(2 * Math.PI * n.freq * lt) * 0.8 + Math.sin(4 * Math.PI * n.freq * lt) * 0.15 * Math.exp(-lt * 9)) * env * n.amp;
    }
    out[i] = sum * 0.72;
  }
  return out;
}

for (const [name, fn] of [
  ['poke.wav', makePoke],
  ['pet.wav', makePet],
  ['done.wav', makeDone],
  ['eat.wav', makeEat],
  ['shy.wav', makeShy],
  ['timer.wav', makeTimer],
]) {
  const p = join(outDir, name);
  try {
    writeWav(p, fn());
    console.log('Wrote:', name);
  } catch (e) {
    console.log('Skipped locked existing file:', name);
  }
}
