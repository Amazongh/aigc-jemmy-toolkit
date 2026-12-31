/**
 * Mind Radar (思维与工作透视镜) Sidecar Backend.
 * 100% Read-only live inspector for Antigravity conversation transcripts & tasks.
 */
import { createHash } from 'node:crypto';
import { existsSync, readFileSync, readdirSync, realpathSync, statSync } from 'node:fs';
import { homedir } from 'node:os';
import { basename, dirname, isAbsolute, join, resolve as resolvePath, sep } from 'node:path';
import { fileURLToPath } from 'node:url';
import { SidecarApp, Response } from 'sidecar_sdk';
import {
  hashText,
  needsTranslation,
  peekTranslation,
  translateBatch,
} from './translator.mjs';

const __dirname = dirname(fileURLToPath(import.meta.url));
const ID_RE = /^[0-9a-f-]{8,}$/i;

const STATIC = {
  '/styles.css': ['styles.css', 'text/css; charset=utf-8'],
  '/app.js': ['app.js', 'application/javascript; charset=utf-8'],
};

function safeReaddir(p) {
  try { return readdirSync(p); } catch { return []; }
}

function safeStat(p) {
  try { return statSync(p); } catch { return null; }
}

function sidecarAppDataDir() {
  const raw = process.env.ANTIGRAVITY_SIDECAR_APP_DATA_DIR;
  if (!raw) return null;
  if (raw.trim() !== raw || /[\0,;]/.test(raw) || !isAbsolute(raw)) return '';
  const rest = /^[A-Za-z]:[\\/]/.test(raw) ? raw.slice(2) : raw;
  return rest.includes(':') ? '' : resolvePath(raw);
}

let appDataCache = { key: '', at: 0, dirs: [] };
function findAppDataDirs() {
  const now = Date.now();
  const key = `${process.env.ANTIGRAVITY_SIDECAR_APP_DATA_DIR || ''}\0${process.env.ANTIGRAVITY_EXECUTABLE_DATA_DIR || ''}`;
  if (appDataCache.key === key && now - appDataCache.at < 3000 && appDataCache.dirs.length) {
    return appDataCache.dirs;
  }
  const override = sidecarAppDataDir();
  let dirs = [];
  if (override !== null) {
    dirs = override && existsSync(join(override, 'brain')) ? [override] : [];
  } else if (process.env.ANTIGRAVITY_EXECUTABLE_DATA_DIR) {
    let d = process.env.ANTIGRAVITY_EXECUTABLE_DATA_DIR;
    for (; d !== dirname(d); d = dirname(d)) {
      if (basename(d) === 'sidecar_data') {
        const candidate = dirname(d);
        if (existsSync(join(candidate, 'brain'))) dirs = [candidate];
        break;
      }
    }
  }
  if (!dirs.length) {
    const root = join(homedir(), '.gemini');
    dirs = safeReaddir(root)
      .sort()
      .map((n) => join(root, n))
      .filter((c) => existsSync(join(c, 'brain')));
  }
  if (dirs.length) appDataCache = { key, at: now, dirs };
  return dirs;
}

function locateConvDir(convId) {
  if (!convId || !ID_RE.test(convId)) return null;
  for (const appData of findAppDataDirs()) {
    const root = resolvePath(appData, 'brain');
    const dir = resolvePath(root, convId);
    if (dir.startsWith(root.endsWith(sep) ? root : root + sep) && existsSync(dir)) {
      return { appData, convDir: dir };
    }
  }
  return null;
}

// Optional Language Server title cache (best-effort, falls back gracefully to transcript parsing)
let lsTitleCache = { at: 0, map: new Map() };
async function refreshLsTitles() {
  const now = Date.now();
  if (now - lsTitleCache.at < 4000) return lsTitleCache.map;
  lsTitleCache.at = now;
  const addr = process.env.ANTIGRAVITY_LS_ADDRESS;
  const token = process.env.ANTIGRAVITY_CSRF_TOKEN;
  if (!addr || !token) return lsTitleCache.map;
  try {
    const res = await fetch(`http://${addr}/product.v1.ConversationService/ListConversations`, {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        'Connect-Protocol-Version': '1',
        'x-antigravity-csrf-token': token,
      },
      body: JSON.stringify({ pageSize: 40, includeArchived: false }),
      signal: AbortSignal.timeout(1200),
    });
    if (res.ok) {
      const json = await res.json();
      const next = new Map();
      for (const c of json.conversations || []) {
        if (c?.id) {
          next.set(c.id, {
            title: c.annotations?.title || c.state?.summary || '',
            runState: c.state?.runState || '',
            updateTime: c.state?.updateTime || '',
          });
        }
      }
      if (next.size) lsTitleCache.map = next;
    }
  } catch {
    // Ignore when LS env vars are absent in sidecar sandbox; local transcript fallback handles everything.
  }
  return lsTitleCache.map;
}

function cleanArgVal(v) {
  if (typeof v !== 'string') return v;
  let s = v.trim();
  if (s.length >= 2 && s.startsWith('"') && s.endsWith('"')) {
    try { s = JSON.parse(s); } catch { s = s.slice(1, -1); }
  }
  return s;
}

function cleanArgs(args) {
  if (!args || typeof args !== 'object') return {};
  if (Array.isArray(args)) return args.map(cleanArgVal);
  const out = {};
  for (const [k, v] of Object.entries(args)) {
    if (typeof v === 'string') {
      const trimmed = v.trim();
      if ((trimmed.startsWith('[') && trimmed.endsWith(']')) || (trimmed.startsWith('{') && trimmed.endsWith('}'))) {
        try { out[k] = JSON.parse(trimmed); continue; } catch {}
      }
      out[k] = cleanArgVal(v);
    } else {
      out[k] = v;
    }
  }
  return out;
}

function extractUserPrompt(raw) {
  if (typeof raw !== 'string') return '';
  const m = /<USER_REQUEST>\s*([\s\S]*?)\s*<\/USER_REQUEST>/i.exec(raw);
  const text = (m ? m[1] : raw).replace(/<ADDITIONAL_METADATA>[\s\S]*$/i, '').trim();
  return text;
}

function humanModelName(m) {
  if (!m || typeof m !== 'string') return '';
  return m
    .replace(/^gemini-(\d+)-([a-z]+)-([a-z]+)$/i, (_, v, code, tier) =>
      `Gemini ${v} ${code[0].toUpperCase() + code.slice(1)} (${tier[0].toUpperCase() + tier.slice(1)})`)
    .replace(/-/g, ' ');
}

function parseGenericTiming(content) {
  if (typeof content !== 'string') return { durationMs: null, body: '' };
  const cMatch = /^Created At:\s*([^\r\n]+)\r?\n(?:Completed At:\s*([^\r\n]+)\r?\n)?([\s\S]*)$/.exec(content);
  if (!cMatch) return { durationMs: null, body: content.trim() };
  const t1 = Date.parse(cMatch[1]);
  const t2 = cMatch[2] ? Date.parse(cMatch[2]) : NaN;
  const durationMs = Number.isFinite(t1) && Number.isFinite(t2) && t2 >= t1 ? (t2 - t1) : null;
  return { durationMs, body: (cMatch[3] || '').trim() };
}

function shortBaseName(p) {
  if (typeof p !== 'string' || !p) return '';
  const norm = p.replace(/\\/g, '/').replace(/\/+$/, '');
  const parts = norm.split('/');
  return parts[parts.length - 1] || p;
}

function localizeToolPreview(text) {
  if (!text) return '';
  return text
    .replace(/^Command exited with code (-?\d+)\./m, '命令已退出（退出码 $1）。')
    .replace(/^Command output:/m, '命令输出：')
    .replace(/^Tool is running as a background task with task id:/m, '后台任务运行中，任务 ID：');
}

function summarizeToolCall(name, args) {
  const a = cleanArgs(args);
  switch (name) {
    case 'run_command': {
      const summary = String(a.toolSummary || '').trim();
      return {
        category: 'cmd',
        badge: '终端执行',
        title: summary || String(a.CommandLine || '').slice(0, 48) || '执行命令',
        translatableTitle: Boolean(summary),
        subtitle: String(a.CommandLine || '').replace(/\s+/g, ' ').slice(0, 120),
      };
    }
    case 'read_file':
      return {
        category: 'read',
        badge: '读取文件',
        title: shortBaseName(String(a.Path || '')) || '读取文件',
        translatableTitle: false,
        subtitle: String(a.Path || ''),
      };
    case 'write_file':
      return {
        category: 'write',
        badge: '创建/写入',
        title: shortBaseName(String(a.Path || '')) || '写入文件',
        translatableTitle: false,
        subtitle: String(a.Path || ''),
      };
    case 'edit_file':
      return {
        category: 'write',
        badge: '修改文件',
        title: shortBaseName(String(a.Path || '')) || '编辑文件',
        translatableTitle: false,
        subtitle: String(a.Path || ''),
      };
    case 'invoke_subagent':
      return {
        category: 'agent',
        badge: `子分身 · ${a.TypeName || 'agent'}`,
        title: String(a.Role || a.TypeName || '启动子智能体'),
        translatableTitle: Boolean(a.Role),
        subtitle: String(a.Prompt || '').replace(/\s+/g, ' ').slice(0, 110),
      };
    case 'send_message':
      return {
        category: 'agent',
        badge: '智能体通信',
        title: `发消息 -> ${String(a.Recipient || '').slice(0, 8)}`,
        translatableTitle: false,
        subtitle: String(a.Message || '').replace(/\s+/g, ' ').slice(0, 100),
      };
    case 'search_web':
      return {
        category: 'web',
        badge: '网页检索',
        title: String(a.query || '搜索网页'),
        translatableTitle: false,
        subtitle: a.domain ? `限定域名: ${a.domain}` : '',
      };
    case 'update_focus':
      return {
        category: 'meta',
        badge: '更新焦点',
        title: String(a.focus || ''),
        translatableTitle: true,
        subtitle: '',
      };
    case 'update_steps':
      return {
        category: 'meta',
        badge: '更新步骤表',
        title: Array.isArray(a.steps) ? `同步 ${a.steps.length} 个执行步骤` : '更新步骤清单',
        translatableTitle: false,
        subtitle: '',
      };
    default:
      return {
        category: 'tool',
        badge: '调用工具',
        title: name || 'unknown_tool',
        translatableTitle: false,
        subtitle: JSON.stringify(a).slice(0, 100),
      };
  }
}

// Per-conversation parsed cache keyed by file size + mtimeMs
const parseCache = new Map();

function parseConversationSnapshot(convId, appData, convDir, lsInfo) {
  const transcriptPath = join(convDir, '.system_generated', 'logs', 'transcript.jsonl');
  const tasksDir = join(convDir, '.system_generated', 'tasks');
  const artifactsFiles = safeReaddir(convDir).filter((n) => !n.startsWith('.') && n !== 'scratch' && n !== 'browser_sandbox');

  const st = safeStat(transcriptPath);
  const taskNames = safeReaddir(tasksDir).filter((f) => f.endsWith('.log'));
  const tasksSig = taskNames.map((f) => {
    const tst = safeStat(join(tasksDir, f));
    return tst ? `${f}:${tst.size}:${Math.floor(tst.mtimeMs)}` : f;
  }).join('|');

  const rawEtag = `${st ? `${st.size}:${Math.floor(st.mtimeMs)}` : 'empty'}|${tasksSig}|${lsInfo?.runState || ''}|${lsInfo?.title || ''}`;
  const etag = createHash('sha1').update(rawEtag).digest('hex').slice(0, 20);

  const cached = parseCache.get(convId);
  if (cached && cached.etag === etag) return cached.data;

  let lines = [];
  if (st && st.isFile()) {
    try {
      const text = readFileSync(transcriptPath, 'utf-8');
      lines = text.split('\n').filter((l) => l.trim().length > 0);
    } catch {}
  }

  const rawSteps = [];
  for (const line of lines) {
    try { rawSteps.push(JSON.parse(line)); } catch {}
  }

  let firstUserTitle = '';
  let currentFocus = '';
  let currentSteps = [];
  let latestModel = '';
  let latestContextTokens = 0;
  let totalInputTokens = 0;
  let totalCacheReadTokens = 0;
  let totalCacheWriteTokens = 0;
  let totalOutputTokens = 0;
  let thoughtCount = 0;
  let toolCallCount = 0;
  let hasRunningStep = false;
  let lastTimestamp = st ? st.mtimeMs : 0;

  const timeline = [];

  for (let i = 0; i < rawSteps.length; i++) {
    const s = rawSteps[i];
    const stepIdx = s.step_index ?? i;
    const status = s.status || 'DONE';
    if (status === 'RUNNING') hasRunningStep = true;
    if (s.created_at) {
      const ts = Date.parse(s.created_at);
      if (Number.isFinite(ts) && ts > lastTimestamp) lastTimestamp = ts;
    }

    if (s.type === 'USER_INPUT') {
      const promptText = extractUserPrompt(s.content || '');
      if (!firstUserTitle && promptText) {
        firstUserTitle = promptText.split('\n')[0].slice(0, 42);
      }
      if (promptText) {
        timeline.push({
          id: `u-${stepIdx}`,
          kind: 'user',
          stepIndex: stepIdx,
          time: s.created_at || '',
          text: promptText.slice(0, 220),
        });
      }
      continue;
    }

    if (s.type === 'PLANNER_RESPONSE') {
      if (s.model) latestModel = s.model;
      const turnInput = Number(s.input_tokens || 0);
      const turnCacheRead = Number(s.cache_read_tokens || 0);
      const turnCacheWrite = Number(s.cache_write_tokens || s.cache_creation_tokens || 0);
      const turnOutput = Number(s.output_tokens || 0);
      const inTok = turnInput + turnCacheRead + turnCacheWrite;
      if (inTok > 0) latestContextTokens = inTok;
      totalInputTokens += turnInput;
      totalCacheReadTokens += turnCacheRead;
      totalCacheWriteTokens += turnCacheWrite;
      totalOutputTokens += turnOutput;

      if (typeof s.thinking === 'string' && s.thinking.trim()) {
        thoughtCount++;
        timeline.push({
          id: `th-${stepIdx}`,
          kind: 'thought',
          stepIndex: stepIdx,
          time: s.created_at || '',
          model: humanModelName(s.model || latestModel),
          text: s.thinking.trim(),
          truncated: Array.isArray(s.truncated_fields) || String(s.truncated_fields || '').includes('thinking'),
          outTokens: Number(s.output_tokens || 0),
        });
      }

      if (Array.isArray(s.tool_calls) && s.tool_calls.length > 0) {
        // Pair each tool call with sequential GENERIC steps right after step i
        let genericCursor = i + 1;
        for (let tcIdx = 0; tcIdx < s.tool_calls.length; tcIdx++) {
          const tc = s.tool_calls[tcIdx];
          const tName = tc?.name || 'tool';
          const cleaned = cleanArgs(tc?.args || {});

          if (tName === 'update_focus' && cleaned.focus) {
            currentFocus = String(cleaned.focus);
          }
          if (tName === 'update_steps' && Array.isArray(cleaned.steps)) {
            currentSteps = cleaned.steps.map((stItem) => ({
              title: String(stItem?.title || ''),
              status: String(stItem?.status || 'pending'),
            }));
          }

          let pairedGeneric = null;
          if (genericCursor < rawSteps.length && rawSteps[genericCursor]?.type === 'GENERIC') {
            pairedGeneric = rawSteps[genericCursor];
            genericCursor++;
          }

          const meta = summarizeToolCall(tName, cleaned);
          const gStatus = pairedGeneric ? (pairedGeneric.status || 'DONE') : (i === rawSteps.length - 1 ? 'RUNNING' : 'DONE');
          if (gStatus === 'RUNNING') hasRunningStep = true;
          const timing = pairedGeneric ? parseGenericTiming(pairedGeneric.content || '') : { durationMs: null, body: '' };

          toolCallCount++;
          timeline.push({
            id: `tc-${stepIdx}-${tcIdx}`,
            kind: 'tool',
            toolName: tName,
            category: meta.category,
            badge: meta.badge,
            title: meta.title,
            translatableTitle: Boolean(meta.translatableTitle),
            subtitle: meta.subtitle,
            stepIndex: pairedGeneric?.step_index ?? stepIdx,
            plannerStepIndex: stepIdx,
            time: pairedGeneric?.created_at || s.created_at || '',
            status: gStatus,
            durationMs: timing.durationMs,
            resultPreview: localizeToolPreview(timing.body).slice(0, 260),
            isMeta: meta.category === 'meta',
          });
        }
      }

      if (typeof s.content === 'string' && s.content.trim()) {
        timeline.push({
          id: `rep-${stepIdx}`,
          kind: 'reply',
          stepIndex: stepIdx,
          time: s.created_at || '',
          text: s.content.trim().slice(0, 240),
        });
      }
      continue;
    }

    if (s.type === 'ERROR_MESSAGE') {
      timeline.push({
        id: `err-${stepIdx}`,
        kind: 'error',
        stepIndex: stepIdx,
        time: s.created_at || '',
        text: String(s.error || s.content || '运行异常').slice(0, 240),
      });
    }
  }

  // Background task log inspection
  const tasks = taskNames.map((fn) => {
    const p = join(tasksDir, fn);
    const tst = safeStat(p);
    let tail = '';
    if (tst && tst.isFile()) {
      try {
        const raw = readFileSync(p, 'utf-8');
        tail = raw.slice(-400).trim();
      } catch {}
    }
    const ageMs = tst ? Date.now() - tst.mtimeMs : 999999;
    return {
      id: fn.replace(/\.log$/, ''),
      updatedAt: tst ? tst.mtimeMs : 0,
      active: ageMs < 15000,
      tail,
    };
  }).sort((a, b) => b.updatedAt - a.updatedAt);

  const recentFileActive = st ? (Date.now() - st.mtimeMs < 12000) : false;
  const isRunning = lsInfo?.runState === 'RUN_STATE_RUNNING' || hasRunningStep || (recentFileActive && rawSteps.at(-1)?.type !== 'PLANNER_RESPONSE');

  const data = {
    etag,
    conversationId: convId,
    title: lsInfo?.title || firstUserTitle || `对话 ${convId.slice(0, 8)}`,
    isRunning,
    runStateLabel: isRunning ? '算力思考/执行中' : '空闲待命',
    updatedAt: lastTimestamp,
    focus: currentFocus,
    steps: currentSteps,
    stats: {
      model: humanModelName(latestModel) || 'Gemini',
      totalSteps: rawSteps.length,
      thoughtCount,
      toolCallCount,
      contextTokens: latestContextTokens,
      inputTokens: totalInputTokens,
      cacheReadTokens: totalCacheReadTokens,
      cacheWriteTokens: totalCacheWriteTokens,
      outputTokens: totalOutputTokens,
      totalTokens: totalInputTokens + totalCacheReadTokens + totalCacheWriteTokens + totalOutputTokens,
      artifactCount: artifactsFiles.length,
      taskCount: tasks.length,
    },
    tasks: tasks.slice(0, 8),
    // Keep latest 140 timeline items for crisp rendering in compact side pane
    timeline: timeline.slice(-140),
  };

  parseCache.set(convId, { etag, data });
  if (parseCache.size > 30) {
    const oldest = parseCache.keys().next().value;
    parseCache.delete(oldest);
  }
  return data;
}

const app = new SidecarApp();

app.page('/', () => readFileSync(join(__dirname, 'index.html'), 'utf-8'));

for (const [route, [file, type]] of Object.entries(STATIC)) {
  app.api(route, () => new Response(readFileSync(join(__dirname, file), 'utf-8'), { contentType: type }), 'GET');
}

// List recent conversations from brain/ so user can peek at background conversations non-intrusively
app.api('/api/conversations', async (data) => {
  const lsMap = await refreshLsTitles();
  const activeConv = data.conversationId || app.config?.conversationId || '';
  const items = [];

  for (const appData of findAppDataDirs()) {
    const brainRoot = join(appData, 'brain');
    for (const id of safeReaddir(brainRoot)) {
      if (!ID_RE.test(id)) continue;
      const cDir = join(brainRoot, id);
      const tPath = join(cDir, '.system_generated', 'logs', 'transcript.jsonl');
      const st = safeStat(tPath);
      if (!st || !st.isFile()) continue;

      const lsInfo = lsMap.get(id);
      let title = lsInfo?.title || '';
      if (!title) {
        try {
          const head = readFileSync(tPath, 'utf-8').slice(0, 4096);
          const firstLine = head.split('\n')[0] || '';
          if (firstLine) {
            const obj = JSON.parse(firstLine);
            title = extractUserPrompt(obj.content || '').split('\n')[0].slice(0, 36);
          }
        } catch {}
      }
      const isRunning = lsInfo?.runState === 'RUN_STATE_RUNNING' || (Date.now() - st.mtimeMs < 10000);
      items.push({
        id,
        title: title || `对话 ${id.slice(0, 8)}`,
        updatedAt: st.mtimeMs,
        isRunning,
        isCurrent: id === activeConv,
      });
    }
  }

  items.sort((a, b) => (b.isCurrent - a.isCurrent) || (b.updatedAt - a.updatedAt));
  return { currentConversationId: activeConv, conversations: items.slice(0, 25) };
}, 'GET');

function decorateSnapshotWithTranslations(snap) {
  const focus = snap.focus || '';
  return {
    ...snap,
    focusHash: focus ? hashText(focus) : '',
    focusZh: focus ? peekTranslation(focus) : null,
    focusNeedsTr: focus ? needsTranslation(focus) : false,
    steps: (snap.steps || []).map((st) => {
      const title = st.title || '';
      const titleNeedsTr = needsTranslation(title);
      return {
        ...st,
        titleHash: titleNeedsTr ? hashText(title) : '',
        titleZh: titleNeedsTr ? peekTranslation(title) : null,
        titleNeedsTr,
      };
    }),
    timeline: (snap.timeline || []).map((item) => {
      if (item.kind === 'thought') {
        const text = item.text || '';
        return {
          ...item,
          textHash: hashText(text),
          textZh: peekTranslation(text),
          needsTr: needsTranslation(text),
        };
      }
      if (item.kind === 'tool' && item.translatableTitle) {
        const title = item.title || '';
        const titleNeedsTr = needsTranslation(title);
        return {
          ...item,
          titleHash: titleNeedsTr ? hashText(title) : '',
          titleZh: titleNeedsTr ? peekTranslation(title) : null,
          titleNeedsTr,
        };
      }
      return item;
    }),
  };
}

// Live snapshot for a target conversation (defaults to owning conversation)
app.api('/api/snapshot', async (data) => {
  const targetId = data.target || data.conversationId || app.config?.conversationId || '';
  const loc = locateConvDir(targetId);
  if (!loc) {
    return { error: 'not_found', conversationId: targetId || null };
  }
  const lsMap = await refreshLsTitles();
  const snap = parseConversationSnapshot(targetId, loc.appData, loc.convDir, lsMap.get(targetId));
  if (data.etag && data.etag === snap.etag) {
    return { unchanged: true, etag: snap.etag, conversationId: targetId, isRunning: snap.isRunning };
  }
  return decorateSnapshotWithTranslations(snap);
}, 'GET');

// On-demand batch EN -> ZH translation for thoughts & focus (cached in memory + disk)
app.api('/api/translate', async (data) => {
  if (Array.isArray(data.items)) {
    const results = await translateBatch(data.items);
    return { results };
  }
  if (typeof data.text === 'string') {
    const key = typeof data.key === 'string' ? data.key : hashText(data.text);
    const results = await translateBatch([{ key, text: data.text }]);
    return { results };
  }
  return { results: {} };
}, 'POST');

// On-demand full step inspection from transcript_full.jsonl (for expanded drawer)
app.api('/api/step', (data) => {
  const targetId = data.target || data.conversationId || app.config?.conversationId || '';
  const stepIdx = Number(data.stepIndex);
  const loc = locateConvDir(targetId);
  if (!loc || !Number.isInteger(stepIdx) || stepIdx < 0) {
    return { error: 'invalid' };
  }
  const fullPath = join(loc.convDir, '.system_generated', 'logs', 'transcript_full.jsonl');
  const compactPath = join(loc.convDir, '.system_generated', 'logs', 'transcript.jsonl');
  const p = existsSync(fullPath) ? fullPath : compactPath;
  try {
    const lines = readFileSync(p, 'utf-8').split('\n');
    for (const line of lines) {
      if (!line.trim()) continue;
      if (!line.includes(`"step_index":${stepIdx}`) && !line.includes(`"step_index": ${stepIdx}`)) continue;
      const obj = JSON.parse(line);
      if (obj.step_index === stepIdx) {
        const thinking = obj.thinking || '';
        return {
          stepIndex: stepIdx,
          type: obj.type,
          status: obj.status,
          createdAt: obj.created_at,
          thinking,
          thinkingHash: thinking ? hashText(thinking) : '',
          thinkingZh: thinking ? peekTranslation(thinking) : null,
          needsTr: thinking ? needsTranslation(thinking) : false,
          toolCalls: Array.isArray(obj.tool_calls) ? obj.tool_calls.map((tc) => ({ name: tc.name, args: cleanArgs(tc.args) })) : [],
          content: obj.content || '',
        };
      }
    }
  } catch {}
  return { error: 'not_found' };
}, 'GET');

app.run();
