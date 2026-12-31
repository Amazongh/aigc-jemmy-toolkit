/**
 * Lightweight zero-dependency EN -> ZH-CN translator for Mind Radar.
 *
 * Strategy (direct China-accessible endpoints first, zero proxy traffic):
 *   1. Bing Translator CN (cn.bing.com/ttranslatev3) — high technical accuracy,
 *      natively preserves inline code spans and paragraph structure.
 *   2. Youdao Mobile (m.youdao.com/translate) — fast direct fallback with
 *      code-span / path placeholder protection.
 *   3. MyMemory (api.mymemory.translated.net) — secondary JSON fallback.
 *
 * Includes in-memory LRU + persistent disk cache and in-flight deduplication.
 */
import { createHash } from 'node:crypto';
import { existsSync, mkdirSync, readFileSync, renameSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

const UA =
  'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36';

const MAX_CACHE_ENTRIES = 1600;
const MAX_CONCURRENT = 3;

function resolveCacheFile() {
  const baseDir =
    process.env.ANTIGRAVITY_EXECUTABLE_DATA_DIR ||
    join(tmpdir(), 'mind-radar-cache');
  try {
    mkdirSync(baseDir, { recursive: true });
    return join(baseDir, 'translations-zh-v1.json');
  } catch {
    const fallback = join(tmpdir(), 'mind-radar-cache');
    try { mkdirSync(fallback, { recursive: true }); } catch {}
    return join(fallback, 'translations-zh-v1.json');
  }
}

const CACHE_FILE = resolveCacheFile();
const memCache = new Map(); // hash -> { zh: string, engine: string, at: number }
const inflight = new Map(); // hash -> Promise<{ ok, zh, engine, cached }>
let saveTimer = null;

function loadDiskCache() {
  try {
    if (!existsSync(CACHE_FILE)) return;
    const raw = JSON.parse(readFileSync(CACHE_FILE, 'utf-8'));
    if (!raw || typeof raw !== 'object' || !Array.isArray(raw.entries)) return;
    for (const entry of raw.entries.slice(-MAX_CACHE_ENTRIES)) {
      if (entry && typeof entry.k === 'string' && typeof entry.v === 'string') {
        memCache.set(entry.k, { zh: entry.v, engine: entry.e || 'cache', at: entry.t || 0 });
      }
    }
  } catch {
    // Ignore corrupted cache file; it will be rebuilt cleanly.
  }
}

function scheduleDiskSave() {
  if (saveTimer) return;
  saveTimer = setTimeout(() => {
    saveTimer = null;
    try {
      const entries = [];
      for (const [k, val] of memCache.entries()) {
        entries.push({ k, v: val.zh, e: val.engine, t: val.at });
      }
      const trimmed = entries.slice(-MAX_CACHE_ENTRIES);
      const tmpPath = `${CACHE_FILE}.${process.pid}.tmp`;
      writeFileSync(tmpPath, JSON.stringify({ version: 1, entries: trimmed }), 'utf-8');
      renameSync(tmpPath, CACHE_FILE);
    } catch {
      // Best-effort persistence.
    }
  }, 1500);
  if (typeof saveTimer.unref === 'function') saveTimer.unref();
}

loadDiskCache();

export function hashText(text) {
  return createHash('sha1').update(String(text || '')).digest('hex').slice(0, 16);
}

/**
 * Determine whether text needs English -> Chinese translation.
 * Skips text that is already predominantly Chinese or pure code/paths.
 */
export function needsTranslation(text) {
  if (typeof text !== 'string') return false;
  const trimmed = text.trim();
  if (trimmed.length < 4) return false;

  // Strip fenced code blocks, inline code, URLs, and file paths when sampling prose language
  const prose = trimmed
    .replace(/```[\s\S]*?```/g, ' ')
    .replace(/`[^`\n]+`/g, ' ')
    .replace(/https?:\/\/\S+/gi, ' ')
    .replace(/[A-Za-z]:\\[^\s]+/g, ' ')
    .replace(/(?:\/[\w.-]+){2,}/g, ' ');

  const latinMatches = prose.match(/[A-Za-z]{2,}/g) || [];
  const latinChars = latinMatches.reduce((acc, w) => acc + w.length, 0);
  if (latinChars < 8) return false;

  const cjkCount = (prose.match(/[\u4e00-\u9fff]/g) || []).length;
  // Already predominantly Chinese (e.g., Chinese sentences with a few English tech nouns)
  if (cjkCount > 0 && cjkCount / (cjkCount + latinChars / 4) >= 0.62) {
    return false;
  }
  return true;
}

export function peekTranslation(text) {
  if (typeof text !== 'string' || !text.trim()) return null;
  if (!needsTranslation(text)) return text;
  const hit = memCache.get(hashText(text));
  return hit ? hit.zh : null;
}

function setCached(hash, zh, engine) {
  if (memCache.has(hash)) memCache.delete(hash);
  memCache.set(hash, { zh, engine, at: Date.now() });
  while (memCache.size > MAX_CACHE_ENTRIES) {
    const oldest = memCache.keys().next().value;
    memCache.delete(oldest);
  }
  scheduleDiskSave();
}

// Simple concurrency limiter for upstream translation HTTP calls
let activeJobs = 0;
const waitQueue = [];

function runLimited(fn) {
  return new Promise((resolve, reject) => {
    const run = async () => {
      activeJobs++;
      try {
        resolve(await fn());
      } catch (err) {
        reject(err);
      } finally {
        activeJobs--;
        const next = waitQueue.shift();
        if (next) next();
      }
    };
    if (activeJobs < MAX_CONCURRENT) {
      run();
    } else {
      waitQueue.push(run);
    }
  });
}

// Split long text into natural chunks <= maxLen, preserving exact separators
function splitIntoChunks(text, maxLen = 850) {
  if (text.length <= maxLen) return [{ text, sep: '' }];
  const chunks = [];
  const paragraphs = text.split(/(\n\n+)/);
  let buf = '';

  const flush = (sep = '') => {
    if (buf) {
      chunks.push({ text: buf, sep });
      buf = '';
    } else if (sep && chunks.length > 0) {
      chunks[chunks.length - 1].sep += sep;
    }
  };

  for (let i = 0; i < paragraphs.length; i++) {
    const part = paragraphs[i];
    if (/^\n+$/.test(part)) {
      flush(part);
      continue;
    }
    if (part.length <= maxLen) {
      if (buf && buf.length + part.length > maxLen) {
        flush('\n');
      }
      buf += part;
      continue;
    }
    // Split oversized paragraph by line or sentence boundary
    flush('');
    const sentences = part.match(/[^.!?\n]+[.!?\n]*\s*/g) || [part];
    for (const s of sentences) {
      if (s.length > maxLen) {
        flush('');
        for (let k = 0; k < s.length; k += maxLen) {
          chunks.push({ text: s.slice(k, k + maxLen), sep: '' });
        }
      } else if (buf.length + s.length > maxLen) {
        flush('');
        buf = s;
      } else {
        buf += s;
      }
    }
  }
  flush('');
  return chunks;
}

// Protect fenced code blocks, inline code, URLs, and Windows/POSIX paths for fallback engines
function protectTokens(text) {
  const saved = [];
  const mask = (m) => {
    const idx = saved.push(m) - 1;
    return `ZZCODE${idx}ZZ`;
  };
  const masked = text
    .replace(/```[\s\S]*?```/g, mask)
    .replace(/`[^`\n]+`/g, mask)
    .replace(/https?:\/\/[^\s)]+/gi, mask)
    .replace(/[A-Za-z]:\\[^\s"'`<>|]+/g, mask)
    .replace(/\b[\w-]+\.(?:mjs|cjs|js|ts|tsx|jsx|json|jsonl|css|html|md|py|ps1|sh|yaml|yml|svg|png|mp4|log)\b/gi, mask);
  return { masked, saved };
}

function restoreTokens(text, saved) {
  if (!saved.length) return text;
  return text.replace(/ZZ\s*CODE\s*(\d+)\s*ZZ/gi, (full, idxStr) => {
    const idx = Number(idxStr);
    return Number.isInteger(idx) && idx < saved.length ? saved[idx] : full;
  });
}

function decodeHtmlEntities(str) {
  return str
    .replace(/&amp;/g, '&')
    .replace(/&lt;/g, '<')
    .replace(/&gt;/g, '>')
    .replace(/&quot;/g, '"')
    .replace(/&#39;/g, "'")
    .replace(/&nbsp;/g, ' ');
}

// ---------------- Engine 1: Bing Translator CN (Direct, Zero Proxy) ----------------
let bingSession = null; // { ig, iid, key, token, cookies, expiresAt, seq }
let bingSessionPromise = null;

async function getBingSession(forceRefresh = false) {
  const now = Date.now();
  if (!forceRefresh && bingSession && now < bingSession.expiresAt - 60_000) {
    return bingSession;
  }
  if (!forceRefresh && bingSessionPromise) {
    return bingSessionPromise;
  }
  bingSessionPromise = (async () => {
    try {
      const res = await fetch('https://cn.bing.com/translator', {
        headers: { 'User-Agent': UA, 'Accept-Language': 'zh-CN,zh;q=0.9,en;q=0.8' },
        signal: AbortSignal.timeout(7000),
      });
      if (!res.ok) throw new Error(`Bing init HTTP ${res.status}`);
      const setCookies = typeof res.headers.getSetCookie === 'function' ? res.headers.getSetCookie() : [];
      const cookies = setCookies.map((c) => c.split(';')[0]).join('; ');
      const html = await res.text();
      const ig = (html.match(/IG:"([^"]+)"/) || [])[1];
      const paramsM = html.match(/params_AbusePreventionHelper\s*=\s*\[(\d+),"([^"]+)",(\d+)\]/);
      const iidM = html.match(/data-iid="([^"]+)"/);
      if (!ig || !paramsM) throw new Error('Bing token parse failed');
      const ttl = Math.min(Number(paramsM[3]) || 1800_000, 3000_000);
      bingSession = {
        ig,
        iid: iidM?.[1] || 'translator.5023',
        key: paramsM[1],
        token: paramsM[2],
        cookies,
        expiresAt: Date.now() + ttl,
        seq: 1,
      };
      return bingSession;
    } finally {
      bingSessionPromise = null;
    }
  })();
  return bingSessionPromise;
}

async function bingTranslateChunk(chunk, retry = true) {
  const sess = await getBingSession(false);
  const seq = sess.seq++;
  const url =
    `https://cn.bing.com/ttranslatev3?isVertical=1` +
    `&IG=${encodeURIComponent(sess.ig)}` +
    `&IID=${encodeURIComponent(sess.iid)}.${seq}`;
  const body =
    `&fromLang=auto-detect` +
    `&text=${encodeURIComponent(chunk)}` +
    `&to=zh-Hans` +
    `&token=${encodeURIComponent(sess.token)}` +
    `&key=${encodeURIComponent(sess.key)}`;

  const res = await fetch(url, {
    method: 'POST',
    headers: {
      'Content-Type': 'application/x-www-form-urlencoded',
      'User-Agent': UA,
      'Referer': 'https://cn.bing.com/translator',
      'Origin': 'https://cn.bing.com',
      ...(sess.cookies ? { Cookie: sess.cookies } : {}),
    },
    body,
    signal: AbortSignal.timeout(8000),
  });

  if (!res.ok) {
    if (retry) {
      bingSession = null;
      await getBingSession(true);
      return bingTranslateChunk(chunk, false);
    }
    throw new Error(`Bing HTTP ${res.status}`);
  }

  const json = await res.json();
  const translated = json?.[0]?.translations?.[0]?.text;
  if (typeof translated === 'string' && translated.length > 0) {
    return translated;
  }
  if (retry) {
    bingSession = null;
    await getBingSession(true);
    return bingTranslateChunk(chunk, false);
  }
  throw new Error(`Bing unexpected payload: ${JSON.stringify(json).slice(0, 120)}`);
}

async function translateViaBing(text) {
  const chunks = splitIntoChunks(text, 850);
  const out = [];
  for (const c of chunks) {
    const tr = c.text.trim() ? await bingTranslateChunk(c.text) : c.text;
    out.push(tr + c.sep);
  }
  return out.join('');
}

// ---------------- Engine 2: Youdao Mobile (Direct Fallback) ----------------
async function youdaoTranslateChunk(chunk) {
  const { masked, saved } = protectTokens(chunk);
  const res = await fetch('https://m.youdao.com/translate', {
    method: 'POST',
    headers: {
      'Content-Type': 'application/x-www-form-urlencoded',
      'User-Agent': UA,
    },
    body: `inputtext=${encodeURIComponent(masked)}&type=EN2ZH_CN`,
    signal: AbortSignal.timeout(6000),
  });
  if (!res.ok) throw new Error(`Youdao HTTP ${res.status}`);
  const html = await res.text();
  const ulMatch = html.match(/<ul id="translateResult">([\s\S]*?)<\/ul>/i);
  if (!ulMatch) throw new Error('Youdao parse failed');
  const lines = [...ulMatch[1].matchAll(/<li>([\s\S]*?)<\/li>/gi)].map((m) =>
    decodeHtmlEntities(m[1].replace(/<[^>]+>/g, '').trim())
  );
  const joined = lines.join('\n').trim();
  if (!joined) throw new Error('Youdao empty output');
  return restoreTokens(joined, saved);
}

async function translateViaYoudao(text) {
  const chunks = splitIntoChunks(text, 750);
  const out = [];
  for (const c of chunks) {
    const tr = c.text.trim() ? await youdaoTranslateChunk(c.text) : c.text;
    out.push(tr + c.sep);
  }
  return out.join('');
}

// ---------------- Engine 3: MyMemory (Secondary Direct Fallback) ----------------
async function translateViaMyMemory(text) {
  const chunks = splitIntoChunks(text, 420);
  const out = [];
  for (const c of chunks) {
    if (!c.text.trim()) {
      out.push(c.text + c.sep);
      continue;
    }
    const { masked, saved } = protectTokens(c.text);
    const url = `https://api.mymemory.translated.net/get?q=${encodeURIComponent(masked)}&langpair=en|zh-CN`;
    const res = await fetch(url, { signal: AbortSignal.timeout(7000) });
    if (!res.ok) throw new Error(`MyMemory HTTP ${res.status}`);
    const json = await res.json();
    const tr = json?.responseData?.translatedText;
    if (typeof tr !== 'string' || !tr.trim() || /MYMEMORY WARNING/i.test(tr)) {
      throw new Error('MyMemory invalid output');
    }
    out.push(restoreTokens(tr.trim(), saved) + c.sep);
  }
  return out.join('');
}

/**
 * Translate a single English text block to Simplified Chinese.
 * Returns { ok, zh, engine, cached }.
 */
export async function translateToZh(text) {
  if (typeof text !== 'string' || !text.trim()) {
    return { ok: true, zh: text || '', engine: 'skip', cached: true };
  }
  if (!needsTranslation(text)) {
    return { ok: true, zh: text, engine: 'skip', cached: true };
  }

  const hash = hashText(text);
  const hit = memCache.get(hash);
  if (hit) {
    return { ok: true, zh: hit.zh, engine: hit.engine, cached: true };
  }

  if (inflight.has(hash)) {
    return inflight.get(hash);
  }

  const promise = runLimited(async () => {
    const engines = [
      ['bing', translateViaBing],
      ['youdao', translateViaYoudao],
      ['mymemory', translateViaMyMemory],
    ];
    for (const [name, fn] of engines) {
      try {
        const zh = (await fn(text)).trim();
        if (zh) {
          setCached(hash, zh, name);
          return { ok: true, zh, engine: name, cached: false };
        }
      } catch {
        // Fall through to next translation engine.
      }
    }
    return { ok: false, zh: text, engine: 'none', cached: false };
  }).finally(() => {
    inflight.delete(hash);
  });

  inflight.set(hash, promise);
  return promise;
}

/**
 * Batch translate an array of { key, text } items (up to 16 per request).
 * Returns map: { [key]: { ok, zh, engine, cached } }.
 */
export async function translateBatch(items) {
  const list = Array.isArray(items) ? items.slice(0, 16) : [];
  const results = {};
  await Promise.all(
    list.map(async (item) => {
      if (!item || typeof item.key !== 'string' || typeof item.text !== 'string') return;
      results[item.key] = await translateToZh(item.text);
    })
  );
  return results;
}
