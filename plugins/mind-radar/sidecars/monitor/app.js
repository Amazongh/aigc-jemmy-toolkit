(() => {
  const $ = (id) => document.getElementById(id);
  const rawSearch =
    (typeof window.__ANTIGRAVITY_SIDECAR_SEARCH__ === 'string' && window.__ANTIGRAVITY_SIDECAR_SEARCH__) ||
    location.search;
  const params = new URLSearchParams(rawSearch);

  const hostConvId = () => window.sidecar?.conversationId || params.get('conversationId') || '';

  const ZH_PREF_KEY = 'mind_radar_zh_mode';
  function loadZhPref() {
    try {
      const v = localStorage.getItem(ZH_PREF_KEY);
      return v === null ? true : v !== '0';
    } catch {
      return true;
    }
  }
  function saveZhPref(on) {
    try { localStorage.setItem(ZH_PREF_KEY, on ? '1' : '0'); } catch {}
  }

  const state = {
    targetConv: params.get('target') || '',
    etag: '',
    snap: null,
    filter: 'all', // all | thought | tool
    showMeta: false,
    zhMode: loadZhPref(),
    stepsOpen: true,
    tasksOpen: false,
    expandedIds: new Set(),
    rawOverrideIds: new Set(),
    fullTextByStep: new Map(), // stepIdx -> { text, hash, needsTr }
    trCache: new Map(),        // hash -> zhText
    trPending: new Set(),      // hash currently translating
    trFailed: new Set(),       // hash failed to translate
    trApiMissing: false,       // true if sidecar backend hasn't reloaded /api/translate yet
    trWorkerActive: false,
    visibleHashes: new Set(),  // hashes currently visible in viewport
    stickToBottom: true,
  };

  async function apiGet(path) {
    const f = window.sidecar?.fetch ? window.sidecar.fetch.bind(window.sidecar) : fetch;
    const res = await f(path, {
      method: 'GET',
      headers: { 'X-Sidecar-Background-Poll': '1' },
    });
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    return res.json();
  }

  async function apiPost(path, payload) {
    const f = window.sidecar?.fetch ? window.sidecar.fetch.bind(window.sidecar) : fetch;
    const res = await f(path, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(payload),
    });
    if (res.status === 404) {
      const err = new Error('HTTP 404');
      err.status = 404;
      throw err;
    }
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    return res.json();
  }

  // Sync light/dark theme if host provides --background CSS token
  function syncTheme() {
    const raw = getComputedStyle(document.documentElement).getPropertyValue('--background').trim();
    if (!raw) return;
    const probe = document.createElement('span');
    probe.style.cssText = 'position:absolute;visibility:hidden;color:var(--background)';
    document.documentElement.appendChild(probe);
    const c = getComputedStyle(probe).color;
    probe.remove();
    const nums = (c.match(/[\d.]+/g) || []).map(Number);
    if (nums.length >= 3) {
      const scale = c.startsWith('color(') ? 1 : 255;
      const lum = 0.2126 * (nums[0] / scale) + 0.7152 * (nums[1] / scale) + 0.0722 * (nums[2] / scale);
      document.documentElement.dataset.theme = lum < 0.5 ? 'dark' : 'light';
    }
  }
  syncTheme();
  new MutationObserver(syncTheme).observe(document.documentElement, { attributes: true, attributeFilter: ['style', 'class'] });

  function fmtTokens(n) {
    const num = Number(n || 0);
    if (num >= 10000000) return `${(num / 1000000).toFixed(1)}M`;
    if (num >= 1000000) return `${(num / 1000000).toFixed(2)}M`;
    if (num >= 1000) return `${(num / 1000).toFixed(1)}k`;
    return String(num);
  }

  function fmtTime(iso) {
    if (!iso) return '';
    const d = new Date(iso);
    if (Number.isNaN(d.getTime())) return '';
    return d.toLocaleTimeString('zh-CN', { hour12: false, hour: '2-digit', minute: '2-digit', second: '2-digit' });
  }

  function fmtDur(ms) {
    if (ms === null || ms === undefined) return '';
    if (ms < 1000) return `${ms}ms`;
    return `${(ms / 1000).toFixed(1)}s`;
  }

  function esc(s) {
    return String(s ?? '')
      .replace(/&/g, '&amp;')
      .replace(/</g, '&lt;')
      .replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;');
  }

  function syncZhButton() {
    const btn = $('btn-zh-toggle');
    if (!btn) return;
    btn.classList.toggle('active', state.zhMode);
    if (state.trApiMissing && state.zhMode) {
      btn.textContent = '需重载';
      btn.title = '后端翻译接口尚未加载，请在插件管理页重启“思维与工作透视镜”插件';
    } else if (state.zhMode) {
      btn.textContent = '译·中';
      btn.title = '当前自动翻译为中文（点击切回英文原文）';
    } else {
      btn.textContent = '原文';
      btn.title = '当前显示原始文本（点击开启自动中文翻译）';
    }
  }

  function ingestCachedTranslations(snap) {
    if (!snap) return;
    if (snap.focusHash && snap.focusZh) {
      state.trCache.set(snap.focusHash, snap.focusZh);
    }
    for (const st of snap.steps || []) {
      if (st.titleHash && st.titleZh) {
        state.trCache.set(st.titleHash, st.titleZh);
      }
    }
    for (const item of snap.timeline || []) {
      if (item.kind === 'thought' && item.textHash && item.textZh) {
        state.trCache.set(item.textHash, item.textZh);
      }
      if (item.kind === 'tool' && item.titleHash && item.titleZh) {
        state.trCache.set(item.titleHash, item.titleZh);
      }
    }
  }

  // Resolve active text/hash/translation metadata for a thought item
  function resolveThoughtDisplay(item) {
    const full = state.fullTextByStep.get(item.stepIndex);
    const rawText = full ? full.text : (item.text || '');
    const hash = full ? full.hash : (item.textHash || '');
    const needsTr = full ? Boolean(full.needsTr) : Boolean(item.needsTr);
    const zhText = hash ? (state.trCache.get(hash) || (!full ? item.textZh : null)) : null;
    const isRawOverride = state.rawOverrideIds.has(item.id);
    const useZh = state.zhMode && needsTr && !isRawOverride && Boolean(zhText);

    let statusHtml = '';
    if (state.zhMode && needsTr) {
      if (zhText) {
        statusHtml = isRawOverride
          ? `<button class="tr-mini-btn showing-raw" data-toggle-raw="${esc(item.id)}" type="button" title="切回中文译文">看中文</button>`
          : `<button class="tr-mini-btn" data-toggle-raw="${esc(item.id)}" type="button" title="查看英文原文">原文</button>`;
      } else if (state.trApiMissing) {
        statusHtml = `<span class="tr-status" title="请在插件页重启思维透视镜以启用翻译接口">需重载</span>`;
      } else if (hash && state.trFailed.has(hash)) {
        statusHtml = `<button class="tr-mini-btn failed" data-retry-hash="${esc(hash)}" type="button" title="翻译失败，点击重试">重试</button>`;
      } else if (hash && state.trPending.has(hash)) {
        statusHtml = `<span class="tr-status loading">译中…</span>`;
      } else {
        statusHtml = `<span class="tr-status">待译</span>`;
      }
    }

    return {
      rawText,
      hash,
      needsTr,
      zhText,
      displayText: useZh ? zhText : rawText,
      statusHtml,
      isFullLoaded: Boolean(full),
    };
  }

  function resolveToolTitleDisplay(item) {
    const rawText = item.title || '';
    const hash = item.titleHash || '';
    const needsTr = Boolean(item.titleNeedsTr);
    const zhText = hash ? (state.trCache.get(hash) || item.titleZh || null) : null;
    const isRawOverride = state.rawOverrideIds.has(item.id);
    const useZh = state.zhMode && needsTr && !isRawOverride && Boolean(zhText);

    let statusHtml = '';
    if (state.zhMode && needsTr) {
      if (zhText) {
        statusHtml = isRawOverride
          ? `<button class="tr-mini-btn showing-raw" data-toggle-raw="${esc(item.id)}" type="button" title="切回中文标题">看中文</button>`
          : `<button class="tr-mini-btn" data-toggle-raw="${esc(item.id)}" type="button" title="查看英文原标题">原文</button>`;
      } else if (state.trApiMissing) {
        statusHtml = `<span class="tr-status" title="请在插件页重启思维透视镜以启用翻译接口">需重载</span>`;
      } else if (hash && state.trFailed.has(hash)) {
        statusHtml = `<button class="tr-mini-btn failed" data-retry-hash="${esc(hash)}" type="button" title="翻译失败，点击重试">重试</button>`;
      } else if (hash && state.trPending.has(hash)) {
        statusHtml = `<span class="tr-status loading">译中…</span>`;
      }
    }

    return {
      rawText,
      hash,
      needsTr,
      zhText,
      displayText: useZh ? zhText : rawText,
      tooltip: useZh ? `${zhText}\n原文: ${rawText}` : rawText,
      statusHtml,
    };
  }

  function renderFocus(snap) {
    const focusRow = $('focus-row');
    if (snap && snap.focus) {
      focusRow.classList.remove('hidden');
      const zh = snap.focusHash ? (state.trCache.get(snap.focusHash) || snap.focusZh) : null;
      const shown = (state.zhMode && snap.focusNeedsTr && zh) ? zh : snap.focus;
      $('focus-text').textContent = shown;
      $('focus-text').title = shown !== snap.focus ? `${shown}\n原文: ${snap.focus}` : snap.focus;
    } else {
      focusRow.classList.add('hidden');
    }
  }

  function renderSteps(snap) {
    const steps = Array.isArray(snap?.steps) ? snap.steps : [];
    const stepsBlock = $('steps-block');
    if (steps.length > 0) {
      stepsBlock.classList.remove('hidden');
      const doneCnt = steps.filter((s) => s.status === 'done').length;
      $('steps-count').textContent = `${doneCnt}/${steps.length}`;
      $('steps-arrow').textContent = state.stepsOpen ? '▾' : '▸';
      const listEl = $('steps-list');
      listEl.classList.toggle('hidden', !state.stepsOpen);
      listEl.innerHTML = steps.map((s) => {
        const icon = s.status === 'done' ? '✓' : (s.status === 'in_progress' ? '◉' : (s.status === 'failed' ? '✕' : '○'));
        const zh = s.titleHash ? (state.trCache.get(s.titleHash) || s.titleZh) : null;
        const shown = (state.zhMode && s.titleNeedsTr && zh) ? zh : s.title;
        const tip = shown !== s.title ? `${shown}\n原文: ${s.title}` : s.title;
        return `<div class="step-row ${esc(s.status)}" title="${esc(tip)}"><span class="step-dot">${icon}</span><span>${esc(shown)}</span></div>`;
      }).join('');
    } else {
      stepsBlock.classList.add('hidden');
    }
  }

  // Patch matching thought & tool cards in-place when translations arrive (zero scroll/selection disruption)
  function patchTranslatedCards(updatedHashes) {
    if (!state.snap || !updatedHashes.size) return;
    if (state.snap.focusHash && updatedHashes.has(state.snap.focusHash)) {
      renderFocus(state.snap);
    }
    if ((state.snap.steps || []).some((s) => s.titleHash && updatedHashes.has(s.titleHash))) {
      renderSteps(state.snap);
    }

    const byId = new Map();
    for (const item of state.snap.timeline || []) {
      if (item.kind === 'thought' || item.kind === 'tool') byId.set(item.id, item);
    }

    const tlEl = $('timeline');
    const cards = tlEl.querySelectorAll('[data-hash]');
    let touched = false;
    for (const card of cards) {
      const h = card.dataset.hash;
      if (!h || !updatedHashes.has(h)) continue;
      const item = byId.get(card.dataset.id);
      if (!item) continue;
      if (item.kind === 'thought') {
        const info = resolveThoughtDisplay(item);
        const bodyEl = card.querySelector('.tl-thought-body');
        if (bodyEl) bodyEl.textContent = info.displayText;
        const slotEl = card.querySelector('.tr-slot');
        if (slotEl) slotEl.innerHTML = info.statusHtml;
        if (info.zhText) card.dataset.needTr = '0';
        touched = true;
      } else if (item.kind === 'tool') {
        const info = resolveToolTitleDisplay(item);
        const titleEl = card.querySelector('.tl-tool-title');
        if (titleEl) {
          titleEl.textContent = info.displayText;
          titleEl.title = info.tooltip;
        }
        const slotEl = card.querySelector('.tr-slot');
        if (slotEl) slotEl.innerHTML = info.statusHtml;
        if (info.zhText) card.dataset.needTr = '0';
        touched = true;
      }
    }

    if (touched && state.stickToBottom) {
      tlEl.scrollTop = tlEl.scrollHeight;
    }
  }

  // Viewport observer so scrolling up to older thoughts translates them automatically
  let cardObserver = null;
  function setupObserver() {
    if (typeof IntersectionObserver !== 'function') return;
    if (cardObserver) cardObserver.disconnect();
    const tlEl = $('timeline');
    cardObserver = new IntersectionObserver(
      (entries) => {
        let sawNew = false;
        for (const entry of entries) {
          const h = entry.target?.dataset?.hash;
          if (!h) continue;
          if (entry.isIntersecting) {
            state.visibleHashes.add(h);
            if (!state.trCache.has(h) && !state.trPending.has(h) && !state.trFailed.has(h)) {
              sawNew = true;
            }
          } else {
            state.visibleHashes.delete(h);
          }
        }
        if (sawNew && state.zhMode) {
          scheduleTranslations();
        }
      },
      { root: tlEl, rootMargin: '140px 0px', threshold: 0.01 }
    );
  }

  function observePendingCards() {
    if (!cardObserver) return;
    cardObserver.disconnect();
    state.visibleHashes.clear();
    if (!state.zhMode || state.trApiMissing) return;
    const cards = $('timeline').querySelectorAll('[data-need-tr="1"]');
    for (const c of cards) cardObserver.observe(c);
  }

  // Collect next priority batch of uncached texts (focus/steps -> expanded -> newest timeline -> viewport)
  function collectNextTranslationBatch(limit = 6) {
    if (!state.zhMode || state.trApiMissing || !state.snap) return [];
    const seen = new Set();
    const batch = [];

    const tryAdd = (hash, text) => {
      if (!hash || !text) return false;
      if (seen.has(hash) || state.trCache.has(hash) || state.trPending.has(hash) || state.trFailed.has(hash)) {
        return false;
      }
      seen.add(hash);
      batch.push({ key: hash, text });
      return batch.length >= limit;
    };

    // 1. Live focus & step checklist titles
    if (state.snap.focusNeedsTr && state.snap.focus && state.snap.focusHash) {
      if (tryAdd(state.snap.focusHash, state.snap.focus)) return batch;
    }
    for (const st of state.snap.steps || []) {
      if (st.titleNeedsTr && st.title && st.titleHash) {
        if (tryAdd(st.titleHash, st.title)) return batch;
      }
    }

    const tl = (state.snap.timeline || []).filter((x) => x.kind === 'thought' || (x.kind === 'tool' && x.titleNeedsTr));
    const thoughts = tl.filter((x) => x.kind === 'thought');
    const latestThought = thoughts[thoughts.length - 1];

    // 2. Expanded thoughts (newest first)
    for (let i = thoughts.length - 1; i >= 0; i--) {
      const item = thoughts[i];
      const isOpen = (latestThought && latestThought.id === item.id) || state.expandedIds.has(item.id);
      if (!isOpen) continue;
      const info = resolveThoughtDisplay(item);
      if (info.needsTr && tryAdd(info.hash, info.rawText)) return batch;
    }

    // 3. Latest 20 translatable timeline items (both thoughts & terminal/tool summaries, newest first)
    const recentStart = Math.max(0, tl.length - 20);
    for (let i = tl.length - 1; i >= recentStart; i--) {
      const item = tl[i];
      if (item.kind === 'thought') {
        const info = resolveThoughtDisplay(item);
        if (info.needsTr && tryAdd(info.hash, info.rawText)) return batch;
      } else if (item.kind === 'tool') {
        const info = resolveToolTitleDisplay(item);
        if (info.needsTr && tryAdd(info.hash, info.rawText)) return batch;
      }
    }

    // 4. Older items currently scrolled into viewport
    for (let i = recentStart - 1; i >= 0; i--) {
      const item = tl[i];
      if (item.kind === 'thought') {
        const info = resolveThoughtDisplay(item);
        if (info.needsTr && state.visibleHashes.has(info.hash)) {
          if (tryAdd(info.hash, info.rawText)) return batch;
        }
      } else if (item.kind === 'tool') {
        const info = resolveToolTitleDisplay(item);
        if (info.needsTr && state.visibleHashes.has(info.hash)) {
          if (tryAdd(info.hash, info.rawText)) return batch;
        }
      }
    }

    return batch;
  }

  async function scheduleTranslations() {
    if (state.trWorkerActive || !state.zhMode || state.trApiMissing || !state.snap) return;
    state.trWorkerActive = true;
    try {
      while (state.zhMode && !state.trApiMissing) {
        const batch = collectNextTranslationBatch(6);
        if (!batch.length) break;

        const batchHashes = new Set(batch.map((b) => b.key));
        for (const h of batchHashes) state.trPending.add(h);
        patchTranslatedCards(batchHashes);

        try {
          const data = await apiPost('/api/translate', { items: batch });
          const results = data?.results || {};
          for (const item of batch) {
            state.trPending.delete(item.key);
            const r = results[item.key];
            if (r && r.ok && typeof r.zh === 'string' && r.zh.trim()) {
              state.trCache.set(item.key, r.zh);
              state.trFailed.delete(item.key);
            } else {
              state.trFailed.add(item.key);
            }
          }
          patchTranslatedCards(batchHashes);
        } catch (err) {
          for (const h of batchHashes) state.trPending.delete(h);
          if (err && err.status === 404) {
            state.trApiMissing = true;
            syncZhButton();
          } else {
            for (const h of batchHashes) state.trFailed.add(h);
          }
          patchTranslatedCards(batchHashes);
          break;
        }
      }
    } finally {
      state.trWorkerActive = false;
    }
  }

  // Load conversations dropdown
  async function refreshConvList() {
    try {
      const own = hostConvId();
      const data = await apiGet(`/api/conversations?conversationId=${encodeURIComponent(own)}`);
      const list = data.conversations || [];
      const sel = $('conv-select');

      if (!state.targetConv) {
        state.targetConv = own || list[0]?.id || '';
      }

      const prevVal = state.targetConv;
      sel.innerHTML = list.map((c) => {
        const prefix = c.id === own ? '📍 [当前] ' : (c.isRunning ? '🟢 [后台运行] ' : '💬 ');
        const selected = c.id === prevVal ? ' selected' : '';
        return `<option value="${esc(c.id)}"${selected}>${esc(prefix + c.title)}</option>`;
      }).join('') || '<option value="">暂无本地对话轨迹</option>';

      const backBtn = $('btn-back-current');
      if (own && state.targetConv && state.targetConv !== own) {
        backBtn.classList.remove('hidden');
      } else {
        backBtn.classList.add('hidden');
      }
    } catch {}
  }

  function renderOverview(snap) {
    const badge = $('run-badge');
    const runTxt = $('run-text');
    if (snap.isRunning) {
      badge.className = 'run-badge running';
      runTxt.textContent = '思考/工作中';
    } else {
      badge.className = 'run-badge idle';
      runTxt.textContent = '空闲待命';
    }

    renderFocus(snap);

    $('m-thoughts').textContent = String(snap.stats?.thoughtCount ?? 0);
    $('m-tools').textContent = String(snap.stats?.toolCallCount ?? 0);

    const ctxTok = Number(snap.stats?.contextTokens ?? 0);
    $('m-ctx').textContent = fmtTokens(ctxTok);
    const ctxCell = $('cell-ctx');
    if (ctxCell) {
      ctxCell.title = `当前最新一轮上下文窗口：${ctxTok.toLocaleString('en-US')} tokens`;
    }

    const inTok = Number(snap.stats?.inputTokens ?? 0);
    const cacheReadTok = Number(snap.stats?.cacheReadTokens ?? 0);
    const cacheWriteTok = Number(snap.stats?.cacheWriteTokens ?? 0);
    const outTok = Number(snap.stats?.outputTokens ?? 0);
    const totalTok = Number(snap.stats?.totalTokens ?? (inTok + cacheReadTok + cacheWriteTok + outTok));
    const totalEl = $('m-total-tokens');
    if (totalEl) {
      totalEl.textContent = fmtTokens(totalTok);
    }
    const totalCell = $('cell-total-tokens');
    if (totalCell) {
      const promptAll = inTok + cacheReadTok + cacheWriteTok;
      const cachePct = promptAll > 0 ? Math.round((cacheReadTok / promptAll) * 100) : 0;
      const lines = [
        `本对话累计消耗：${totalTok.toLocaleString('en-US')} tokens`,
        `· 新增输入：${fmtTokens(inTok)} (${inTok.toLocaleString('en-US')})`,
        `· 缓存读取：${fmtTokens(cacheReadTok)}（命中率 ${cachePct}%）`,
        `· 模型输出：${fmtTokens(outTok)} (${outTok.toLocaleString('en-US')})`,
      ];
      if (cacheWriteTok > 0) {
        lines.splice(3, 0, `· 缓存写入：${fmtTokens(cacheWriteTok)}`);
      }
      totalCell.title = lines.join('\n');
    }

    $('m-model').textContent = (snap.stats?.model || '-').replace(/^Gemini\s+/i, 'G');
    $('m-model').title = snap.stats?.model || '';

    // Steps checklist
    renderSteps(snap);

    // Background tasks
    const tasks = Array.isArray(snap.tasks) ? snap.tasks : [];
    const tasksBlock = $('tasks-block');
    if (tasks.length > 0) {
      tasksBlock.classList.remove('hidden');
      $('tasks-count').textContent = String(tasks.length);
      $('tasks-arrow').textContent = state.tasksOpen ? '▾' : '▸';
      const tList = $('tasks-list');
      tList.classList.toggle('hidden', !state.tasksOpen);
      tList.innerHTML = tasks.map((t) => `
        <div class="task-item">
          <div class="task-head">
            <span>${t.active ? '🟢 ' : ''}${esc(t.id)}</span>
            <span>${t.active ? '输出中' : '已结束'}</span>
          </div>
          ${t.tail ? `<div class="task-log">${esc(t.tail)}</div>` : ''}
        </div>
      `).join('');
    } else {
      tasksBlock.classList.add('hidden');
    }
  }

  function renderTimeline(snap) {
    const container = $('timeline');
    const items = (snap.timeline || []).filter((item) => {
      if (item.isMeta && !state.showMeta) return false;
      if (state.filter === 'thought') return item.kind === 'thought' || item.kind === 'user';
      if (state.filter === 'tool') return item.kind === 'tool' || item.kind === 'user';
      return true;
    });

    if (!items.length) {
      container.innerHTML = '<div class="empty-hint">暂无匹配的思维或工作轨迹</div>';
      return;
    }

    // Auto-expand the very latest thought so live reasoning is immediately readable
    const lastThought = [...items].reverse().find((x) => x.kind === 'thought');

    container.innerHTML = items.map((item) => {
      if (item.kind === 'user') {
        return `
          <div class="tl-user">
            <span class="tl-user-tag">指令</span>
            <span class="tl-user-text" title="${esc(item.text)}">${esc(item.text)}</span>
          </div>
        `;
      }

      if (item.kind === 'thought') {
        const isLatest = lastThought && lastThought.id === item.id;
        const isOpen = isLatest || state.expandedIds.has(item.id);
        const info = resolveThoughtDisplay(item);
        const needTrAttr = info.needsTr && !info.zhText ? '1' : '0';
        return `
          <div class="tl-thought ${isOpen ? '' : 'collapsed'}" data-id="${esc(item.id)}" data-kind="thought" data-step="${item.stepIndex}" data-hash="${esc(info.hash)}" data-need-tr="${needTrAttr}">
            <div class="tl-head">
              <span class="tl-badge">🧠 思维推理 #${item.stepIndex}</span>
              <span class="tl-head-right">
                <span class="tr-slot">${info.statusHtml}</span>
                <span class="tl-time">${esc(fmtTime(item.time))}</span>
              </span>
            </div>
            <div class="tl-thought-body">${esc(info.displayText)}</div>
            ${(item.truncated && !info.isFullLoaded && isOpen)
              ? `<button class="tl-more-btn" data-load-step="${item.stepIndex}" type="button">展开完整未截断思维</button>`
              : ''}
          </div>
        `;
      }

      if (item.kind === 'tool') {
        const isOpen = state.expandedIds.has(item.id);
        const dur = fmtDur(item.durationMs);
        const isRun = item.status === 'RUNNING';
        const statusTxt = isRun ? '运行中…' : (dur || '完成');
        const info = resolveToolTitleDisplay(item);
        const needTrAttr = info.needsTr && !info.zhText ? '1' : '0';
        return `
          <div class="tl-tool cat-${esc(item.category)}" data-id="${esc(item.id)}" data-kind="tool" data-step="${item.stepIndex}" data-hash="${esc(info.hash)}" data-need-tr="${needTrAttr}">
            <div class="tl-head">
              <span class="tl-badge">🛠️ ${esc(item.badge)}</span>
              <span class="tl-head-right">
                <span class="tr-slot">${info.statusHtml}</span>
                <span class="status-pill ${isRun ? 'running' : ''}">${esc(statusTxt)}</span>
              </span>
            </div>
            <div class="tl-tool-title" title="${esc(info.tooltip)}">${esc(info.displayText)}</div>
            ${item.subtitle ? `<div class="tl-tool-sub" title="${esc(item.subtitle)}">${esc(item.subtitle)}</div>` : ''}
            ${isOpen ? `<div class="tl-tool-detail">${esc(item.subtitle ? `参数: ${item.subtitle}\n\n` : '')}${esc(item.resultPreview || '(无额外文本输出)')}</div>` : ''}
          </div>
        `;
      }

      if (item.kind === 'reply') {
        return `
          <div class="tl-reply">
            <div class="tl-reply-head">💬 输出答复 · ${esc(fmtTime(item.time))}</div>
            <div>${esc(item.text)}</div>
          </div>
        `;
      }

      if (item.kind === 'error') {
        return `<div class="tl-error">⚠️ ${esc(item.text)}</div>`;
      }
      return '';
    }).join('');

    if (state.stickToBottom) {
      container.scrollTop = container.scrollHeight;
    }

    observePendingCards();
    scheduleTranslations();
  }

  async function pollSnapshot(force = false) {
    if (!state.targetConv) await refreshConvList();
    const target = state.targetConv || hostConvId();
    if (!target) return;

    try {
      const etagParam = force ? '' : state.etag;
      const snap = await apiGet(`/api/snapshot?target=${encodeURIComponent(target)}&etag=${encodeURIComponent(etagParam)}`);
      if (snap.error) return;
      if (snap.unchanged) {
        if (state.snap && state.snap.isRunning !== snap.isRunning) {
          state.snap.isRunning = snap.isRunning;
          renderOverview(state.snap);
        }
        return;
      }
      state.etag = snap.etag || '';
      state.snap = snap;
      ingestCachedTranslations(snap);
      renderOverview(snap);
      renderTimeline(snap);
    } catch {}
  }

  function resetConvLocalView() {
    state.etag = '';
    state.expandedIds.clear();
    state.rawOverrideIds.clear();
    state.fullTextByStep.clear();
    state.trFailed.clear();
    state.stickToBottom = true;
  }

  // Event bindings
  $('conv-select').addEventListener('change', (e) => {
    state.targetConv = e.target.value;
    resetConvLocalView();
    const own = hostConvId();
    $('btn-back-current').classList.toggle('hidden', !own || state.targetConv === own);
    pollSnapshot(true);
  });

  $('btn-back-current').addEventListener('click', () => {
    const own = hostConvId();
    if (!own) return;
    state.targetConv = own;
    $('conv-select').value = own;
    $('btn-back-current').classList.add('hidden');
    resetConvLocalView();
    pollSnapshot(true);
  });

  $('btn-zh-toggle').addEventListener('click', () => {
    state.zhMode = !state.zhMode;
    saveZhPref(state.zhMode);
    state.rawOverrideIds.clear();
    if (state.zhMode) {
      state.trFailed.clear();
      state.trApiMissing = false;
    }
    syncZhButton();
    if (state.snap) {
      renderFocus(state.snap);
      renderSteps(state.snap);
      renderTimeline(state.snap);
    }
  });

  $('steps-toggle').addEventListener('click', () => {
    state.stepsOpen = !state.stepsOpen;
    if (state.snap) renderOverview(state.snap);
  });

  $('tasks-toggle').addEventListener('click', () => {
    state.tasksOpen = !state.tasksOpen;
    if (state.snap) renderOverview(state.snap);
  });

  document.querySelectorAll('.pill[data-filter]').forEach((btn) => {
    btn.addEventListener('click', () => {
      document.querySelectorAll('.pill[data-filter]').forEach((b) => b.classList.remove('active'));
      btn.classList.add('active');
      state.filter = btn.dataset.filter;
      if (state.snap) renderTimeline(state.snap);
    });
  });

  $('chk-show-meta').addEventListener('change', (e) => {
    state.showMeta = e.target.checked;
    if (state.snap) renderTimeline(state.snap);
  });

  const tlEl = $('timeline');
  tlEl.addEventListener('scroll', () => {
    const dist = tlEl.scrollHeight - tlEl.scrollTop - tlEl.clientHeight;
    state.stickToBottom = dist < 36;
    $('btn-stick').classList.toggle('hidden', state.stickToBottom);
  });

  $('btn-stick').addEventListener('click', () => {
    state.stickToBottom = true;
    tlEl.scrollTop = tlEl.scrollHeight;
    $('btn-stick').classList.add('hidden');
  });

  tlEl.addEventListener('click', async (e) => {
    // Per-card Original / Chinese toggle
    const rawBtn = e.target.closest('[data-toggle-raw]');
    if (rawBtn) {
      e.stopPropagation();
      const id = rawBtn.dataset.toggleRaw;
      if (state.rawOverrideIds.has(id)) {
        state.rawOverrideIds.delete(id);
      } else {
        state.rawOverrideIds.add(id);
      }
      const card = rawBtn.closest('[data-hash]');
      if (card && card.dataset.hash) {
        patchTranslatedCards(new Set([card.dataset.hash]));
      } else if (state.snap) {
        renderTimeline(state.snap);
      }
      return;
    }

    // Per-card retry failed translation
    const retryBtn = e.target.closest('[data-retry-hash]');
    if (retryBtn) {
      e.stopPropagation();
      const h = retryBtn.dataset.retryHash;
      state.trFailed.delete(h);
      state.trApiMissing = false;
      patchTranslatedCards(new Set([h]));
      scheduleTranslations();
      return;
    }

    // Load full un-truncated thought from transcript_full.jsonl
    const loadBtn = e.target.closest('[data-load-step]');
    if (loadBtn) {
      e.stopPropagation();
      const stepIdx = Number(loadBtn.dataset.loadStep);
      loadBtn.textContent = '加载中…';
      try {
        const res = await apiGet(`/api/step?target=${encodeURIComponent(state.targetConv)}&stepIndex=${stepIdx}`);
        if (res.thinking) {
          state.fullTextByStep.set(stepIdx, {
            text: res.thinking,
            hash: res.thinkingHash || '',
            needsTr: Boolean(res.needsTr),
          });
          if (res.thinkingHash && res.thinkingZh) {
            state.trCache.set(res.thinkingHash, res.thinkingZh);
          }
          if (state.snap) renderTimeline(state.snap);
        }
      } catch {
        loadBtn.textContent = '加载失败';
      }
      return;
    }

    const card = e.target.closest('[data-id]');
    if (!card) return;
    const id = card.dataset.id;
    if (state.expandedIds.has(id)) {
      state.expandedIds.delete(id);
    } else {
      state.expandedIds.add(id);
    }
    if (state.snap) renderTimeline(state.snap);
  });

  // Boot & live polling loop (1.2s fast non-intrusive etag check, 8s conv list refresh)
  (async () => {
    syncZhButton();
    setupObserver();
    await refreshConvList();
    await pollSnapshot(true);
    setInterval(() => {
      if (!document.hidden) pollSnapshot(false);
    }, 1200);
    setInterval(() => {
      if (!document.hidden) refreshConvList();
    }, 8000);
  })();
})();
