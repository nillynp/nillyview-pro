/* ============================================================================
 * NillyView Pro — Ultra-Light 62-Format Image, Camera RAW, SVG & PSD Studio
 * created by Nilly graphics (Sotiris Christos) — https://nillygraphics.com/
 * Zero external libraries · Native Desktop WIC Bridge + Standalone Mobile PWA
 * ============================================================================ */

(function () {
  'use strict';

  const LS_THEME = 'nillyview_theme';
  const urlParams = new URLSearchParams(window.location.search);
  const DESKTOP_MODE = urlParams.get('desktop') === '1';
  const SESSION_TOKEN = urlParams.get('t') || '';

  // ==========================================================================
  // STATE
  // ==========================================================================
  const state = {
    // Folder / Gallery items
    items: [],           // Desktop: [{ i, name, ext, size }] | Web: [{ i, name, ext, size, url, file }]
    currentIdx: -1,
    folder: '',
    meta: null,
    decodeTier: '',
    designInfo: '',

    // Active editable bitmap buffer (offscreen canvas holds current committed image!)
    baseCanvas: document.createElement('canvas'),
    origCanvas: document.createElement('canvas'), // pristine loaded image for Reset
    undoStack: [],       // { canvas, vecMatrix, hasRasterEdits } (up to 18)
    redoStack: [],
    hasEdits: false,
    hasRasterEdits: false,

    // True Infinite-Resolution Vector Camera (Shadow DOM SVG + Direct2D AI/PDF Zoom Tiles)
    vecSvg: null,        // { svgEl, gEl, vbX, vbY, vbW, vbH }
    vecMatrix: [1, 0, 0, 1], // [m11, m12, m21, m22] for lossless vector rotate/flip
    tileTimer: null,
    tileAbort: null,
    tileBlobUrl: null,
    tileSeq: 0,

    // Live color adjustments (non-destructive until export/commit!)
    adj: { bright: 100, contrast: 100, sat: 100, gray: false },

    // Viewport transform
    zoom: 1,
    fitMode: true,
    panX: 0,
    panY: 0,
    backdropIdx: 0,      // 0=dark, 1=checker, 2=light, 3=black

    // Edit & Tool state
    editOpen: false,
    tool: 'pan',         // pan | crop | eyedropper | arrow | rect | pen | text | blur
    color: '#EF4444',
    brushSize: 6,
    cropRatio: 0,        // 0 = free
    cropRect: null,      // { x, y, w, h } in image pixel coords

    // Pointer interaction
    pointerDown: false,
    startClient: null,
    startPan: null,
    startImgPt: null,
    penPts: [],
    draftShape: null,
    pendingTextPt: null,

    // Export modal state
    expFmt: 'webp',
    expSize: 'original',
    expQual: 88,
    expPdfPage: 'fit',   // fit | a4 | a4full

    // Slideshow, Prefetch & Ariakit focus return
    slideshowTimer: null,
    lastFocusedEl: null,
    prefetchMap: new Map() // idx -> { blobUrl, tier }
  };

  // ==========================================================================
  // DOM REFERENCES
  // ==========================================================================
  const $ = (id) => document.getElementById(id);
  const el = {
    btnToggleFilmstrip: $('btnToggleFilmstrip'),
    imgFileName: $('imgFileName'),
    imgQuickSpec: $('imgQuickSpec'),
    navControls: $('navControls'),
    folderNavGroup: $('folderNavGroup'),
    btnPrevImg: $('btnPrevImg'),
    lblImgPos: $('lblImgPos'),
    btnNextImg: $('btnNextImg'),
    btnZoomOut: $('btnZoomOut'),
    lblZoom: $('lblZoom'),
    btnZoomIn: $('btnZoomIn'),
    btnZoom100: $('btnZoom100'),
    btnZoomFit: $('btnZoomFit'),
    btnTopRotLeft: $('btnTopRotLeft'),
    btnTopRotRight: $('btnTopRotRight'),

    btnOpenImg: $('btnOpenImg'),
    btnToggleEdit: $('btnToggleEdit'),
    btnBackdrop: $('btnBackdrop'),
    btnToggleInfo: $('btnToggleInfo'),
    moreMenuWrap: $('moreMenuWrap'),
    btnMoreMenu: $('btnMoreMenu'),
    moreMenu: $('moreMenu'),
    btnCopyImg: $('btnCopyImg'),
    btnQuickRotR: $('btnQuickRotR'),
    btnQuickRotL: $('btnQuickRotL'),
    btnSlideshow: $('btnSlideshow'),
    btnFullscreen: $('btnFullscreen'),
    btnPrintImg: $('btnPrintImg'),
    btnQuickExportPdf: $('btnQuickExportPdf'),
    btnRevealExplorer: $('btnRevealExplorer'),
    btnOpenBatch: $('btnOpenBatch'),
    btnOpenCalcColor: $('btnOpenCalcColor'),
    btnDeleteRecycle: $('btnDeleteRecycle'),
    btnSaveOpen: $('btnSaveOpen'),
    btnThemeToggle: $('btnThemeToggle'),

    editStrip: $('editStrip'),
    inkPalette: $('inkPalette'),
    selBrushSize: $('selBrushSize'),
    btnRotLeft: $('btnRotLeft'),
    btnRotRight: $('btnRotRight'),
    btnFlipH: $('btnFlipH'),
    btnFlipV: $('btnFlipV'),
    btnAdjustToggle: $('btnAdjustToggle'),
    btnUndo: $('btnUndo'),
    btnRedo: $('btnRedo'),
    btnResetEdits: $('btnResetEdits'),

    cropBar: $('cropBar'),
    cropRatioRow: $('cropRatioRow'),
    lblCropDims: $('lblCropDims'),
    btnApplyCrop: $('btnApplyCrop'),
    btnCancelCrop: $('btnCancelCrop'),

    adjustBar: $('adjustBar'),
    rngBright: $('rngBright'),
    valBright: $('valBright'),
    rngContrast: $('rngContrast'),
    valContrast: $('valContrast'),
    rngSat: $('rngSat'),
    valSat: $('valSat'),
    btnGrayToggle: $('btnGrayToggle'),
    btnResetAdjust: $('btnResetAdjust'),

    dropTarget: $('dropTarget'),
    deskViewport: $('deskViewport'),
    emptyState: $('emptyState'),
    btnEmptyOpen: $('btnEmptyOpen'),
    btnEmptyPaste: $('btnEmptyPaste'),
    btnEdgePrev: $('btnEdgePrev'),
    btnEdgeNext: $('btnEdgeNext'),
    stageWrap: $('stageWrap'),
    imgStage: $('imgStage'),
    viewCanvas: $('viewCanvas'),
    vectorCameraHost: $('vectorCameraHost'),
    vectorTileImg: $('vectorTileImg'),
    overlayCanvas: $('overlayCanvas'),
    loadingBadge: $('loadingBadge'),

    colorPill: $('colorPill'),
    colorSwatch: $('colorSwatch'),
    colorHex: $('colorHex'),
    colorRgb: $('colorRgb'),
    colorCmyk: $('colorCmyk'),

    infoRail: $('infoRail'),
    btnCloseInfo: $('btnCloseInfo'),
    histCanvas: $('histCanvas'),
    infoGrid: $('infoGrid'),

    filmstrip: $('filmstrip'),
    filmstripTrack: $('filmstripTrack'),
    statusText: $('statusText'),
    fileOpenInput: $('fileOpenInput'),

    modalExport: $('modalExport'),
    lblExportMeta: $('lblExportMeta'),
    inpExportName: $('inpExportName'),
    expFmtRow: $('expFmtRow'),
    expPdfPageWrap: $('expPdfPageWrap'),
    expPdfPageRow: $('expPdfPageRow'),
    expSizeGrid: $('expSizeGrid'),
    inpExpW: $('inpExpW'),
    inpExpH: $('inpExpH'),
    expQualWrap: $('expQualWrap'),
    lblExpQual: $('lblExpQual'),
    rngExpQual: $('rngExpQual'),
    btnSaveDirectDesktop: $('btnSaveDirectDesktop'),
    btnConfirmExport: $('btnConfirmExport'),

    modalText: $('modalText'),
    txtOverlayInput: $('txtOverlayInput'),
    chkTextBackdrop: $('chkTextBackdrop'),
    btnCommitText: $('btnCommitText'),
    toast: $('toast')
  };

  // ==========================================================================
  // UTILITIES
  // ==========================================================================
  let toastTimer = null;
  function showToast(msg, ms = 2500) {
    el.toast.textContent = msg;
    el.toast.classList.add('show');
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => el.toast.classList.remove('show'), ms);
  }

  function setStatus(msg) {
    if (el.statusText) el.statusText.textContent = msg;
  }

  function clamp(v, lo, hi) {
    return Math.max(lo, Math.min(hi, v));
  }

  function formatBytes(b) {
    if (!b || b < 0) return '0 B';
    if (b < 1024) return b + ' B';
    if (b < 1048576) return (b / 1024).toFixed(1) + ' KB';
    return (b / 1048576).toFixed(2) + ' MB';
  }

  function gcd(a, b) {
    return b === 0 ? a : gcd(b, a % b);
  }

  function formatAspect(w, h) {
    if (!w || !h) return '—';
    const g = gcd(w, h);
    const rw = Math.round(w / g), rh = Math.round(h / g);
    if (rw <= 24 && rh <= 24) return `${rw}:${rh}`;
    return (w / h).toFixed(2) + ':1';
  }

  function rgbToHex(r, g, b) {
    return '#' + [r, g, b].map((x) => x.toString(16).padStart(2, '0')).join('').toUpperCase();
  }

  function rgbToCmyk(r, g, b) {
    const rn = r / 255, gn = g / 255, bn = b / 255;
    const k = 1 - Math.max(rn, gn, bn);
    if (k >= 0.999) return '0, 0, 0, 100';
    const c = Math.round(((1 - rn - k) / (1 - k)) * 100);
    const m = Math.round(((1 - gn - k) / (1 - k)) * 100);
    const y = Math.round(((1 - bn - k) / (1 - k)) * 100);
    return `${c}, ${m}, ${y}, ${Math.round(k * 100)}`;
  }

  function applyTheme(theme) {
    const t = theme === 'light' ? 'light' : 'dark';
    document.documentElement.setAttribute('data-theme', t);
    const meta = document.querySelector('meta[name="theme-color"]');
    if (meta) meta.setAttribute('content', t === 'light' ? '#FFFFFF' : '#16171A');
    try { localStorage.setItem(LS_THEME, t); } catch (_) {}
  }

  function applyBackdrop(idx) {
    state.backdropIdx = idx % 4;
    const cls = ['backdrop-dark', 'backdrop-checker', 'backdrop-light', 'backdrop-black'];
    el.deskViewport.classList.remove(...cls);
    el.deskViewport.classList.add(cls[state.backdropIdx]);
  }

  function getFilterString() {
    const { bright, contrast, sat, gray } = state.adj;
    const parts = [];
    if (bright !== 100) parts.push(`brightness(${bright}%)`);
    if (contrast !== 100) parts.push(`contrast(${contrast}%)`);
    if (sat !== 100) parts.push(`saturate(${sat}%)`);
    if (gray) parts.push('grayscale(100%)');
    return parts.length ? parts.join(' ') : 'none';
  }

  function cloneCanvas(src) {
    const c = document.createElement('canvas');
    c.width = src.width;
    c.height = src.height;
    c.getContext('2d').drawImage(src, 0, 0);
    return c;
  }

  function pushUndoSnapshot(isRasterEdit = true) {
    if (!state.origCanvas.width && state.baseCanvas.width) {
      state.origCanvas.width = state.baseCanvas.width;
      state.origCanvas.height = state.baseCanvas.height;
      state.origCanvas.getContext('2d').drawImage(state.baseCanvas, 0, 0);
    }
    state.undoStack.push({
      canvas: cloneCanvas(state.baseCanvas),
      vecMatrix: state.vecMatrix.slice(),
      hasRasterEdits: state.hasRasterEdits
    });
    if (state.undoStack.length > 14) state.undoStack.shift();
    state.redoStack = [];
    state.hasEdits = true;
    if (isRasterEdit) state.hasRasterEdits = true;
    updateUndoUI();
  }

  function updateUndoUI() {
    el.btnUndo.style.opacity = state.undoStack.length ? '1' : '0.35';
    el.btnRedo.style.opacity = state.redoStack.length ? '1' : '0.35';
  }

  // ==========================================================================
  // LOADING IMAGES (DESKTOP 62-FORMAT BRIDGE + STANDALONE WEB PWA)
  // ==========================================================================
  function loadImgElement(src) {
    return new Promise((resolve, reject) => {
      const img = new Image();
      img.onload = () => resolve(img);
      img.onerror = reject;
      img.src = src;
    });
  }

  const VECTOR_EXTS = new Set([
    'SVG', 'SVGZ', 'AI', 'AIT', 'EPS', 'EPSF', 'EPSI', 'PS', 'PDF',
    'CDR', 'CDT', 'CMX', 'CCX', 'DES', 'AFDESIGN', 'AFPUB', 'AF',
    'INDD', 'INDT', 'IDML', 'DWG', 'DWT', 'DXF', 'DWFX', 'DWF', 'DGN',
    'WMF', 'EMF', 'STEP', 'STP', 'IGES', 'IGS', 'IFC'
  ]);
  function isVectorItem(item) {
    return !!(item && VECTOR_EXTS.has(String(item.ext || '').toUpperCase()));
  }

  async function fetchDesktopImageUrl(idx) {
    if (state.prefetchMap.has(idx)) return state.prefetchMap.get(idx);
    const resp = await fetch(`/api/img?t=${encodeURIComponent(SESSION_TOKEN)}&i=${idx}`);
    if (!resp.ok) throw new Error(await resp.text());
    const tier = resp.headers.get('X-Decode-Tier') || '';
    const rawInfo = resp.headers.get('X-Design-Info') || '';
    let designInfo = '';
    try { designInfo = rawInfo ? decodeURIComponent(rawInfo) : ''; } catch (_) { designInfo = rawInfo; }
    const blob = await resp.blob();
    const mime = (resp.headers.get('Content-Type') || blob.type || '').toLowerCase();
    const svgText = mime.includes('image/svg') ? await blob.text() : null;
    const blobUrl = URL.createObjectURL(blob);
    const entry = { blobUrl, tier, designInfo, mime, svgText };
    state.prefetchMap.set(idx, entry);
    // Keep prefetch cache ultra-lean (only current + prev + next) so RAM stays minimal!
    if (state.prefetchMap.size > 3) {
      const firstKey = state.prefetchMap.keys().next().value;
      if (firstKey !== idx) {
        URL.revokeObjectURL(state.prefetchMap.get(firstKey).blobUrl);
        state.prefetchMap.delete(firstKey);
      }
    }
    return entry;
  }

  // ==========================================================================
  // TRUE INFINITE-RESOLUTION VECTOR ENGINE (Shadow DOM SVG + AI/PDF Direct2D Tiles)
  // ==========================================================================
  let vectorShadowRoot = null;

  function parseSvgLength(raw) {
    if (!raw) return 0;
    const s = String(raw).trim();
    if (!s || s.endsWith('%')) return 0;
    const m = s.match(/^([+-]?(?:\d+\.?\d*|\.\d+)(?:e[+-]?\d+)?)\s*([a-z]*)$/i);
    if (!m) return 0;
    const n = parseFloat(m[1]);
    if (!Number.isFinite(n) || n <= 0) return 0;
    const u = (m[2] || 'px').toLowerCase();
    if (u === 'pt') return n * (96 / 72);
    if (u === 'mm') return n * (96 / 25.4);
    if (u === 'cm') return n * (96 / 2.54);
    if (u === 'in') return n * 96;
    if (u === 'pc') return n * 16;
    return n;
  }

  function sanitizeSvgNode(root) {
    const blocked = root.querySelectorAll('script, iframe, object, embed, foreignObject');
    blocked.forEach((n) => n.remove());
    const all = [root, ...root.querySelectorAll('*')];
    for (let i = 0; i < all.length; i++) {
      const node = all[i];
      const attrs = Array.from(node.attributes || []);
      for (let j = 0; j < attrs.length; j++) {
        const name = attrs[j].name.toLowerCase();
        const val = String(attrs[j].value || '').trim().toLowerCase();
        if (name.startsWith('on')) {
          node.removeAttribute(attrs[j].name);
        } else if ((name === 'href' || name === 'xlink:href') && val.startsWith('javascript:')) {
          node.removeAttribute(attrs[j].name);
        }
      }
    }
  }

  function clearLiveVectorLayers() {
    state.vecSvg = null;
    if (vectorShadowRoot) vectorShadowRoot.replaceChildren();
    if (el.vectorCameraHost) el.vectorCameraHost.hidden = true;
    if (el.viewCanvas) el.viewCanvas.classList.remove('vec-hidden');
    clearVectorTile();
  }

  function clearVectorTile() {
    if (state.tileTimer) { clearTimeout(state.tileTimer); state.tileTimer = null; }
    if (state.tileAbort) { try { state.tileAbort.abort(); } catch (_) {} state.tileAbort = null; }
    if (state.tileBlobUrl) { URL.revokeObjectURL(state.tileBlobUrl); state.tileBlobUrl = null; }
    if (el.vectorTileImg) {
      el.vectorTileImg.hidden = true;
      el.vectorTileImg.removeAttribute('src');
    }
  }

  function mountLiveSvgVector(svgText) {
    try {
      const parser = new DOMParser();
      const doc = parser.parseFromString(svgText, 'image/svg+xml');
      if (doc.querySelector('parsererror')) return null;
      const srcSvg = doc.documentElement;
      if (!srcSvg || srcSvg.localName.toLowerCase() !== 'svg') return null;

      sanitizeSvgNode(srcSvg);

      let vbX = 0, vbY = 0, vbW = 0, vbH = 0;
      const vbAttr = srcSvg.getAttribute('viewBox');
      if (vbAttr) {
        const parts = vbAttr.trim().split(/[\s,]+/).map(Number);
        if (parts.length === 4 && parts.every(Number.isFinite) && parts[2] > 0 && parts[3] > 0) {
          [vbX, vbY, vbW, vbH] = parts;
        }
      }
      if (vbW <= 0 || vbH <= 0) {
        const pw = parseSvgLength(srcSvg.getAttribute('width'));
        const ph = parseSvgLength(srcSvg.getAttribute('height'));
        vbX = 0; vbY = 0;
        vbW = pw > 0 ? pw : 1000;
        vbH = ph > 0 ? ph : 1000;
      }

      // Build lightweight 1024px raster backup (only ~4 MB vs 24 MB!) for Histogram/Eyedropper; live Shadow DOM SVG renders at infinite DPI!
      const targetMax = 1024;
      const rScale = targetMax / Math.max(vbW, vbH, 1e-6);
      const natW = Math.max(64, Math.round(vbW * rScale));
      const natH = Math.max(64, Math.round(vbH * rScale));

      const rasterClone = srcSvg.cloneNode(true);
      rasterClone.setAttribute('xmlns', 'http://www.w3.org/2000/svg');
      rasterClone.setAttribute('viewBox', `${vbX} ${vbY} ${vbW} ${vbH}`);
      rasterClone.setAttribute('width', String(natW));
      rasterClone.setAttribute('height', String(natH));
      rasterClone.setAttribute('preserveAspectRatio', 'xMidYMid meet');
      const rasterXml = new XMLSerializer().serializeToString(rasterClone);

      // Prepare live infinite-zoom vector SVG inside isolated Shadow DOM (zero CSS/ID leaks!)
      const liveSvg = document.importNode(srcSvg, true);
      liveSvg.setAttribute('viewBox', `${vbX} ${vbY} ${vbW} ${vbH}`);
      liveSvg.setAttribute('width', '100%');
      liveSvg.setAttribute('height', '100%');
      liveSvg.setAttribute('preserveAspectRatio', 'none');
      liveSvg.style.width = '100%';
      liveSvg.style.height = '100%';
      liveSvg.style.display = 'block';

      const gWrap = document.createElementNS('http://www.w3.org/2000/svg', 'g');
      const keepDirect = new Set(['defs', 'style', 'title', 'desc', 'metadata']);
      const children = Array.from(liveSvg.childNodes);
      for (let i = 0; i < children.length; i++) {
        const ch = children[i];
        if (ch.nodeType === 1 && keepDirect.has(ch.localName.toLowerCase())) continue;
        gWrap.appendChild(ch);
      }
      liveSvg.appendChild(gWrap);

      if (!vectorShadowRoot && el.vectorCameraHost) {
        vectorShadowRoot = el.vectorCameraHost.attachShadow({ mode: 'open' });
      }
      if (vectorShadowRoot) {
        const styleTag = document.createElement('style');
        styleTag.textContent = ':host{display:block;overflow:hidden;pointer-events:none;}svg{display:block;width:100%;height:100%;}';
        vectorShadowRoot.replaceChildren(styleTag, liveSvg);
      }

      state.vecSvg = { svgEl: liveSvg, gEl: gWrap, vbX, vbY, vbW, vbH };
      return { natW, natH, rasterXml };
    } catch (_) {
      return null;
    }
  }

  function computeVisibleStageSlice(dispW, dispH) {
    const vpW = Math.max(1, el.deskViewport.clientWidth);
    const vpH = Math.max(1, el.deskViewport.clientHeight);
    const stageLeft = (vpW - dispW) / 2 + Math.round(state.panX);
    const stageTop = (vpH - dispH) / 2 + Math.round(state.panY);
    const visL = clamp(Math.floor(-stageLeft), 0, dispW);
    const visT = clamp(Math.floor(-stageTop), 0, dispH);
    const visR = clamp(Math.ceil(vpW - stageLeft), 0, dispW);
    const visB = clamp(Math.ceil(vpH - stageTop), 0, dispH);
    return { visL, visT, visW: Math.max(0, visR - visL), visH: Math.max(0, visB - visT) };
  }

  function updateLiveVectorCamera(dispW, dispH) {
    const v = state.vecSvg;
    if (!v || !el.vectorCameraHost) return;
    const { visL, visT, visW, visH } = computeVisibleStageSlice(dispW, dispH);
    if (visW < 1 || visH < 1) {
      el.vectorCameraHost.hidden = true;
      return;
    }
    const [m11, m12, m21, m22] = state.vecMatrix;
    const outW = Math.abs(m11) * v.vbW + Math.abs(m12) * v.vbH;
    const outH = Math.abs(m21) * v.vbW + Math.abs(m22) * v.vbH;
    const cx = v.vbX + v.vbW / 2;
    const cy = v.vbY + v.vbH / 2;
    v.gEl.setAttribute('transform', `translate(${outW / 2} ${outH / 2}) matrix(${m11} ${m21} ${m12} ${m22} 0 0) translate(${-cx} ${-cy})`);

    const sliceX = (visL / dispW) * outW;
    const sliceY = (visT / dispH) * outH;
    const sliceW = (visW / dispW) * outW;
    const sliceH = (visH / dispH) * outH;
    v.svgEl.setAttribute('viewBox', `${sliceX} ${sliceY} ${sliceW} ${sliceH}`);
    v.svgEl.style.filter = getFilterString();

    el.vectorCameraHost.style.left = visL + 'px';
    el.vectorCameraHost.style.top = visT + 'px';
    el.vectorCameraHost.style.width = visW + 'px';
    el.vectorCameraHost.style.height = visH + 'px';
    el.vectorCameraHost.hidden = false;
    el.viewCanvas.classList.add('vec-hidden');
  }

  function scheduleAiPdfVectorTile(dispW, dispH) {
    const item = state.items[state.currentIdx];
    const canTile = !!(
      DESKTOP_MODE && SESSION_TOKEN && item && !item.url && !state.hasEdits &&
      (state.decodeTier === 'AI-Vector' || state.decodeTier === 'PDF-Vector')
    );
    const zoomedPastNative = dispW > state.baseCanvas.width * 1.05 || dispH > state.baseCanvas.height * 1.05;
    if (!canTile || !zoomedPastNative) {
      clearVectorTile();
      return;
    }
    if (el.vectorTileImg) el.vectorTileImg.hidden = true;
    if (state.tileTimer) clearTimeout(state.tileTimer);
    const reqIdx = state.currentIdx;
    const seq = ++state.tileSeq;
    state.tileTimer = setTimeout(async () => {
      state.tileTimer = null;
      if (seq !== state.tileSeq || state.currentIdx !== reqIdx || state.hasEdits) return;
      const { visL, visT, visW, visH } = computeVisibleStageSlice(dispW, dispH);
      if (visW < 8 || visH < 8) return;
      const sx = visL / dispW, sy = visT / dispH, sw = visW / dispW, sh = visH / dispH;
      const dpr = Math.min(window.devicePixelRatio || 1, 2);
      const dw = Math.max(64, Math.min(3200, Math.round(visW * dpr)));
      const dh = Math.max(64, Math.min(3200, Math.round(visH * dpr)));
      if (state.tileAbort) { try { state.tileAbort.abort(); } catch (_) {} }
      const ac = new AbortController();
      state.tileAbort = ac;
      try {
        const url = `/api/tile?t=${encodeURIComponent(SESSION_TOKEN)}&i=${reqIdx}&sx=${sx.toFixed(6)}&sy=${sy.toFixed(6)}&sw=${sw.toFixed(6)}&sh=${sh.toFixed(6)}&dw=${dw}&dh=${dh}`;
        const resp = await fetch(url, { signal: ac.signal });
        if (!resp.ok || resp.status === 204) return;
        const blob = await resp.blob();
        if (seq !== state.tileSeq || state.currentIdx !== reqIdx || state.hasEdits) return;
        if (state.tileBlobUrl) URL.revokeObjectURL(state.tileBlobUrl);
        state.tileBlobUrl = URL.createObjectURL(blob);
        el.vectorTileImg.src = state.tileBlobUrl;
        el.vectorTileImg.style.left = visL + 'px';
        el.vectorTileImg.style.top = visT + 'px';
        el.vectorTileImg.style.width = visW + 'px';
        el.vectorTileImg.style.height = visH + 'px';
        el.vectorTileImg.style.filter = getFilterString();
        el.vectorTileImg.hidden = false;
      } catch (_) {}
    }, 90);
  }

  function prefetchNeighbor(idx) {
    if (!DESKTOP_MODE || idx < 0 || idx >= state.items.length || state.prefetchMap.has(idx)) return;
    fetchDesktopImageUrl(idx).catch(() => {});
  }

  async function showItemAt(idx) {
    if (!state.items.length || idx < 0 || idx >= state.items.length) return;
    state.currentIdx = idx;
    const item = state.items[idx];

    el.emptyState.hidden = true;
    el.stageWrap.hidden = false;
    el.navControls.hidden = false;
    el.btnToggleEdit.hidden = false;
    el.btnBackdrop.hidden = false;
    el.btnToggleInfo.hidden = false;
    el.moreMenuWrap.hidden = false;
    el.btnSaveOpen.hidden = false;

    const multi = state.items.length > 1;
    el.folderNavGroup.hidden = !multi;
    el.btnEdgePrev.hidden = !multi;
    el.btnEdgeNext.hidden = !multi;
    el.lblImgPos.textContent = `${idx + 1} / ${state.items.length}`;

    el.imgFileName.textContent = item.name;
    el.imgFileName.title = item.name;
    document.title = `${item.name} — NillyView Pro`;

    // Reset per-image edit buffer & live vector layers
    state.undoStack = [];
    state.redoStack = [];
    state.hasEdits = false;
    state.hasRasterEdits = false;
    state.vecMatrix = [1, 0, 0, 1];
    state.cropRect = null;
    state.adj = { bright: 100, contrast: 100, sat: 100, gray: false };
    clearLiveVectorLayers();
    syncAdjustSliders();
    updateUndoUI();

    el.loadingBadge.hidden = false;
    setStatus(`Φόρτωση ${item.name}…`);

    try {
      let srcUrl = item.url;
      let svgText = null;
      state.decodeTier = 'Web';
      state.designInfo = '';
      if (DESKTOP_MODE && SESSION_TOKEN && !item.url) {
        const fetched = await fetchDesktopImageUrl(idx);
        srcUrl = fetched.blobUrl;
        svgText = fetched.svgText || null;
        state.decodeTier = fetched.tier;
        state.designInfo = fetched.designInfo || '';
      } else if (item.file && /^SVG$/i.test(item.ext)) {
        try { svgText = await item.file.text(); } catch (_) {}
      }

      let natW = 1200, natH = 900;
      let tempRasterBlobUrl = null;
      if (svgText) {
        const mounted = mountLiveSvgVector(svgText);
        if (mounted) {
          natW = mounted.natW;
          natH = mounted.natH;
          tempRasterBlobUrl = URL.createObjectURL(new Blob([mounted.rasterXml], { type: 'image/svg+xml' }));
        }
      }

      let img = null;
      try {
        img = await loadImgElement(tempRasterBlobUrl || srcUrl);
      } finally {
        if (tempRasterBlobUrl) URL.revokeObjectURL(tempRasterBlobUrl);
      }

      if (!state.vecSvg) {
        natW = img.naturalWidth || 1200;
        natH = img.naturalHeight || 900;
      }

      state.baseCanvas.width = natW;
      state.baseCanvas.height = natH;
      const bctx = state.baseCanvas.getContext('2d');
      bctx.imageSmoothingEnabled = true;
      bctx.imageSmoothingQuality = 'high';
      bctx.clearRect(0, 0, natW, natH);
      bctx.drawImage(img, 0, 0, natW, natH);

      // Lazily allocate origCanvas only on first edit (saves 24-48 MB RAM while viewing!)
      state.origCanvas.width = 0;
      state.origCanvas.height = 0;

      // Auto-enable checkerboard backdrop for transparent SVG/PNG/ICO if user is on default dark? Keep user choice, or show crisp canvas!
      state.fitMode = true;
      state.panX = 0;
      state.panY = 0;
      renderStage(true);
      updateQuickSpecAndStatus();
      updateFilmstripActive();

      // Load EXIF metadata + histogram asynchronously (non-blocking!)
      if (DESKTOP_MODE && SESSION_TOKEN && !item.url) {
        fetch(`/api/meta?t=${encodeURIComponent(SESSION_TOKEN)}&i=${idx}`)
          .then((r) => (r.ok ? r.json() : null))
          .then((meta) => {
            if (state.currentIdx === idx) {
              state.meta = meta;
              if (!el.infoRail.hidden) renderInfoPanel();
            }
          })
          .catch(() => {});
        // Background pre-fetch next & prev image for 0 ms instant browsing!
        setTimeout(() => {
          prefetchNeighbor(idx + 1);
          prefetchNeighbor(idx - 1);
        }, 120);
      } else {
        state.meta = {
          name: item.name,
          ext: item.ext,
          size: item.size,
          width: natW,
          height: natH,
          dpiX: 96,
          dpiY: 96
        };
        if (!el.infoRail.hidden) renderInfoPanel();
      }
    } catch (err) {
      console.error('Image load error:', err);
      showToast(`Αδυναμία εμφάνισης: ${item.name}`);
      setStatus(`Σφάλμα φόρτωσης (${item.name})`);
    } finally {
      el.loadingBadge.hidden = true;
    }
  }

  function updateQuickSpecAndStatus() {
    const item = state.items[state.currentIdx];
    if (!item) return;
    const w = state.baseCanvas.width, h = state.baseCanvas.height;
    const sz = item.size ? formatBytes(item.size) : '';
    const tierTxt = state.decodeTier ? ` · ${state.decodeTier}` : '';
    if (isVectorItem(item)) {
      const mmMatch = state.designInfo && state.designInfo.match(/(\d+(?:\.\d+)?×\d+(?:\.\d+)?\s*mm)/i);
      const dimTag = mmMatch ? mmMatch[1] : 'Vector';
      const spec = `${dimTag}${sz ? ' · ' + sz : ''} · ${item.ext}`;
      el.imgQuickSpec.textContent = spec;
      el.imgQuickSpec.hidden = false;
      const extraInfo = state.designInfo ? ` · ${state.designInfo}` : '';
      setStatus(`${item.name} · Vector${extraInfo}${sz ? ' · ' + sz : ''}${tierTxt}`);
    } else {
      const mp = ((w * h) / 1000000).toFixed(1);
      const spec = `${w} × ${h} px${sz ? ' · ' + sz : ''} · ${item.ext}`;
      el.imgQuickSpec.textContent = spec;
      el.imgQuickSpec.hidden = false;
      setStatus(`${item.name} · ${w}×${h} px (${mp} MP · ${formatAspect(w, h)})${sz ? ' · ' + sz : ''}${tierTxt}`);
    }
    if (!el.infoRail.hidden) renderInfoPanel();
  }

  // ==========================================================================
  // CANVAS RENDERING, ZOOM & PAN
  // ==========================================================================
  function renderStage(recalcFit = false) {
    const w = state.baseCanvas.width, h = state.baseCanvas.height;
    if (!w || !h) return;

    const useLiveSvg = !!(state.vecSvg && !state.hasRasterEdits);
    if (useLiveSvg) {
      // Zero GPU canvas RAM while Shadow DOM infinite-zoom SVG is active!
      if (el.viewCanvas.width !== 1 || el.viewCanvas.height !== 1) {
        el.viewCanvas.width = 1;
        el.viewCanvas.height = 1;
      }
    } else {
      el.viewCanvas.width = w;
      el.viewCanvas.height = h;
      const ctx = el.viewCanvas.getContext('2d');
      ctx.clearRect(0, 0, w, h);
      ctx.filter = getFilterString();
      ctx.drawImage(state.baseCanvas, 0, 0);
      ctx.filter = 'none';
    }

    // Allocate overlayCanvas pixels ONLY when editing/drawing (4 bytes while viewing instead of 24-48 MB!)
    const needOverlay = !!(state.editOpen || state.tool !== 'pan' || state.draftShape);
    if (needOverlay) {
      if (el.overlayCanvas.width !== w || el.overlayCanvas.height !== h) {
        el.overlayCanvas.width = w;
        el.overlayCanvas.height = h;
      }
    } else if (el.overlayCanvas.width !== 1 || el.overlayCanvas.height !== 1) {
      el.overlayCanvas.width = 1;
      el.overlayCanvas.height = 1;
    }

    if (state.fitMode || recalcFit) {
      const pad = window.innerWidth <= 820 ? 18 : 44;
      const availW = Math.max(200, el.deskViewport.clientWidth - pad);
      const availH = Math.max(200, el.deskViewport.clientHeight - pad);
      state.zoom = Math.min(availW / w, availH / h, 1.0);
      if (w < 300 && h < 300) {
        // Small icons/SVGs fit nicely up to 2x so they aren't microscopic
        state.zoom = Math.min(availW / w, availH / h, 2.0);
      }
      state.panX = 0;
      state.panY = 0;
    }

    applyStageTransform();
    drawOverlay();
    if (!el.infoRail.hidden) drawHistogram();
  }

  function applyStageTransform() {
    const w = state.baseCanvas.width, h = state.baseCanvas.height;
    if (!w || !h) return;
    const dispW = Math.max(1, Math.round(w * state.zoom));
    const dispH = Math.max(1, Math.round(h * state.zoom));
    el.imgStage.style.width = dispW + 'px';
    el.imgStage.style.height = dispH + 'px';
    el.viewCanvas.style.width = dispW + 'px';
    el.viewCanvas.style.height = dispH + 'px';
    el.imgStage.style.transform = `translate(${Math.round(state.panX)}px, ${Math.round(state.panY)}px)`;
    const curItem = state.items[state.currentIdx];
    const useLiveSvg = !!(state.vecSvg && !state.hasRasterEdits);
    if (useLiveSvg) {
      clearVectorTile();
      updateLiveVectorCamera(dispW, dispH);
    } else {
      if (el.vectorCameraHost) el.vectorCameraHost.hidden = true;
      el.viewCanvas.classList.remove('vec-hidden');
      scheduleAiPdfVectorTile(dispW, dispH);
    }
    el.viewCanvas.classList.toggle('pixelated', !isVectorItem(curItem) && state.zoom >= 2.5);
    el.lblZoom.textContent = state.fitMode ? 'Fit' : Math.round(state.zoom * 100) + '%';
  }

  function setZoom(newZoom, fit = false) {
    state.fitMode = fit;
    if (fit) {
      renderStage(true);
    } else {
      const curItem = state.items[state.currentIdx];
      const maxZoom = isVectorItem(curItem) ? 32.0 : 12.0;
      state.zoom = clamp(newZoom, 0.08, maxZoom);
      applyStageTransform();
    }
  }

  // ==========================================================================
  // FILMSTRIP THUMBNAILS
  // ==========================================================================
  function buildFilmstrip() {
    el.filmstripTrack.innerHTML = '';
    const limit = Math.min(state.items.length, 250);
    for (let i = 0; i < limit; i++) {
      const it = state.items[i];
      const btn = document.createElement('button');
      btn.className = 'film-item' + (i === state.currentIdx ? ' active' : '');
      btn.dataset.idx = String(i);
      btn.title = it.name;
      const src = (DESKTOP_MODE && SESSION_TOKEN && !it.url)
        ? `/api/thumb?t=${encodeURIComponent(SESSION_TOKEN)}&i=${i}`
        : it.url;
      const imgEl = document.createElement('img');
      imgEl.loading = 'lazy';
      imgEl.src = src;
      imgEl.alt = '';
      const extEl = document.createElement('span');
      extEl.className = 'film-ext';
      extEl.textContent = String(it.ext || '').slice(0, 8);
      btn.appendChild(imgEl);
      btn.appendChild(extEl);
      btn.addEventListener('click', () => showItemAt(i));
      el.filmstripTrack.appendChild(btn);
    }
  }

  function updateFilmstripActive() {
    if (el.filmstrip.hidden) return;
    const nodes = el.filmstripTrack.querySelectorAll('.film-item');
    nodes.forEach((n) => {
      const active = Number(n.dataset.idx) === state.currentIdx;
      n.classList.toggle('active', active);
      if (active) n.scrollIntoView({ behavior: 'smooth', inline: 'center', block: 'nearest' });
    });
  }

  // ==========================================================================
  // PREPRESS & EXIF INSPECTOR + RGB HISTOGRAM
  // ==========================================================================
  function renderInfoPanel() {
    const w = state.baseCanvas.width, h = state.baseCanvas.height;
    const m = state.meta || {};
    const dpi = m.dpiX && m.dpiX > 1 ? m.dpiX : 300;
    const mmW = (w / 300) * 25.4;
    const mmH = (h / 300) * 25.4;
    const mp = ((w * h) / 1000000).toFixed(2);

    const curItem = state.items[state.currentIdx];
    const isVec = isVectorItem(curItem);
    const rows = [
      ['Αρχείο', m.name || (curItem?.name || '—')],
      ['Μορφή', (m.ext || '—') + (state.decodeTier ? ` (${state.decodeTier})` : '')]
    ];
    if (isVec) {
      rows.push(['Τύπος', state.designInfo ? `Vector · ${state.designInfo}` : 'Vector (Διανυσματικό)']);
      rows.push(['Αναλογία', formatAspect(w, h)]);
    } else {
      rows.push(['Διαστάσεις (px)', `${w} × ${h} px (${mp} MP)`]);
      rows.push(['Αναλογία', formatAspect(w, h)]);
      rows.push(['Εκτύπωση @ 300 DPI', `${mmW.toFixed(1)} × ${mmH.toFixed(1)} mm (${(mmW / 10).toFixed(1)} × ${(mmH / 10).toFixed(1)} cm)`]);
    }
    rows.push(['Μέγεθος δίσκου', formatBytes(m.size || 0)]);
    if (m.pixelFormat) rows.push(['Χρωματικός χώρος', m.pixelFormat]);
    if (m.dpiX && m.dpiX !== 96) rows.push(['Ενσωματωμένο DPI', `${m.dpiX} × ${m.dpiY} DPI`]);
    if (m.cameraMake || m.cameraModel) rows.push(['Κάμερα', `${m.cameraMake || ''} ${m.cameraModel || ''}`.trim()]);
    if (m.lens) rows.push(['Φακός', m.lens]);
    const expParts = [m.focal, m.aperture, m.shutter, m.iso ? 'ISO ' + m.iso : ''].filter(Boolean);
    if (expParts.length) rows.push(['Έκθεση (EXIF)', expParts.join(' · ')]);
    if (m.dateTaken) rows.push(['Ημ. λήψης', m.dateTaken]);
    if (m.mtime) rows.push(['Τροποποίηση', m.mtime]);

    el.infoGrid.innerHTML = rows.map(([k, v]) => `<div class="info-row"><span>${k}</span><strong>${escapeHtml(v)}</strong></div>`).join('');
    drawHistogram();
  }

  function escapeHtml(s) {
    return String(s || '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  }

  function drawHistogram() {
    const cv = el.histCanvas;
    const ctx = cv.getContext('2d');
    ctx.clearRect(0, 0, cv.width, cv.height);
    const w = state.baseCanvas.width, h = state.baseCanvas.height;
    if (!w || !h) return;

    // Sample down to <= 240px for sub-3ms real-time histogram!
    const s = Math.min(1, 240 / Math.max(w, h));
    const sw = Math.max(1, Math.round(w * s)), sh = Math.max(1, Math.round(h * s));
    const tmp = document.createElement('canvas');
    tmp.width = sw; tmp.height = sh;
    const tctx = tmp.getContext('2d');
    tctx.filter = getFilterString();
    tctx.drawImage(state.baseCanvas, 0, 0, sw, sh);
    const data = tctx.getImageData(0, 0, sw, sh).data;

    const rB = new Uint32Array(64), gB = new Uint32Array(64), bB = new Uint32Array(64);
    for (let i = 0; i < data.length; i += 4) {
      if (data[i + 3] < 16) continue;
      rB[data[i] >> 2]++;
      gB[data[i + 1] >> 2]++;
      bB[data[i + 2] >> 2]++;
    }
    let peak = 1;
    for (let i = 0; i < 64; i++) peak = Math.max(peak, rB[i], gB[i], bB[i]);

    const drawChan = (bins, fill) => {
      ctx.fillStyle = fill;
      const bw = cv.width / 64;
      for (let i = 0; i < 64; i++) {
        const bh = (bins[i] / peak) * (cv.height - 4);
        ctx.fillRect(i * bw, cv.height - bh, bw + 0.5, bh);
      }
    };
    ctx.globalCompositeOperation = 'lighter';
    drawChan(rB, 'rgba(239, 68, 68, 0.55)');
    drawChan(gB, 'rgba(16, 185, 129, 0.55)');
    drawChan(bB, 'rgba(59, 130, 246, 0.60)');
    ctx.globalCompositeOperation = 'source-over';
  }

  // ==========================================================================
  // QUICK EDITING (ROTATE, FLIP, CROP, BLUR, ARROW, RECT, PEN, TEXT, EYEDROPPER)
  // ==========================================================================
  function setTool(t) {
    state.tool = t;
    el.editStrip.querySelectorAll('.tool-btn').forEach((b) => b.classList.toggle('active', b.dataset.tool === t));
    el.cropBar.hidden = t !== 'crop';
    el.colorPill.hidden = t !== 'eyedropper';

    el.overlayCanvas.classList.remove('pan-cursor', 'cross-cursor');
    if (t === 'pan') el.overlayCanvas.classList.add('pan-cursor');
    else el.overlayCanvas.classList.add('cross-cursor');

    if (t === 'crop') {
      const w = state.baseCanvas.width, h = state.baseCanvas.height;
      state.cropRect = { x: Math.round(w * 0.1), y: Math.round(h * 0.1), w: Math.round(w * 0.8), h: Math.round(h * 0.8) };
      enforceCropAspect();
    } else {
      state.cropRect = null;
    }
    drawOverlay();
  }

  function enforceCropAspect() {
    if (!state.cropRect || !state.cropRatio) { updateCropLabel(); return; }
    const w = state.baseCanvas.width, h = state.baseCanvas.height;
    let cw = state.cropRect.w;
    let ch = Math.round(cw / state.cropRatio);
    if (state.cropRect.y + ch > h) {
      ch = h - state.cropRect.y;
      cw = Math.round(ch * state.cropRatio);
    }
    state.cropRect.w = clamp(cw, 16, w - state.cropRect.x);
    state.cropRect.h = clamp(ch, 16, h - state.cropRect.y);
    updateCropLabel();
  }

  function updateCropLabel() {
    if (!state.cropRect) { el.lblCropDims.textContent = ''; return; }
    el.lblCropDims.textContent = `${Math.round(state.cropRect.w)} × ${Math.round(state.cropRect.h)} px`;
  }

  function applyCrop() {
    if (!state.cropRect) return;
    const { x, y, w, h } = state.cropRect;
    const cw = Math.max(8, Math.round(w)), ch = Math.max(8, Math.round(h));
    const cx = clamp(Math.round(x), 0, state.baseCanvas.width - cw);
    const cy = clamp(Math.round(y), 0, state.baseCanvas.height - ch);
    pushUndoSnapshot();
    const cut = document.createElement('canvas');
    cut.width = cw; cut.height = ch;
    cut.getContext('2d').drawImage(state.baseCanvas, cx, cy, cw, ch, 0, 0, cw, ch);
    state.baseCanvas.width = cw;
    state.baseCanvas.height = ch;
    state.baseCanvas.getContext('2d').drawImage(cut, 0, 0);
    setTool('pan');
    renderStage(true);
    updateQuickSpecAndStatus();
    showToast(`Περικοπή: ${cw} × ${ch} px`);
  }

  function transformImage(kind) {
    const w = state.baseCanvas.width, h = state.baseCanvas.height;
    if (!w || !h) return;
    pushUndoSnapshot(false);
    // Keep live SVG vector orientation 100% lossless via 2x2 orthogonal matrix multiplication!
    const [a, b, c, d] = state.vecMatrix;
    if (kind === 'rotR') state.vecMatrix = [-c, -d, a, b];
    else if (kind === 'rotL') state.vecMatrix = [c, d, -a, -b];
    else if (kind === 'flipH') state.vecMatrix = [-a, -b, c, d];
    else if (kind === 'flipV') state.vecMatrix = [a, b, -c, -d];
    const tmp = document.createElement('canvas');
    const rot90 = kind === 'rotR' || kind === 'rotL';
    tmp.width = rot90 ? h : w;
    tmp.height = rot90 ? w : h;
    const ctx = tmp.getContext('2d');
    ctx.translate(tmp.width / 2, tmp.height / 2);
    if (kind === 'rotR') ctx.rotate(Math.PI / 2);
    else if (kind === 'rotL') ctx.rotate(-Math.PI / 2);
    else if (kind === 'flipH') ctx.scale(-1, 1);
    else if (kind === 'flipV') ctx.scale(1, -1);
    ctx.drawImage(state.baseCanvas, -w / 2, -h / 2);

    state.baseCanvas.width = tmp.width;
    state.baseCanvas.height = tmp.height;
    state.baseCanvas.getContext('2d').drawImage(tmp, 0, 0);
    state.panX = 0;
    state.panY = 0;
    renderStage(true);
    updateQuickSpecAndStatus();
    if (kind === 'rotR') showToast('Περιστροφή 90° Δεξιά (Ctrl+S για αποθήκευση)', 2200);
    else if (kind === 'rotL') showToast('Περιστροφή 90° Αριστερά (Ctrl+S για αποθήκευση)', 2200);
    else if (kind === 'flipH') showToast('Καθρέφτης Οριζόντια', 1800);
    else if (kind === 'flipV') showToast('Καθρέφτης Κάθετα', 1800);
  }

  function applyMosaicBlur(rect) {
    const w = state.baseCanvas.width, h = state.baseCanvas.height;
    const rx = clamp(Math.round(Math.min(rect.x, rect.x + rect.w)), 0, w - 1);
    const ry = clamp(Math.round(Math.min(rect.y, rect.y + rect.h)), 0, h - 1);
    const rw = clamp(Math.round(Math.abs(rect.w)), 4, w - rx);
    const rh = clamp(Math.round(Math.abs(rect.h)), 4, h - ry);
    if (rw < 4 || rh < 4) return;

    pushUndoSnapshot();
    const block = Math.max(8, Math.round(Math.max(w, h) / 75));
    const sw = Math.max(1, Math.round(rw / block));
    const sh = Math.max(1, Math.round(rh / block));
    const tiny = document.createElement('canvas');
    tiny.width = sw; tiny.height = sh;
    tiny.getContext('2d').drawImage(state.baseCanvas, rx, ry, rw, rh, 0, 0, sw, sh);

    const bctx = state.baseCanvas.getContext('2d');
    bctx.save();
    bctx.imageSmoothingEnabled = false;
    bctx.drawImage(tiny, 0, 0, sw, sh, rx, ry, rw, rh);
    bctx.restore();
    renderStage(false);
  }

  function drawOverlay() {
    const cv = el.overlayCanvas;
    const ctx = cv.getContext('2d');
    ctx.clearRect(0, 0, cv.width, cv.height);
    if (!cv.width || !cv.height) return;
    const invZoom = 1 / Math.max(0.15, state.zoom);

    // Draw Crop dimming & rule-of-thirds grid
    if (state.tool === 'crop' && state.cropRect) {
      const r = state.cropRect;
      ctx.save();
      ctx.fillStyle = 'rgba(0, 0, 0, 0.56)';
      ctx.fillRect(0, 0, cv.width, cv.height);
      ctx.clearRect(r.x, r.y, r.w, r.h);

      // Rule of thirds lines
      ctx.strokeStyle = 'rgba(255, 255, 255, 0.35)';
      ctx.lineWidth = Math.max(1, invZoom);
      for (let k = 1; k <= 2; k++) {
        ctx.beginPath();
        ctx.moveTo(r.x + (r.w * k) / 3, r.y); ctx.lineTo(r.x + (r.w * k) / 3, r.y + r.h);
        ctx.moveTo(r.x, r.y + (r.h * k) / 3); ctx.lineTo(r.x + r.w, r.y + (r.h * k) / 3);
        ctx.stroke();
      }
      ctx.strokeStyle = '#FC961F';
      ctx.lineWidth = Math.max(2, 2.2 * invZoom);
      ctx.strokeRect(r.x, r.y, r.w, r.h);
      ctx.restore();
      updateCropLabel();
    }

    // Draw active drag draft shape (arrow / rect / pen / blur preview)
    if (state.draftShape) {
      drawShapeOnContext(ctx, state.draftShape, invZoom);
    }
  }

  function drawShapeOnContext(ctx, s, scaleRef = 1) {
    const lw = Math.max(2, s.size * Math.max(1, state.baseCanvas.width / 900));
    ctx.save();
    ctx.strokeStyle = s.color;
    ctx.fillStyle = s.color;
    ctx.lineWidth = lw;
    ctx.lineCap = 'round';
    ctx.lineJoin = 'round';

    if (s.type === 'rect') {
      ctx.strokeRect(s.x, s.y, s.w, s.h);
    } else if (s.type === 'blur') {
      ctx.strokeStyle = '#FC961F';
      ctx.fillStyle = 'rgba(252, 150, 31, 0.16)';
      ctx.setLineDash([6 * scaleRef, 4 * scaleRef]);
      ctx.lineWidth = Math.max(2, 2 * scaleRef);
      ctx.fillRect(s.x, s.y, s.w, s.h);
      ctx.strokeRect(s.x, s.y, s.w, s.h);
    } else if (s.type === 'arrow') {
      ctx.beginPath();
      ctx.moveTo(s.x1, s.y1);
      ctx.lineTo(s.x2, s.y2);
      ctx.stroke();
      const ang = Math.atan2(s.y2 - s.y1, s.x2 - s.x1);
      const head = Math.max(14, lw * 4);
      ctx.beginPath();
      ctx.moveTo(s.x2, s.y2);
      ctx.lineTo(s.x2 - head * Math.cos(ang - Math.PI / 6.5), s.y2 - head * Math.sin(ang - Math.PI / 6.5));
      ctx.lineTo(s.x2 - head * Math.cos(ang + Math.PI / 6.5), s.y2 - head * Math.sin(ang + Math.PI / 6.5));
      ctx.closePath();
      ctx.fill();
    } else if (s.type === 'pen' && s.pts.length > 1) {
      ctx.beginPath();
      ctx.moveTo(s.pts[0][0], s.pts[0][1]);
      for (let i = 1; i < s.pts.length; i++) ctx.lineTo(s.pts[i][0], s.pts[i][1]);
      ctx.stroke();
    }
    ctx.restore();
  }

  function getImagePoint(e) {
    const r = el.overlayCanvas.getBoundingClientRect();
    const bw = state.baseCanvas.width || 1, bh = state.baseCanvas.height || 1;
    return {
      x: clamp(((e.clientX - r.left) / r.width) * bw, 0, bw),
      y: clamp(((e.clientY - r.top) / r.height) * bh, 0, bh)
    };
  }

  function samplePixelColor(pt) {
    const srcCv = (el.viewCanvas.width === state.baseCanvas.width && !el.viewCanvas.classList.contains('vec-hidden'))
      ? el.viewCanvas
      : state.baseCanvas;
    const px = clamp(Math.floor(pt.x), 0, Math.max(0, srcCv.width - 1));
    const py = clamp(Math.floor(pt.y), 0, Math.max(0, srcCv.height - 1));
    const d = srcCv.getContext('2d').getImageData(px, py, 1, 1).data;
    const hex = rgbToHex(d[0], d[1], d[2]);
    const rgb = `rgb(${d[0]}, ${d[1]}, ${d[2]})`;
    const cmyk = `CMYK ${rgbToCmyk(d[0], d[1], d[2])}`;
    el.colorSwatch.style.background = hex;
    el.colorHex.textContent = hex;
    el.colorRgb.textContent = rgb;
    el.colorCmyk.textContent = cmyk;
    return { hex, rgb, cmyk };
  }

  function undo() {
    if (!state.undoStack.length) return;
    state.redoStack.push({
      canvas: cloneCanvas(state.baseCanvas),
      vecMatrix: state.vecMatrix.slice(),
      hasRasterEdits: state.hasRasterEdits
    });
    const prev = state.undoStack.pop();
    state.baseCanvas.width = prev.canvas.width;
    state.baseCanvas.height = prev.canvas.height;
    state.baseCanvas.getContext('2d').drawImage(prev.canvas, 0, 0);
    state.vecMatrix = prev.vecMatrix.slice();
    state.hasRasterEdits = !!prev.hasRasterEdits;
    renderStage(false);
    updateQuickSpecAndStatus();
    updateUndoUI();
  }

  function redo() {
    if (!state.redoStack.length) return;
    state.undoStack.push({
      canvas: cloneCanvas(state.baseCanvas),
      vecMatrix: state.vecMatrix.slice(),
      hasRasterEdits: state.hasRasterEdits
    });
    const next = state.redoStack.pop();
    state.baseCanvas.width = next.canvas.width;
    state.baseCanvas.height = next.canvas.height;
    state.baseCanvas.getContext('2d').drawImage(next.canvas, 0, 0);
    state.vecMatrix = next.vecMatrix.slice();
    state.hasRasterEdits = !!next.hasRasterEdits;
    renderStage(false);
    updateQuickSpecAndStatus();
    updateUndoUI();
  }

  function resetAllEdits() {
    if (state.origCanvas.width) {
      pushUndoSnapshot(false);
      state.baseCanvas.width = state.origCanvas.width;
      state.baseCanvas.height = state.origCanvas.height;
      state.baseCanvas.getContext('2d').drawImage(state.origCanvas, 0, 0);
    }
    state.vecMatrix = [1, 0, 0, 1];
    state.hasRasterEdits = false;
    state.hasEdits = false;
    state.adj = { bright: 100, contrast: 100, sat: 100, gray: false };
    syncAdjustSliders();
    renderStage(true);
    updateQuickSpecAndStatus();
    showToast('Επαναφορά αρχικής εικόνας');
  }

  function syncAdjustSliders() {
    el.rngBright.value = String(state.adj.bright);
    el.valBright.textContent = state.adj.bright + '%';
    el.rngContrast.value = String(state.adj.contrast);
    el.valContrast.textContent = state.adj.contrast + '%';
    el.rngSat.value = String(state.adj.sat);
    el.valSat.textContent = state.adj.sat + '%';
    el.btnGrayToggle.classList.toggle('active', state.adj.gray);
  }

  // ==========================================================================
  // SMART EXPORT, CONVERT (WebP / JPG / PNG / ICO / PDF) & RESIZE
  // ==========================================================================
  function getPresetDims(preset) {
    const w = state.baseCanvas.width, h = state.baseCanvas.height;
    if (state.expFmt === 'ico') return { w: 256, h: 256 };
    const maxMap = { small: 1200, medium: 1920, large: 3000, original: 0 };
    const cap = maxMap[preset] || 0;
    if (!cap || Math.max(w, h) <= cap) return { w, h };
    const s = cap / Math.max(w, h);
    return { w: Math.max(1, Math.round(w * s)), h: Math.max(1, Math.round(h * s)) };
  }

  function computePdfPageLayout(imgW, imgH, pageMode) {
    const w = Math.max(1, imgW);
    const h = Math.max(1, imgH);
    const A4_SHORT = 595.28; // 210 mm in PDF points (72 pt/in)
    const A4_LONG = 841.89;  // 297 mm in PDF points
    if (pageMode === 'a4' || pageMode === 'a4full') {
      const landscape = w >= h;
      const pageW = landscape ? A4_LONG : A4_SHORT;
      const pageH = landscape ? A4_SHORT : A4_LONG;
      const margin = pageMode === 'a4' ? 28.35 : 0; // 10 mm print margin or 0 mm edge-to-edge
      const scale = Math.min((pageW - margin * 2) / w, (pageH - margin * 2) / h);
      const drawW = w * scale;
      const drawH = h * scale;
      return {
        pageW,
        pageH,
        drawW,
        drawH,
        offsetX: (pageW - drawW) / 2,
        offsetY: (pageH - drawH) / 2,
        mmW: (pageW * 25.4) / 72,
        mmH: (pageH * 25.4) / 72,
        label: pageMode === 'a4'
          ? (landscape ? 'A4 Οριζόντιο' : 'A4 Κάθετο')
          : (landscape ? 'A4 Πλήρες Οριζόντιο' : 'A4 Πλήρες Κάθετο')
      };
    }
    const scale = Math.min(72 / 96, A4_LONG / Math.max(w, h));
    const pageW = Math.max(36, w * scale);
    const pageH = Math.max(36, h * scale);
    return {
      pageW,
      pageH,
      drawW: pageW,
      drawH: pageH,
      offsetX: 0,
      offsetY: 0,
      mmW: (pageW * 25.4) / 72,
      mmH: (pageH * 25.4) / 72,
      label: 'Ίδιο μέγεθος'
    };
  }

  function encodePdfUtf16Hex(str) {
    const s = String(str || '');
    let hex = 'FEFF';
    for (let i = 0; i < s.length; i++) {
      hex += s.charCodeAt(i).toString(16).toUpperCase().padStart(4, '0');
    }
    return '<' + hex + '>';
  }

  // Pure-JS zero-dependency PDF 1.4 binary builder with embedded JPEG (/DCTDecode)
  function buildPdfFromJpeg(jpegBytes, imgW, imgH, pageMode, title) {
    const lay = computePdfPageLayout(imgW, imgH, pageMode);
    const f = (n) => Number(n.toFixed(2));
    const enc = (s) => {
      const b = new Uint8Array(s.length);
      for (let i = 0; i < s.length; i++) b[i] = s.charCodeAt(i) & 0xFF;
      return b;
    };

    const chunks = [];
    let offset = 0;
    const push = (u8) => { chunks.push(u8); offset += u8.length; };
    const pushStr = (s) => push(enc(s));

    // %PDF-1.4 header + 4 binary comment bytes per PDF 1.4 spec §3.4.1
    push(new Uint8Array([0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x34, 0x0A, 0x25, 0xE2, 0xE3, 0xCF, 0xD3, 0x0A]));

    const xref = [0];
    xref.push(offset);
    pushStr('1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n');

    xref.push(offset);
    pushStr('2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n');

    xref.push(offset);
    pushStr(
      `3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 ${f(lay.pageW)} ${f(lay.pageH)}] ` +
      `/Resources << /ProcSet [/PDF /ImageC] /XObject << /Im0 4 0 R >> >> /Contents 5 0 R >>\nendobj\n`
    );

    xref.push(offset);
    pushStr(
      `4 0 obj\n<< /Type /XObject /Subtype /Image /Width ${imgW} /Height ${imgH} ` +
      `/ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length ${jpegBytes.length} >>\nstream\n`
    );
    push(jpegBytes);
    pushStr('\nendstream\nendobj\n');

    const contentStream = `q\n${f(lay.drawW)} 0 0 ${f(lay.drawH)} ${f(lay.offsetX)} ${f(lay.offsetY)} cm\n/Im0 Do\nQ\n`;
    xref.push(offset);
    pushStr(`5 0 obj\n<< /Length ${contentStream.length} >>\nstream\n${contentStream}endstream\nendobj\n`);

    xref.push(offset);
    pushStr(
      `6 0 obj\n<< /Producer (NillyView Pro - nillygraphics.com) /Creator (NillyView Pro) ` +
      `/Title ${encodePdfUtf16Hex(title || 'image')} >>\nendobj\n`
    );

    const xrefOffset = offset;
    let xrefStr = `xref\n0 ${xref.length}\n0000000000 65535 f \n`;
    for (let i = 1; i < xref.length; i++) {
      xrefStr += String(xref[i]).padStart(10, '0') + ' 00000 n \n';
    }
    xrefStr += `trailer\n<< /Size ${xref.length} /Root 1 0 R /Info 6 0 R >>\nstartxref\n${xrefOffset}\n%%EOF\n`;
    pushStr(xrefStr);

    const out = new Uint8Array(offset);
    let pos = 0;
    for (let i = 0; i < chunks.length; i++) {
      out.set(chunks[i], pos);
      pos += chunks[i].length;
    }
    return out;
  }

  function syncDirectSaveButton() {
    const item = state.items[state.currentIdx];
    const canOverwrite = !!(
      DESKTOP_MODE && SESSION_TOKEN && item && !item.url
      && /^(JPG|JPEG|PNG|WEBP)$/i.test(item.ext)
      && state.expFmt !== 'pdf'
      && state.expFmt !== 'ico'
    );
    el.btnSaveDirectDesktop.hidden = !canOverwrite;
    if (canOverwrite) {
      el.btnSaveDirectDesktop.title = `Αποθήκευση απευθείας πάνω στο αρχικό αρχείο (${item.name})`;
    }
  }

  function updateExportMetaLabel() {
    const w = parseInt(el.inpExpW.value, 10) || state.baseCanvas.width;
    const h = parseInt(el.inpExpH.value, 10) || state.baseCanvas.height;
    const curItem = state.items[state.currentIdx];
    let txt = isVectorItem(curItem)
      ? `Vector · Έξοδος: ${w} × ${h} px`
      : `Τρέχουσα ανάλυση: ${state.baseCanvas.width} × ${state.baseCanvas.height} px`;
    if (state.expFmt === 'pdf') {
      const lay = computePdfPageLayout(w, h, state.expPdfPage);
      txt += ` · PDF: ${Math.round(lay.mmW)} × ${Math.round(lay.mmH)} mm (${lay.label})`;
    }
    el.lblExportMeta.textContent = txt;
  }

  function openDialog(backdropEl, initialFocusEl) {
    if (!backdropEl) return;
    if (backdropEl.hidden) state.lastFocusedEl = document.activeElement;
    backdropEl.hidden = false;
    setTimeout(() => {
      const target = initialFocusEl || backdropEl.querySelector('input, textarea, button:not([disabled])');
      if (target && typeof target.focus === 'function') target.focus();
    }, 20);
  }

  function closeDialog(backdropEl) {
    if (!backdropEl || backdropEl.hidden) return;
    backdropEl.hidden = true;
    const prev = state.lastFocusedEl;
    state.lastFocusedEl = null;
    if (prev && prev.isConnected && typeof prev.focus === 'function') {
      try { prev.focus(); } catch (_) {}
    }
  }

  function setExportFormat(fmt) {
    state.expFmt = fmt;
    el.expFmtRow.querySelectorAll('.seg-btn').forEach((x) => {
      const on = x.dataset.fmt === fmt;
      x.classList.toggle('active', on);
      x.setAttribute('aria-checked', on ? 'true' : 'false');
    });
    if (el.expPdfPageWrap) el.expPdfPageWrap.hidden = fmt !== 'pdf';
    syncDirectSaveButton();
    updateExportEstimates();
  }

  function openExportModal(preferredFmt) {
    if (!state.baseCanvas.width) return;
    if (!el.modalExport.hidden && !preferredFmt) return;
    const item = state.items[state.currentIdx];
    const baseName = (item ? item.name : 'image').replace(/\.[^.]+$/, '');
    el.inpExportName.value = baseName;
    if (preferredFmt) {
      setExportFormat(preferredFmt);
    } else {
      if (el.expPdfPageWrap) el.expPdfPageWrap.hidden = state.expFmt !== 'pdf';
      syncDirectSaveButton();
      updateExportEstimates();
    }
    openDialog(el.modalExport, el.inpExportName);
  }

  function updateExportEstimates() {
    const dims = getPresetDims(state.expSize);
    el.inpExpW.value = String(dims.w);
    el.inpExpH.value = String(dims.h);
    el.expQualWrap.style.visibility = (state.expFmt === 'png' || state.expFmt === 'ico') ? 'hidden' : 'visible';

    const bpp = state.expFmt === 'png' ? 0.95 : (state.expFmt === 'webp' ? 0.14 : 0.22);
    const pdfOverhead = state.expFmt === 'pdf' ? 900 : 0;
    const qScale = state.expQual / 85;
    ['small', 'medium', 'large', 'original'].forEach((k) => {
      const d = getPresetDims(k);
      const tag = el.expSizeGrid.querySelector(`.est-tag[data-est="${k}"]`);
      if (tag) {
        const estBytes = state.expFmt === 'ico'
          ? 36000
          : Math.max(8000, Math.round(d.w * d.h * bpp * qScale) + pdfOverhead);
        tag.textContent = `${d.w}×${d.h} · ~${formatBytes(estBytes)}`;
      }
    });
    updateExportMetaLabel();
  }

  // Build crisp 256px Windows .ICO (PNG-inside-ICO standard) natively in JS!
  function wrapPngInIco(pngBytes, size) {
    const out = new Uint8Array(22 + pngBytes.length);
    const dv = new DataView(out.buffer);
    dv.setUint16(0, 0, true);
    dv.setUint16(2, 1, true);
    dv.setUint16(4, 1, true);
    out[6] = size >= 256 ? 0 : size;
    out[7] = size >= 256 ? 0 : size;
    out[8] = 0; out[9] = 0;
    dv.setUint16(10, 1, true);
    dv.setUint16(12, 32, true);
    dv.setUint32(14, pngBytes.length, true);
    dv.setUint32(18, 22, true);
    out.set(pngBytes, 22);
    return out;
  }

  async function renderExportBytes(fmt, targetW, targetH, quality, title) {
    const cv = document.createElement('canvas');
    cv.width = clamp(targetW, 16, 16000);
    cv.height = clamp(targetH, 16, 16000);
    const ctx = cv.getContext('2d');
    if (fmt === 'jpeg' || fmt === 'pdf') {
      ctx.fillStyle = '#FFFFFF';
      ctx.fillRect(0, 0, cv.width, cv.height);
    }
    ctx.imageSmoothingEnabled = true;
    ctx.imageSmoothingQuality = 'high';
    ctx.filter = getFilterString();
    let drewDirectSvg = false;
    if (state.vecSvg && !state.hasRasterEdits) {
      let tmpUrl = null;
      try {
        const v = state.vecSvg;
        const [m11, m12, m21, m22] = state.vecMatrix;
        const outW = Math.abs(m11) * v.vbW + Math.abs(m12) * v.vbH;
        const outH = Math.abs(m21) * v.vbW + Math.abs(m22) * v.vbH;
        const clone = v.svgEl.cloneNode(true);
        clone.setAttribute('xmlns', 'http://www.w3.org/2000/svg');
        clone.setAttribute('viewBox', `0 0 ${outW} ${outH}`);
        clone.setAttribute('width', String(cv.width));
        clone.setAttribute('height', String(cv.height));
        clone.setAttribute('preserveAspectRatio', 'xMidYMid meet');
        clone.style.filter = '';
        tmpUrl = URL.createObjectURL(new Blob([new XMLSerializer().serializeToString(clone)], { type: 'image/svg+xml' }));
        const svgImg = await loadImgElement(tmpUrl);
        ctx.drawImage(svgImg, 0, 0, cv.width, cv.height);
        drewDirectSvg = true;
      } catch (_) {} finally {
        if (tmpUrl) URL.revokeObjectURL(tmpUrl);
      }
    }
    if (!drewDirectSvg) ctx.drawImage(state.baseCanvas, 0, 0, cv.width, cv.height);
    ctx.filter = 'none';

    if (fmt === 'ico') {
      const blob = await new Promise((r) => cv.toBlob(r, 'image/png'));
      const pngBytes = new Uint8Array(await blob.arrayBuffer());
      return wrapPngInIco(pngBytes, cv.width);
    }
    if (fmt === 'pdf') {
      const blob = await new Promise((r) => cv.toBlob(r, 'image/jpeg', quality / 100));
      const jpegBytes = new Uint8Array(await blob.arrayBuffer());
      return buildPdfFromJpeg(jpegBytes, cv.width, cv.height, state.expPdfPage, title);
    }
    const mime = fmt === 'webp' ? 'image/webp' : (fmt === 'jpeg' ? 'image/jpeg' : 'image/png');
    const blob = await new Promise((r) => cv.toBlob(r, mime, quality / 100));
    return new Uint8Array(await blob.arrayBuffer());
  }

  async function performExport(overwriteOriginal = false) {
    const fmt = overwriteOriginal
      ? (state.items[state.currentIdx]?.ext || 'png').toLowerCase().replace('jpg', 'jpeg')
      : state.expFmt;
    const ext = fmt === 'jpeg' ? 'jpg' : fmt;
    const w = parseInt(el.inpExpW.value, 10) || state.baseCanvas.width;
    const h = parseInt(el.inpExpH.value, 10) || state.baseCanvas.height;
    const cleanBase = (el.inpExportName.value || 'image')
      .trim()
      .replace(/[<>:"/\\|?*]+/g, '_')
      .replace(/\.(webp|jpe?g|png|ico|pdf)$/i, '') || 'image';
    const fileName = `${cleanBase}.${ext}`;

    // Acquire foreground native Save dialog IMMEDIATELY on user click (never hangs behind Edge --app!)
    let pickedHandle = null;
    if (!overwriteOriginal && typeof window.showSaveFilePicker === 'function') {
      const mimeMap = {
        webp: { description: 'WebP Image', accept: { 'image/webp': ['.webp'] } },
        jpg:  { description: 'JPEG Image', accept: { 'image/jpeg': ['.jpg', '.jpeg'] } },
        png:  { description: 'PNG Image',  accept: { 'image/png': ['.png'] } },
        ico:  { description: 'Windows Icon', accept: { 'image/x-icon': ['.ico'] } },
        pdf:  { description: 'PDF Document', accept: { 'application/pdf': ['.pdf'] } }
      };
      try {
        pickedHandle = await window.showSaveFilePicker({
          suggestedName: fileName,
          types: [mimeMap[ext] || mimeMap.png]
        });
      } catch (pickErr) {
        if (pickErr && pickErr.name === 'AbortError') return;
        pickedHandle = null;
      }
    }

    el.btnConfirmExport.disabled = true;
    try {
      const bytes = await renderExportBytes(fmt, w, h, state.expQual, cleanBase);
      if (pickedHandle) {
        const writable = await pickedHandle.createWritable();
        await writable.write(bytes);
        await writable.close();
        state.hasEdits = false;
        closeDialog(el.modalExport);
        showToast(`Αποθηκεύτηκε: ${pickedHandle.name || fileName} (${w}×${h} · ${formatBytes(bytes.byteLength)})`, 3400);
        return;
      }
      if (overwriteOriginal && DESKTOP_MODE && SESSION_TOKEN) {
        const resp = await fetch(`/api/save?t=${encodeURIComponent(SESSION_TOKEN)}&i=${state.currentIdx}`, { method: 'POST', body: bytes });
        if (resp.status === 204) return;
        if (!resp.ok) throw new Error(await resp.text());
        state.prefetchMap.delete(state.currentIdx);
        state.hasEdits = false;
        closeDialog(el.modalExport);
        showToast(`Αποθηκεύτηκε: ${fileName} (${w}×${h} · ${formatBytes(bytes.byteLength)})`, 3400);
      } else if (!overwriteOriginal && DESKTOP_MODE && SESSION_TOKEN) {
        const resp = await fetch(`/api/saveas?t=${encodeURIComponent(SESSION_TOKEN)}&name=${encodeURIComponent(fileName)}`, { method: 'POST', body: bytes });
        if (resp.status === 204) return;
        if (!resp.ok) throw new Error(await resp.text());
        const savedName = decodeURIComponent(resp.headers.get('X-Saved-Name') || fileName);
        state.hasEdits = false;
        closeDialog(el.modalExport);
        showToast(`Αποθηκεύτηκε: ${savedName} (${w}×${h} · ${formatBytes(bytes.byteLength)})`, 3400);
      } else {
        const blobMimeMap = {
          webp: 'image/webp',
          jpg: 'image/jpeg',
          png: 'image/png',
          ico: 'image/x-icon',
          pdf: 'application/pdf'
        };
        const blob = new Blob([bytes], { type: blobMimeMap[ext] || 'application/octet-stream' });
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url; a.download = fileName;
        document.body.appendChild(a); a.click(); a.remove();
        setTimeout(() => URL.revokeObjectURL(url), 4000);
        state.hasEdits = false;
        closeDialog(el.modalExport);
        showToast(`Κατέβηκε: ${fileName} (${formatBytes(bytes.byteLength)})`, 3200);
      }
    } catch (err) {
      console.error('Export failed:', err);
      showToast('Σφάλμα κατά την αποθήκευση.');
    } finally {
      el.btnConfirmExport.disabled = false;
    }
  }

  async function copyImageToClipboard() {
    if (!state.baseCanvas.width) return;
    try {
      const bytes = await renderExportBytes('png', state.baseCanvas.width, state.baseCanvas.height, 100);
      const blob = new Blob([bytes], { type: 'image/png' });
      await navigator.clipboard.write([new ClipboardItem({ 'image/png': blob })]);
      showToast('Αντιγράφηκε η εικόνα στο πρόχειρο (Ctrl+V σε NillyDoc / Affinity / Viber)');
    } catch (_) {
      showToast('Ο browser δεν επέτρεψε αντιγραφή εικόνας.');
    }
  }

  // ==========================================================================
  // WEB LOCAL FILES LOADER (Mobile / Hostinger / Drag & Drop)
  // ==========================================================================
  async function loadLocalWebFiles(fileList) {
    const all = Array.from(fileList || []);
    if (!all.length) return;
    const isWebNative = (f) => /^image\/(jpeg|png|webp|avif|gif|bmp|x-icon|svg\+xml)$/i.test(f.type) || /\.(jpe?g|png|webp|avif|gif|bmp|ico|svg)$/i.test(f.name);

    // In Desktop Mode, send ANY Design / Affinity / Corel / CAD / 3D / RAW file directly to local C# 118-format decoder!
    if (DESKTOP_MODE && SESSION_TOKEN && all.some((f) => !isWebNative(f))) {
      try {
        showToast(`Αποκωδικοποίηση ${all[0].name}…`, 1800);
        let lastData = null;
        for (const f of all) {
          const buf = await f.arrayBuffer();
          const resp = await fetch(`/api/open-upload?t=${encodeURIComponent(SESSION_TOKEN)}&name=${encodeURIComponent(f.name)}`, {
            method: 'POST',
            headers: { 'Content-Type': 'application/octet-stream' },
            body: buf
          });
          if (resp.ok) lastData = await resp.json();
        }
        if (lastData && lastData.items && lastData.items.length) {
          applyDesktopList(lastData);
          return;
        }
        showToast('Δεν βρέθηκε υποστηριζόμενη προεπισκόπηση σε αυτό το αρχείο.');
        return;
      } catch (_) {
        showToast('Σφάλμα φόρτωσης αρχείου.');
        return;
      }
    }

    const arr = all.filter((f) => isWebNative(f) || /^image\//i.test(f.type));
    if (!arr.length) { showToast('Επίλεξε υποστηριζόμενο αρχείο (Εικόνα, RAW, AI, EPS, PSD, InDesign, Affinity, Corel, CAD, 3D).'); return; }
    state.items.forEach((it) => { if (it.url && it.url.startsWith('blob:')) URL.revokeObjectURL(it.url); });
    state.items = arr.map((f, i) => ({
      i,
      name: f.name,
      ext: (f.name.split('.').pop() || 'IMG').toUpperCase(),
      size: f.size,
      url: URL.createObjectURL(f),
      file: f
    }));
    buildFilmstrip();
    showItemAt(0);
  }

  // ==========================================================================
  // DESKTOP BRIDGE BOOT
  // ==========================================================================
  async function initDesktopBridge() {
    if (!DESKTOP_MODE || !SESSION_TOKEN) return;
    el.btnRevealExplorer.hidden = false;
    if (el.btnOpenBatch) el.btnOpenBatch.hidden = false;
    if (el.btnOpenCalcColor) el.btnOpenCalcColor.hidden = false;
    el.btnDeleteRecycle.hidden = false;
    fetch(`/api/suite-theme?t=${encodeURIComponent(SESSION_TOKEN)}`).then((r) => r.status === 200 ? r.text() : '').then((th) => {
      if (th === 'light' || th === 'dark') applyTheme(th);
    }).catch(() => {});
    setTimeout(() => {
      fetch(`/api/update-info?t=${encodeURIComponent(SESSION_TOKEN)}`).then((r) => r.ok ? r.json() : null).then((d) => {
        if (!d || !d.available || !d.latest) return;
        const themeBtn = document.getElementById('btnThemeToggle');
        if (!themeBtn || !themeBtn.parentNode || document.getElementById('btnSuiteUpdate')) return;
        const b = document.createElement('button');
        b.id = 'btnSuiteUpdate';
        b.className = 'primary-btn';
        b.style.cssText = 'background:#FC961F;color:#14161A;font-weight:700;padding:4px 10px;border-radius:6px;font-size:12px;border:none;cursor:pointer;';
        b.textContent = `↑ ${d.latest}`;
        b.title = `Νέα έκδοση ${d.latest} διαθέσιμη (έχεις ${d.current}) — Κλικ για αυτόματη SHA-256 ενημέρωση`;
        b.addEventListener('click', () => {
          b.disabled = true; b.textContent = 'Ενημέρωση...';
          fetch(`/api/update-apply?t=${encodeURIComponent(SESSION_TOKEN)}`, { method: 'POST' })
            .then((r) => { if (!r.ok) throw new Error(); b.textContent = 'Επανεκκίνηση...'; })
            .catch(() => { b.disabled = false; b.textContent = `↑ ${d.latest}`; });
        });
        themeBtn.parentNode.insertBefore(b, themeBtn);
      }).catch(() => {});
    }, 2200);

    const ping = () => fetch(`/api/heartbeat?t=${encodeURIComponent(SESSION_TOKEN)}`, { method: 'POST', keepalive: true }).catch(() => {});
    ping();
    setInterval(ping, 2500);
    window.addEventListener('beforeunload', () => {
      try { navigator.sendBeacon(`/api/bye?t=${encodeURIComponent(SESSION_TOKEN)}`); } catch (_) {}
    });

    try {
      const resp = await fetch(`/api/list?t=${encodeURIComponent(SESSION_TOKEN)}`);
      if (resp.ok) {
        const data = await resp.json();
        applyDesktopList(data);
      }
    } catch (err) {
      console.warn('Desktop list error:', err);
    }
  }

  function applyDesktopList(data) {
    state.prefetchMap.forEach((v) => URL.revokeObjectURL(v.blobUrl));
    state.prefetchMap.clear();
    state.items = data.items || [];
    state.folder = data.folder || '';
    if (state.items.length > 0 && data.currentIndex >= 0) {
      buildFilmstrip();
      showItemAt(data.currentIndex);
    } else {
      el.emptyState.hidden = false;
      el.stageWrap.hidden = true;
    }
  }

  // ==========================================================================
  // EVENT BINDINGS
  // ==========================================================================
  function bindEvents() {
    try { applyTheme(localStorage.getItem(LS_THEME) || 'dark'); } catch (_) { applyTheme('dark'); }
    el.btnThemeToggle.addEventListener('click', () => {
      const cur = document.documentElement.getAttribute('data-theme');
      applyTheme(cur === 'light' ? 'dark' : 'light');
    });

    const triggerOpen = async () => {
      if (DESKTOP_MODE && SESSION_TOKEN) {
        try {
          const resp = await fetch(`/api/open-file?t=${encodeURIComponent(SESSION_TOKEN)}`, { method: 'POST' });
          if (resp.ok) applyDesktopList(await resp.json());
        } catch (_) {}
      } else {
        el.fileOpenInput.value = '';
        el.fileOpenInput.click();
      }
    };
    el.btnOpenImg.addEventListener('click', triggerOpen);
    el.btnEmptyOpen.addEventListener('click', triggerOpen);
    el.fileOpenInput.addEventListener('change', (e) => loadLocalWebFiles(e.target.files));

    el.btnEmptyPaste.addEventListener('click', async () => {
      try {
        const items = await navigator.clipboard.read();
        for (const it of items) {
          const imgType = it.types.find((t) => t.startsWith('image/'));
          if (imgType) {
            const blob = await it.getType(imgType);
            loadLocalWebFiles([new File([blob], `clipboard_${Date.now()}.png`, { type: imgType })]);
            return;
          }
        }
        showToast('Δεν υπάρχει εικόνα στο πρόχειρο.');
      } catch (_) {
        showToast('Πάτησε Ctrl+V για επικόλληση εικόνας.');
      }
    });

    // Global Drag & Drop + Ctrl+V Paste
    let dragC = 0;
    window.addEventListener('dragenter', (e) => { e.preventDefault(); dragC++; el.dropTarget.classList.add('drop-active'); });
    window.addEventListener('dragover', (e) => e.preventDefault());
    window.addEventListener('dragleave', () => { dragC = Math.max(0, dragC - 1); if (dragC === 0) el.dropTarget.classList.remove('drop-active'); });
    window.addEventListener('drop', (e) => {
      e.preventDefault(); dragC = 0; el.dropTarget.classList.remove('drop-active');
      if (e.dataTransfer?.files?.length) loadLocalWebFiles(e.dataTransfer.files);
    });
    window.addEventListener('paste', (e) => {
      const tag = (e.target && e.target.tagName) || '';
      if (tag === 'INPUT' || tag === 'TEXTAREA') return;
      const it = Array.from(e.clipboardData?.items || []).find((x) => x.type && x.type.startsWith('image/'));
      if (!it) return;
      const blob = it.getAsFile();
      if (blob) {
        e.preventDefault();
        loadLocalWebFiles([new File([blob], `clipboard_${Date.now()}.png`, { type: blob.type || 'image/png' })]);
        showToast('Επικολλήθηκε εικόνα από πρόχειρο');
      }
    });

    // Folder Prev / Next
    const stepImg = (delta) => {
      if (state.items.length < 2) return;
      const next = (state.currentIdx + delta + state.items.length) % state.items.length;
      showItemAt(next);
    };
    el.btnPrevImg.addEventListener('click', () => stepImg(-1));
    el.btnNextImg.addEventListener('click', () => stepImg(1));
    el.btnEdgePrev.addEventListener('click', () => stepImg(-1));
    el.btnEdgeNext.addEventListener('click', () => stepImg(1));

    // Zoom & Backdrop
    el.btnZoomOut.addEventListener('click', () => setZoom(state.zoom / 1.22, false));
    el.btnZoomIn.addEventListener('click', () => setZoom(state.zoom * 1.22, false));
    el.btnZoom100.addEventListener('click', () => { state.panX = 0; state.panY = 0; setZoom(1.0, false); });
    el.btnZoomFit.addEventListener('click', () => setZoom(1.0, true));
    if (el.btnTopRotLeft) el.btnTopRotLeft.addEventListener('click', () => transformImage('rotL'));
    if (el.btnTopRotRight) el.btnTopRotRight.addEventListener('click', () => transformImage('rotR'));
    el.btnBackdrop.addEventListener('click', () => {
      applyBackdrop(state.backdropIdx + 1);
      const names = ['Dark Studio', 'Διαφάνεια (Checkerboard)', 'Ανοιχτό Χαρτί', 'Μαύρο Darkroom'];
      showToast('Φόντο: ' + names[state.backdropIdx], 1600);
    });

    // Smooth Mouse-Wheel Zoom directly on desk!
    el.deskViewport.addEventListener('wheel', (e) => {
      if (!state.baseCanvas.width) return;
      e.preventDefault();
      const factor = e.deltaY < 0 ? 1.14 : 1 / 1.14;
      setZoom(state.zoom * factor, false);
    }, { passive: false });

    let rzTimer = null;
    window.addEventListener('resize', () => {
      if (!state.baseCanvas.width) return;
      clearTimeout(rzTimer);
      rzTimer = setTimeout(() => {
        if (state.fitMode) renderStage(true);
        else applyStageTransform();
      }, 90);
    });

    // Toggles: Filmstrip, Edit Strip, Info Rail, Ariakit More Menu
    el.btnToggleFilmstrip.addEventListener('click', () => {
      if (!state.items.length) return;
      el.filmstrip.hidden = !el.filmstrip.hidden;
      const open = !el.filmstrip.hidden;
      el.btnToggleFilmstrip.classList.toggle('active', open);
      el.btnToggleFilmstrip.setAttribute('aria-pressed', open ? 'true' : 'false');
      $('app').classList.toggle('filmstrip-open', open);
      if (open) updateFilmstripActive();
      setTimeout(() => (state.fitMode ? renderStage(true) : applyStageTransform()), 40);
    });

    el.btnToggleEdit.addEventListener('click', async () => {
      const curItem = state.items[state.currentIdx];
      const isVectorDesign = !!(curItem && /\.(cdr|cdt|cmx|des|ai|ait|eps|epsf|epsi|svg|svgz|pdf)$/i.test(curItem.name || ''));
      if (isVectorDesign && DESKTOP_MODE && SESSION_TOKEN && !state.editOpen) {
        try {
          const r = await fetch(`/api/open-sibling?t=${encodeURIComponent(SESSION_TOKEN)}&app=doc&i=${state.currentIdx}`, { method: 'POST' });
          if (r.status === 200) {
            showToast('↗ Άνοιγμα στο NillyDoc Pro Vector Studio (Πένα, Πινέλο, Χάρακες, CMYK/RGB)…', 3600);
            return;
          }
        } catch (_) {}
      }
      state.editOpen = !state.editOpen;
      el.editStrip.hidden = !state.editOpen;
      el.btnToggleEdit.classList.toggle('active', state.editOpen);
      el.btnToggleEdit.setAttribute('aria-pressed', state.editOpen ? 'true' : 'false');
      if (!state.editOpen) {
        el.cropBar.hidden = true;
        el.adjustBar.hidden = true;
        setTool('pan');
      }
      renderStage(false);
      setTimeout(() => (state.fitMode ? renderStage(true) : applyStageTransform()), 40);
    });

    el.btnToggleInfo.addEventListener('click', () => {
      el.infoRail.hidden = !el.infoRail.hidden;
      const open = !el.infoRail.hidden;
      el.btnToggleInfo.classList.toggle('active', open);
      el.btnToggleInfo.setAttribute('aria-pressed', open ? 'true' : 'false');
      if (open) renderInfoPanel();
      setTimeout(() => (state.fitMode ? renderStage(true) : applyStageTransform()), 40);
    });
    el.btnCloseInfo.addEventListener('click', () => {
      el.infoRail.hidden = true;
      el.btnToggleInfo.classList.remove('active');
      el.btnToggleInfo.setAttribute('aria-pressed', 'false');
      setTimeout(() => (state.fitMode ? renderStage(true) : applyStageTransform()), 40);
    });

    const getMenuItems = () => Array.from(el.moreMenu.querySelectorAll('[role="menuitem"]:not([hidden])'));
    const closeMore = (returnFocus = false) => {
      const wasOpen = !el.moreMenu.hidden;
      el.moreMenu.hidden = true;
      el.btnMoreMenu.setAttribute('aria-expanded', 'false');
      if (returnFocus && wasOpen) el.btnMoreMenu.focus();
    };
    const openMore = (focusFirst = false) => {
      el.moreMenu.hidden = false;
      el.btnMoreMenu.setAttribute('aria-expanded', 'true');
      if (focusFirst) {
        const items = getMenuItems();
        if (items.length) items[0].focus();
      }
    };
    el.btnMoreMenu.addEventListener('click', (e) => {
      e.stopPropagation();
      if (el.moreMenu.hidden) openMore(e.detail === 0);
      else closeMore(false);
    });
    el.btnMoreMenu.addEventListener('keydown', (e) => {
      if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
        e.preventDefault();
        openMore(true);
      }
    });
    el.moreMenu.addEventListener('keydown', (e) => {
      const items = getMenuItems();
      if (!items.length) return;
      const idx = items.indexOf(document.activeElement);
      if (e.key === 'ArrowDown') { e.preventDefault(); items[(idx + 1) % items.length].focus(); }
      else if (e.key === 'ArrowUp') { e.preventDefault(); items[(idx - 1 + items.length) % items.length].focus(); }
      else if (e.key === 'Home') { e.preventDefault(); items[0].focus(); }
      else if (e.key === 'End') { e.preventDefault(); items[items.length - 1].focus(); }
      else if (e.key === 'Tab') { closeMore(false); }
      else if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); closeMore(true); }
    });
    document.addEventListener('click', (e) => { if (!el.moreMenu.hidden && !el.moreMenuWrap.contains(e.target)) closeMore(false); });

    el.btnCopyImg.addEventListener('click', () => { closeMore(); copyImageToClipboard(); });
    el.btnQuickRotR.addEventListener('click', () => { closeMore(); transformImage('rotR'); });
    el.btnQuickRotL.addEventListener('click', () => { closeMore(); transformImage('rotL'); });
    el.btnPrintImg.addEventListener('click', () => { closeMore(); window.print(); });
    if (el.btnQuickExportPdf) {
      el.btnQuickExportPdf.addEventListener('click', () => { closeMore(); openExportModal('pdf'); });
    }
    el.btnFullscreen.addEventListener('click', () => {
      closeMore();
      if (!document.fullscreenElement) document.documentElement.requestFullscreen().catch(() => {});
      else document.exitFullscreen().catch(() => {});
    });
    el.btnSlideshow.addEventListener('click', () => {
      closeMore();
      if (state.slideshowTimer) {
        clearInterval(state.slideshowTimer);
        state.slideshowTimer = null;
        showToast('Τερματισμός Slideshow');
      } else if (state.items.length > 1) {
        state.slideshowTimer = setInterval(() => stepImg(1), 3500);
        showToast('Slideshow (κάθε 3.5 δευτ. · F5 για παύση)');
      }
    });
    el.btnRevealExplorer.addEventListener('click', () => {
      closeMore();
      if (DESKTOP_MODE && SESSION_TOKEN)
        fetch(`/api/reveal?t=${encodeURIComponent(SESSION_TOKEN)}&i=${state.currentIdx}`, { method: 'POST' }).catch(() => {});
    });
    if (el.btnOpenBatch) {
      el.btnOpenBatch.addEventListener('click', () => {
        closeMore();
        if (DESKTOP_MODE && SESSION_TOKEN) {
          fetch(`/api/open-sibling?t=${encodeURIComponent(SESSION_TOKEN)}&i=${state.currentIdx}&app=batch`, { method: 'POST' }).catch(() => {});
          showToast('Άνοιγμα φακέλου στο NillyBatch Pro…');
        }
      });
    }
    if (el.btnOpenCalcColor) {
      el.btnOpenCalcColor.addEventListener('click', () => {
        closeMore();
        if (DESKTOP_MODE && SESSION_TOKEN) {
          const hex = (state.color && /^#[0-9a-f]{3,6}$/i.test(state.color)) ? state.color : '';
          fetch(`/api/open-sibling?t=${encodeURIComponent(SESSION_TOKEN)}&i=${state.currentIdx}&app=calc&hex=${encodeURIComponent(hex)}`, { method: 'POST' }).catch(() => {});
          showToast('Άνοιγμα στο NillyCalc Pro (CMYK / Studio)…');
        }
      });
    }
    el.btnDeleteRecycle.addEventListener('click', async () => {
      closeMore();
      if (!DESKTOP_MODE || !SESSION_TOKEN || state.currentIdx < 0) return;
      const name = state.items[state.currentIdx]?.name || '';
      const resp = await fetch(`/api/delete?t=${encodeURIComponent(SESSION_TOKEN)}&i=${state.currentIdx}`, { method: 'POST' });
      if (resp.ok) {
        showToast(`Μετακινήθηκε στον Κάδο Ανακύκλωσης: ${name}`);
        applyDesktopList(await resp.json());
      }
    });

    // Edit Strip Controls
    el.editStrip.querySelectorAll('.tool-btn').forEach((b) => b.addEventListener('click', () => setTool(b.dataset.tool)));
    el.inkPalette.querySelectorAll('.ink-dot').forEach((d) => {
      d.addEventListener('click', () => {
        state.color = d.dataset.color;
        el.inkPalette.querySelectorAll('.ink-dot').forEach((x) => x.classList.toggle('active', x === d));
      });
    });
    el.selBrushSize.addEventListener('change', () => { state.brushSize = parseInt(el.selBrushSize.value, 10) || 6; });
    el.btnRotLeft.addEventListener('click', () => transformImage('rotL'));
    el.btnRotRight.addEventListener('click', () => transformImage('rotR'));
    el.btnFlipH.addEventListener('click', () => transformImage('flipH'));
    el.btnFlipV.addEventListener('click', () => transformImage('flipV'));
    el.btnUndo.addEventListener('click', undo);
    el.btnRedo.addEventListener('click', redo);
    el.btnResetEdits.addEventListener('click', resetAllEdits);

    // Crop Bar
    el.cropRatioRow.querySelectorAll('.seg-m').forEach((b) => {
      b.addEventListener('click', () => {
        state.cropRatio = parseFloat(b.dataset.ratio) || 0;
        el.cropRatioRow.querySelectorAll('.seg-m').forEach((x) => x.classList.toggle('active', x === b));
        enforceCropAspect();
        drawOverlay();
      });
    });
    el.btnApplyCrop.addEventListener('click', applyCrop);
    el.btnCancelCrop.addEventListener('click', () => setTool('pan'));

    // Light / Color Adjustments Bar
    el.btnAdjustToggle.addEventListener('click', () => {
      el.adjustBar.hidden = !el.adjustBar.hidden;
      el.btnAdjustToggle.classList.toggle('active', !el.adjustBar.hidden);
    });
    const onAdj = () => {
      state.adj.bright = parseInt(el.rngBright.value, 10);
      state.adj.contrast = parseInt(el.rngContrast.value, 10);
      state.adj.sat = parseInt(el.rngSat.value, 10);
      syncAdjustSliders();
      renderStage(false);
    };
    el.rngBright.addEventListener('input', onAdj);
    el.rngContrast.addEventListener('input', onAdj);
    el.rngSat.addEventListener('input', onAdj);
    el.btnGrayToggle.addEventListener('click', () => { state.adj.gray = !state.adj.gray; syncAdjustSliders(); renderStage(false); });
    el.btnResetAdjust.addEventListener('click', () => {
      state.adj = { bright: 100, contrast: 100, sat: 100, gray: false };
      syncAdjustSliders();
      renderStage(false);
    });

    // Canvas Pointer Interaction (Pan, Crop, Eyedropper, Arrow, Rect, Pen, Text, Blur)
    el.overlayCanvas.addEventListener('pointerdown', (e) => {
      if (!state.baseCanvas.width || e.button !== 0) return;
      const pt = getImagePoint(e);

      if (state.tool === 'eyedropper') {
        const picked = samplePixelColor(pt);
        state.color = picked.hex;
        navigator.clipboard.writeText(picked.hex).catch(() => {});
        showToast(`Αντιγράφηκε ${picked.hex} · ${picked.rgb} · ${picked.cmyk}`, 3200);
        return;
      }

      if (state.tool === 'text') {
        state.pendingTextPt = pt;
        el.txtOverlayInput.value = '';
        openDialog(el.modalText, el.txtOverlayInput);
        return;
      }

      state.pointerDown = true;
      state.startClient = { x: e.clientX, y: e.clientY };
      state.startPan = { x: state.panX, y: state.panY };
      state.startImgPt = pt;
      el.overlayCanvas.setPointerCapture(e.pointerId);

      if (state.tool === 'pan') {
        el.overlayCanvas.classList.add('panning');
      } else if (state.tool === 'crop') {
        state.cropRect = { x: pt.x, y: pt.y, w: 0, h: 0 };
      } else if (state.tool === 'pen') {
        state.draftShape = { type: 'pen', color: state.color, size: state.brushSize, pts: [[pt.x, pt.y]] };
      } else if (state.tool === 'arrow') {
        state.draftShape = { type: 'arrow', color: state.color, size: state.brushSize, x1: pt.x, y1: pt.y, x2: pt.x, y2: pt.y };
      } else {
        state.draftShape = { type: state.tool, color: state.color, size: state.brushSize, x: pt.x, y: pt.y, w: 0, h: 0 };
      }
    });

    el.overlayCanvas.addEventListener('pointermove', (e) => {
      if (!state.baseCanvas.width) return;
      const pt = getImagePoint(e);
      if (state.tool === 'eyedropper') {
        samplePixelColor(pt);
        return;
      }
      if (!state.pointerDown) return;

      if (state.tool === 'pan') {
        state.panX = state.startPan.x + (e.clientX - state.startClient.x);
        state.panY = state.startPan.y + (e.clientY - state.startClient.y);
        applyStageTransform();
        return;
      }

      if (state.tool === 'crop' && state.cropRect) {
        let w = pt.x - state.startImgPt.x;
        let h = pt.y - state.startImgPt.y;
        if (state.cropRatio) h = Math.sign(h || 1) * Math.abs(w / state.cropRatio);
        state.cropRect = {
          x: clamp(w >= 0 ? state.startImgPt.x : state.startImgPt.x + w, 0, state.baseCanvas.width),
          y: clamp(h >= 0 ? state.startImgPt.y : state.startImgPt.y + h, 0, state.baseCanvas.height),
          w: Math.min(Math.abs(w), state.baseCanvas.width),
          h: Math.min(Math.abs(h), state.baseCanvas.height)
        };
        drawOverlay();
        return;
      }

      if (state.draftShape) {
        if (state.draftShape.type === 'pen') state.draftShape.pts.push([pt.x, pt.y]);
        else if (state.draftShape.type === 'arrow') { state.draftShape.x2 = pt.x; state.draftShape.y2 = pt.y; }
        else { state.draftShape.w = pt.x - state.draftShape.x; state.draftShape.h = pt.y - state.draftShape.y; }
        drawOverlay();
      }
    });

    const endPtr = (e) => {
      if (!state.pointerDown) return;
      state.pointerDown = false;
      el.overlayCanvas.classList.remove('panning');
      try { el.overlayCanvas.releasePointerCapture(e.pointerId); } catch (_) {}

      if (state.draftShape) {
        const s = state.draftShape;
        state.draftShape = null;
        if (s.type === 'blur') {
          applyMosaicBlur(s);
        } else {
          const valid = (s.type === 'pen' && s.pts.length > 2)
            || (s.type === 'arrow' && Math.hypot(s.x2 - s.x1, s.y2 - s.y1) > 6)
            || (s.type === 'rect' && Math.abs(s.w) > 4 && Math.abs(s.h) > 4);
          if (valid) {
            pushUndoSnapshot();
            drawShapeOnContext(state.baseCanvas.getContext('2d'), s, 1);
            renderStage(false);
          }
        }
        drawOverlay();
      }
    };
    el.overlayCanvas.addEventListener('pointerup', endPtr);
    el.overlayCanvas.addEventListener('pointercancel', endPtr);

    // Double-click image toggles Fit <-> 100%
    el.overlayCanvas.addEventListener('dblclick', () => {
      if (state.tool !== 'pan') return;
      if (state.fitMode) { state.panX = 0; state.panY = 0; setZoom(1.0, false); }
      else setZoom(1.0, true);
    });

    // Text overlay commit
    const commitTextOverlay = () => {
      const txt = el.txtOverlayInput.value.trim();
      closeDialog(el.modalText);
      if (!txt || !state.pendingTextPt) return;
      pushUndoSnapshot();
      const ctx = state.baseCanvas.getContext('2d');
      const fs = Math.max(18, Math.round((state.brushSize * 4.5) * Math.max(1, state.baseCanvas.width / 1000)));
      ctx.save();
      ctx.font = `700 ${fs}px "Segoe UI", -apple-system, Arial, sans-serif`;
      ctx.textBaseline = 'top';
      const lines = txt.split('\n');
      const lh = fs * 1.28;
      if (el.chkTextBackdrop.checked) {
        let mw = 0;
        lines.forEach((l) => { mw = Math.max(mw, ctx.measureText(l).width); });
        ctx.fillStyle = state.color === '#FFFFFF' ? 'rgba(15,23,42,0.82)' : 'rgba(255,255,255,0.92)';
        ctx.fillRect(state.pendingTextPt.x - 10, state.pendingTextPt.y - 6, mw + 20, lines.length * lh + 12);
      }
      ctx.fillStyle = state.color;
      lines.forEach((l, i) => ctx.fillText(l, state.pendingTextPt.x, state.pendingTextPt.y + i * lh));
      ctx.restore();
      renderStage(false);
    };
    el.btnCommitText.addEventListener('click', commitTextOverlay);
    el.txtOverlayInput.addEventListener('keydown', (e) => {
      if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); commitTextOverlay(); }
    });

    // Ariakit RadioGroup roving arrow-key navigation helper
    const bindRadioGroupKeys = (container, itemSel, onPick) => {
      if (!container) return;
      container.addEventListener('keydown', (e) => {
        if (!['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown', 'Home', 'End'].includes(e.key)) return;
        const items = Array.from(container.querySelectorAll(itemSel));
        const cur = items.indexOf(document.activeElement);
        if (cur < 0 || !items.length) return;
        e.preventDefault();
        let next = cur;
        if (e.key === 'ArrowRight' || e.key === 'ArrowDown') next = (cur + 1) % items.length;
        else if (e.key === 'ArrowLeft' || e.key === 'ArrowUp') next = (cur - 1 + items.length) % items.length;
        else if (e.key === 'Home') next = 0;
        else if (e.key === 'End') next = items.length - 1;
        items[next].focus();
        onPick(items[next]);
      });
    };

    // Export Modal controls
    el.btnSaveOpen.addEventListener('click', () => openExportModal());
    el.expFmtRow.querySelectorAll('.seg-btn').forEach((b) => {
      b.addEventListener('click', () => setExportFormat(b.dataset.fmt));
    });
    bindRadioGroupKeys(el.expFmtRow, '.seg-btn', (b) => setExportFormat(b.dataset.fmt));

    const selectPdfPage = (b) => {
      state.expPdfPage = b.dataset.pdfpage || 'fit';
      el.expPdfPageRow.querySelectorAll('.seg-btn').forEach((x) => {
        const on = x === b;
        x.classList.toggle('active', on);
        x.setAttribute('aria-checked', on ? 'true' : 'false');
      });
      updateExportMetaLabel();
    };
    if (el.expPdfPageRow) {
      el.expPdfPageRow.querySelectorAll('.seg-btn').forEach((b) => {
        b.addEventListener('click', () => selectPdfPage(b));
      });
      bindRadioGroupKeys(el.expPdfPageRow, '.seg-btn', selectPdfPage);
    }

    const selectExpSize = (c) => {
      state.expSize = c.dataset.size;
      el.expSizeGrid.querySelectorAll('.size-card').forEach((x) => {
        const on = x === c;
        x.classList.toggle('active', on);
        x.setAttribute('aria-checked', on ? 'true' : 'false');
      });
      updateExportEstimates();
    };
    el.expSizeGrid.querySelectorAll('.size-card').forEach((c) => {
      c.addEventListener('click', () => selectExpSize(c));
    });
    bindRadioGroupKeys(el.expSizeGrid, '.size-card', selectExpSize);

    el.inpExpW.addEventListener('input', () => {
      const nw = parseInt(el.inpExpW.value, 10);
      if (nw > 0 && state.baseCanvas.width) {
        el.inpExpH.value = String(Math.max(1, Math.round(nw * (state.baseCanvas.height / state.baseCanvas.width))));
        updateExportMetaLabel();
      }
    });
    el.inpExpH.addEventListener('input', () => {
      const nh = parseInt(el.inpExpH.value, 10);
      if (nh > 0 && state.baseCanvas.height) {
        el.inpExpW.value = String(Math.max(1, Math.round(nh * (state.baseCanvas.width / state.baseCanvas.height))));
        updateExportMetaLabel();
      }
    });
    [el.inpExportName, el.inpExpW, el.inpExpH].forEach((inp) => {
      inp.addEventListener('keydown', (e) => {
        if (e.key === 'Enter') { e.preventDefault(); performExport(false); }
      });
    });
    el.rngExpQual.addEventListener('input', () => {
      state.expQual = parseInt(el.rngExpQual.value, 10) || 88;
      el.lblExpQual.textContent = state.expQual + '%';
      updateExportEstimates();
    });
    el.btnConfirmExport.addEventListener('click', () => performExport(false));
    el.btnSaveDirectDesktop.addEventListener('click', () => performExport(true));

    document.querySelectorAll('[data-close]').forEach((b) => b.addEventListener('click', () => closeDialog($(b.dataset.close))));
    document.querySelectorAll('.modal-backdrop').forEach((bd) => {
      bd.addEventListener('click', (e) => { if (e.target === bd) closeDialog(bd); });
      // Ariakit Dialog focus trap (Tab / Shift+Tab stays inside open modal!)
      bd.addEventListener('keydown', (e) => {
        if (e.key !== 'Tab' || bd.hidden) return;
        const focusables = Array.from(bd.querySelectorAll('button:not([disabled]):not([hidden]), input:not([disabled]):not([hidden]), textarea:not([disabled]):not([hidden]), select:not([disabled]):not([hidden])'))
          .filter((n) => n.offsetParent !== null);
        if (!focusables.length) return;
        const first = focusables[0], last = focusables[focusables.length - 1];
        if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus(); }
        else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus(); }
      });
    });

    // Keyboard Shortcuts
    window.addEventListener('keydown', (e) => {
      const tag = (e.target && e.target.tagName) || '';
      const typing = tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT';

      if ((e.ctrlKey || e.metaKey) && (e.key.toLowerCase() === 'r' || e.code === 'KeyR') && !typing && state.baseCanvas.width) {
        e.preventDefault();
        transformImage(e.shiftKey ? 'rotL' : 'rotR');
        return;
      }
      if ((e.ctrlKey || e.metaKey) && (e.key.toLowerCase() === 's' || e.code === 'KeyS')) { e.preventDefault(); openExportModal(); return; }
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'o') { e.preventDefault(); triggerOpen(); return; }
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'c' && !typing) { e.preventDefault(); copyImageToClipboard(); return; }
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'e' && DESKTOP_MODE) { e.preventDefault(); el.btnRevealExplorer.click(); return; }
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'z' && !typing) { e.preventDefault(); if (e.shiftKey) redo(); else undo(); return; }
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'y' && !typing) { e.preventDefault(); redo(); return; }
      if (e.key === 'Escape') {
        if (!el.moreMenu.hidden) { closeMore(true); return; }
        const openModals = Array.from(document.querySelectorAll('.modal-backdrop:not([hidden])'));
        if (openModals.length) { openModals.forEach((m) => closeDialog(m)); return; }
        if (state.tool === 'crop') setTool('pan');
        return;
      }

      if (typing || !state.baseCanvas.width) return;

      const k = e.key.toLowerCase();
      if (e.key === 'ArrowRight') { e.preventDefault(); stepImg(1); }
      else if (e.key === 'ArrowLeft') { e.preventDefault(); stepImg(-1); }
      else if (e.key === 'Home') showItemAt(0);
      else if (e.key === 'End') showItemAt(state.items.length - 1);
      else if (e.key === '+' || e.key === '=') setZoom(state.zoom * 1.22, false);
      else if (e.key === '-') setZoom(state.zoom / 1.22, false);
      else if (e.key === '0' || e.key === ' ') { e.preventDefault(); setZoom(1.0, true); }
      else if (e.key === '1') { state.panX = 0; state.panY = 0; setZoom(1.0, false); }
      else if (k === 'e') el.btnToggleEdit.click();
      else if (k === 'i') el.btnToggleInfo.click();
      else if (k === 'f') el.btnToggleFilmstrip.click();
      else if (k === 'b') el.btnBackdrop.click();
      else if ((k === 'r' || e.code === 'KeyR') && !state.editOpen) transformImage(e.shiftKey ? 'rotL' : 'rotR');
      else if (k === 'l' || e.code === 'KeyL') transformImage('rotL');
      else if (e.key === 'F5') { e.preventDefault(); el.btnSlideshow.click(); }
      else if (e.key === 'Delete' && DESKTOP_MODE) el.btnDeleteRecycle.click();
      else if (state.editOpen) {
        const map = { v: 'pan', c: 'crop', k: 'eyedropper', a: 'arrow', r: 'rect', p: 'pen', t: 'text', u: 'blur' };
        if (map[k]) setTool(map[k]);
      }
    });
  }

  // ==========================================================================
  // BOOT
  // ==========================================================================
  bindEvents();
  initDesktopBridge();
})();
