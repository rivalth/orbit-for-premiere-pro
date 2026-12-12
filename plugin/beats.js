// Beat markers ("Ritim marker" tab).
//
// Flow: pick the selected music clip → the helper app decodes and analyses the media file
// (beats.plan over the local WebSocket, see src/Orbit.Beats) → the panel previews the result
// and adds all markers in ONE undo step. Every setting change re-plans instantly because the
// helper caches the analysis; only the "Analiz ayarları" section triggers a new analysis.
//
// Uses helpers declared in main.js: request, log, activeContext, transact, selectedTrackItems.
// Wrapped in a function so its names cannot clash with main.js.

(() => {
const ppro = require("premierepro");
const BEAT_TAG = "orbit:beat";
const BEAT_SETTINGS_KEY = "orbit.beats.settings";
const BEAT_PRESETS_KEY = "orbit.beats.presets";
const MARKER_COLORS = ["Yeşil", "Kırmızı", "Mor", "Turuncu", "Sarı", "Beyaz", "Mavi", "Camgöbeği"];
const ANALYSIS_TIMEOUT_MS = 180000;

let beatClip = null;
let beatPlan = null;
let beatBusy = false;
let downbeatShift = 0;
let previewTimer = null;
let previewSeq = 0;

const byId = (id) => document.getElementById(id);

// ---------------------------------------------------------------- settings

const NUMBER_FIELDS = ["bt-every", "bt-start", "bt-offset", "bt-minstr", "bt-sens", "bt-mingap", "bt-bpm", "bt-minbpm", "bt-maxbpm", "bt-bpb", "bt-tight"];
const SELECT_FIELDS = ["bt-source", "bt-subdiv", "bt-range", "bt-target", "bt-color", "bt-dcolor", "bt-bpm-mode", "bt-focus"];
const TEXT_FIELDS = ["bt-name"];
const CHECK_FIELDS = ["bt-grid", "bt-replace"];
// Changing these needs a new analysis (the rest only re-plans).
const ANALYSIS_FIELDS = ["bt-bpm-mode", "bt-bpm", "bt-minbpm", "bt-maxbpm", "bt-focus", "bt-bpb", "bt-tight", "bt-grid"];

function num(id, fallback) {
  const v = parseFloat(byId(id).value);
  return Number.isFinite(v) ? v : fallback;
}

function readSettings() {
  const s = { downbeatShift };
  for (const id of [...NUMBER_FIELDS, ...SELECT_FIELDS, ...TEXT_FIELDS]) s[id] = byId(id).value;
  for (const id of CHECK_FIELDS) s[id] = !!byId(id).checked;
  return s;
}

function writeSettings(s) {
  if (!s) return;
  for (const id of [...NUMBER_FIELDS, ...SELECT_FIELDS, ...TEXT_FIELDS]) if (s[id] !== undefined) byId(id).value = s[id];
  for (const id of CHECK_FIELDS) if (s[id] !== undefined) byId(id).checked = !!s[id];
  downbeatShift = Number.isFinite(s.downbeatShift) ? s.downbeatShift : 0;
  refreshLabels();
}

function refreshLabels() {
  byId("bt-offset-val").textContent = `${num("bt-offset", 0)} ms`;
  byId("bt-minstr-val").textContent = `%${num("bt-minstr", 0)}`;
  byId("bt-sens-val").textContent = `${num("bt-sens", 50)}`;
  byId("bt-tight-val").textContent = `${num("bt-tight", 400)}`;
  byId("bt-shift-val").textContent = ` ${downbeatShift} `;
  const source = byId("bt-source").value;
  document.querySelectorAll(".grid-only").forEach((e) => e.classList.toggle("hidden", source === "onsets"));
  document.querySelectorAll(".onset-only").forEach((e) => e.classList.toggle("hidden", source !== "onsets"));
  byId("bt-bpm").disabled = byId("bt-bpm-mode").value !== "fixed";
}

async function timeRange(sequence) {
  const mode = byId("bt-range").value;
  if (mode === "inout") {
    const a = (await sequence.getInPoint()).seconds;
    const b = (await sequence.getOutPoint()).seconds;
    return b > a ? { start: a, end: b } : {};
  }
  if (mode === "playhead") return { start: (await sequence.getPlayerPosition()).seconds };
  return {};
}

/** Timeline seconds → media seconds for this clip (for clip markers). */
function toMedia(t) {
  const c = beatClip;
  return c.reversed ? c.outPoint - (t - c.start) * c.speed : c.inPoint + (t - c.start) * c.speed;
}

async function buildRequest() {
  const { sequence } = await activeContext();
  const range = await timeRange(sequence);
  const target = byId("bt-target").value;
  const fixed = byId("bt-bpm-mode").value === "fixed";
  const request = {
    mediaPath: beatClip.mediaPath,
    analysis: {
      fixedBpm: fixed ? num("bt-bpm", 120) : null,
      minBpm: num("bt-minbpm", 60),
      maxBpm: num("bt-maxbpm", 200),
      focus: byId("bt-focus").value,
      beatsPerBar: num("bt-bpb", 4),
      tightness: num("bt-tight", 400),
      constantTempo: byId("bt-grid").checked,
    },
    markers: {
      source: byId("bt-source").value,
      everyN: num("bt-every", 1),
      startIndex: num("bt-start", 0),
      subdivision: num("bt-subdiv", 1),
      offsetMs: num("bt-offset", 0),
      downbeatShift,
      minStrength: num("bt-minstr", 0) / 100,
      sensitivity: num("bt-sens", 50),
      minGapMs: num("bt-mingap", 0),
      nameTemplate: byId("bt-name").value,
      colorIndex: num("bt-color", 0),
      downbeatColorIndex: num("bt-dcolor", 1),
    },
  };
  if (target === "sequence") {
    request.clip = {
      startSeconds: beatClip.start,
      inPointSeconds: beatClip.inPoint,
      outPointSeconds: beatClip.outPoint,
      speed: beatClip.speed,
      reversed: beatClip.reversed,
    };
    if (range.start !== undefined) request.markers.rangeStart = range.start;
    if (range.end !== undefined) request.markers.rangeEnd = range.end;
  } else {
    // Clip markers live in media time; limit them to the part of the song the clip uses.
    let a = range.start !== undefined ? toMedia(Math.max(range.start, beatClip.start)) : beatClip.inPoint;
    let b = range.end !== undefined ? toMedia(Math.min(range.end, beatClip.end)) : beatClip.outPoint;
    if (beatClip.reversed) [a, b] = [b, a];
    request.markers.rangeStart = Math.max(a, beatClip.inPoint);
    request.markers.rangeEnd = Math.min(b, beatClip.outPoint);
  }
  return { request, target };
}

// ---------------------------------------------------------------- clip

async function pickClip() {
  const { sequence } = await activeContext();
  const items = await selectedTrackItems(sequence);
  if (items.length === 0) throw new Error("Timeline'da müzik klibini seçin");
  // Audio clips first; a video clip also works if its file has sound.
  const ordered = [
    ...items.filter((i) => i instanceof ppro.AudioClipTrackItem),
    ...items.filter((i) => !(i instanceof ppro.AudioClipTrackItem)),
  ];
  let lastError = null;
  for (const item of ordered) {
    try {
      const start = (await item.getStartTime()).seconds;
      const end = (await item.getEndTime()).seconds;
      const inP = (await item.getInPoint()).seconds;
      const outP = (await item.getOutPoint()).seconds;
      const clipItem = ppro.ClipProjectItem.cast(await item.getProjectItem());
      const mediaPath = await clipItem.getMediaFilePath();
      if (!mediaPath) throw new Error("klip bir dosyaya bağlı değil (iç içe sekans olabilir)");
      let reversed = false;
      try {
        reversed = !!(await item.isSpeedReversed());
      } catch {
        /* older builds */
      }
      // Speed from durations: works whether getSpeed() reports 1.0 or 100.
      const duration = end - start;
      const speed = duration > 0 ? Math.abs(outP - inP) / duration : 1;
      beatClip = {
        name: await item.getName(),
        mediaPath,
        clipItem,
        start,
        end,
        inPoint: Math.min(inP, outP),
        outPoint: Math.max(inP, outP),
        speed: speed > 0.01 ? speed : 1,
        reversed,
      };
      const fileName = mediaPath.split(/[\\/]/).pop();
      byId("bt-clip").textContent =
        `${beatClip.name} · ${fileName} · timeline ${fmt(start)}–${fmt(end)}` + (Math.abs(beatClip.speed - 1) > 0.001 ? ` · hız %${Math.round(beatClip.speed * 100)}` : "") + (reversed ? " · ters" : "");
      byId("bt-clip").classList.remove("muted");
      return;
    } catch (err) {
      lastError = err;
    }
  }
  throw new Error(`Seçili kliplerden dosya yolu okunamadı: ${lastError ? lastError.message || lastError : "?"}`);
}

function fmt(seconds) {
  const m = Math.floor(seconds / 60);
  const s = seconds - m * 60;
  return `${m}:${s.toFixed(2).padStart(5, "0")}`;
}

// ---------------------------------------------------------------- analysis / preview

async function analyze({ quiet = false } = {}) {
  if (!beatClip) await pickClip();
  const seq = ++previewSeq;
  const { request } = await buildRequest();
  setSummary("Analiz ediliyor…", true);
  const result = await request_("beats.plan", request);
  if (seq !== previewSeq) return; // a newer preview superseded this one
  beatPlan = result;
  renderSummary(result);
  if (!quiet) {
    const a = result.analysis;
    log(`Ritim: ${a.bpm} BPM, ${result.markers.length} marker (${a.cached ? "önbellekten" : `çözme ${a.decodeMs} ms, analiz ${a.analysisMs} ms, ${a.decoder}`})`, false);
  }
}

function request_(method, params) {
  return request(method, params, ANALYSIS_TIMEOUT_MS);
}

function setSummary(text, muted) {
  const e = byId("bt-summary");
  e.textContent = text;
  e.classList.toggle("muted", !!muted);
}

function renderSummary(result) {
  const a = result.analysis;
  const count = result.markers.length;
  const confidence = Math.round(a.tempoConfidence * 100);
  const downbeat = ((a.downbeatPhase + downbeatShift) % a.beatsPerBar + a.beatsPerBar) % a.beatsPerBar + 1;
  const lines = [
    `${a.bpm.toFixed(2)} BPM · tempo güveni %${confidence}${confidence < 10 ? " (düşük: alternatiflere bakın)" : ""}`,
    `${a.beatCount} vuruş, ${a.onsetCount} transient · ${a.beatsPerBar}/4, ilk "1" = ${downbeat}. vuruş`,
    `${count} marker${result.truncated ? " (üst sınıra takıldı)" : ""}`,
  ];
  setSummary(lines.join("\n"), false);

  const cands = byId("bt-cands");
  cands.innerHTML = "";
  const options = [];
  for (const c of a.tempoCandidates || []) if (Math.abs(c.bpm / a.bpm - 1) > 0.03) options.push(c.bpm);
  options.push(a.bpm / 2, a.bpm * 2);
  const seen = new Set();
  for (const bpm of options) {
    const rounded = Math.round(bpm * 100) / 100;
    if (rounded < 30 || rounded > 300 || seen.has(Math.round(rounded))) continue;
    seen.add(Math.round(rounded));
    const b = document.createElement("button");
    b.className = "mini cand";
    b.textContent = `${rounded}`;
    b.title = "Bu tempoyla yeniden analiz et";
    b.addEventListener("click", () => {
      byId("bt-bpm-mode").value = "fixed";
      byId("bt-bpm").value = rounded;
      onSettingChanged("bt-bpm");
    });
    cands.appendChild(b);
  }
  if (cands.childNodes.length) {
    const label = document.createElement("span");
    label.className = "muted";
    label.textContent = "Alternatif tempolar:";
    cands.insertBefore(label, cands.firstChild);
  }

  const apply = byId("bt-apply");
  apply.disabled = count === 0;
  apply.textContent = count > 0 ? `${count} marker ekle` : "Marker ekle";
}

function schedulePreview() {
  if (!beatClip || !beatPlan) return;
  clearTimeout(previewTimer);
  previewTimer = setTimeout(() => runBusy(() => analyze({ quiet: true })), 250);
}

function onSettingChanged(id) {
  refreshLabels();
  localStorage.setItem(BEAT_SETTINGS_KEY, JSON.stringify(readSettings()));
  if (ANALYSIS_FIELDS.includes(id)) byId("bt-apply").disabled = true;
  schedulePreview();
}

// ---------------------------------------------------------------- markers

async function markerOwner(target) {
  const { project, sequence } = await activeContext();
  return { project, owner: target === "clip" ? beatClip.clipItem : sequence };
}

async function taggedMarkers(markers) {
  const out = [];
  for (const m of await markers.getMarkers()) {
    const comments = await m.getComments();
    if (comments && comments.startsWith(BEAT_TAG)) out.push(m);
  }
  return out;
}

async function applyMarkers() {
  if (!beatPlan) throw new Error("Önce analiz edin");
  // Re-plan so the markers match the current settings exactly.
  await analyze({ quiet: true });
  const { target } = await buildRequest();
  const planned = beatPlan.markers;
  if (planned.length === 0) throw new Error("Eklenecek marker yok");
  const { project, owner } = await markerOwner(target);
  let markers = await ppro.Markers.getMarkers(owner);
  const old = byId("bt-replace").checked ? await taggedMarkers(markers) : [];

  const t0 = Date.now();
  const ok = transact(project, `Orbit: ${planned.length} ritim marker'ı`, () => [
    ...old.map((m) => markers.createRemoveMarkerAction(m)),
    ...planned.map((m) =>
      markers.createAddMarkerAction(m.name, ppro.Marker.MARKER_TYPE_COMMENT, ppro.TickTime.createWithSeconds(m.t), ppro.TickTime.TIME_ZERO, m.comment)
    ),
  ]);
  if (!ok) throw new Error("Premiere işlemi reddetti (executeTransaction false döndü)");
  const addMs = Date.now() - t0;

  // Colors need the marker objects, which only exist after the add: second undo step.
  let colored = 0;
  if (planned.some((m) => m.color !== 0)) {
    markers = await ppro.Markers.getMarkers(owner);
    const byName = new Map();
    for (const m of planned) {
      if (!byName.has(m.name)) byName.set(m.name, []);
      byName.get(m.name).push(m);
    }
    const work = [];
    for (const marker of await taggedMarkers(markers)) {
      const list = byName.get(await marker.getName());
      if (!list) continue;
      const t = (await marker.getStart()).seconds;
      const match = list.find((m) => Math.abs(m.t - t) < 0.05);
      if (match && match.color !== 0) work.push([marker, match.color]);
    }
    if (work.length) {
      transact(project, "Orbit: ritim marker renkleri", () => work.map(([m, c]) => m.createSetColorByIndexAction(c)));
      colored = work.length;
    }
  }
  log(`${planned.length} marker eklendi (${addMs} ms${old.length ? `, ${old.length} eski silindi` : ""}${colored ? `, ${colored} renklendi` : ""}). Geri almak için Ctrl+Z${colored ? " (renkler ayrı adım)" : ""}.`);
  return { added: planned.length, removed: old.length, colored };
}

async function clearMarkers() {
  const { project, sequence } = await activeContext();
  const owners = [["sekans", sequence]];
  if (beatClip) owners.push(["klip", beatClip.clipItem]);
  let total = 0;
  for (const [label, owner] of owners) {
    const markers = await ppro.Markers.getMarkers(owner);
    const tagged = await taggedMarkers(markers);
    if (tagged.length === 0) continue;
    transact(project, `Orbit: ${tagged.length} ritim marker'ını sil`, () => tagged.map((m) => markers.createRemoveMarkerAction(m)));
    log(`${label}: ${tagged.length} Orbit ritim marker'ı silindi`, false);
    total += tagged.length;
  }
  if (total === 0) log("Silinecek Orbit ritim marker'ı yok", false);
}

// ---------------------------------------------------------------- presets

function loadPresets() {
  try {
    return JSON.parse(localStorage.getItem(BEAT_PRESETS_KEY) || "{}");
  } catch {
    return {};
  }
}

function renderPresets(selected) {
  const select = byId("bt-presets");
  const presets = loadPresets();
  select.innerHTML = "";
  const first = document.createElement("option");
  first.value = "";
  first.textContent = "Ön ayarlar…";
  select.appendChild(first);
  for (const name of Object.keys(presets).sort()) {
    const o = document.createElement("option");
    o.value = name;
    o.textContent = name;
    select.appendChild(o);
  }
  select.value = selected || "";
}

// ---------------------------------------------------------------- wiring

async function runBusy(fn) {
  if (beatBusy) return;
  beatBusy = true;
  try {
    await fn();
  } catch (err) {
    setSummary(`Hata: ${err.message || err}`, false);
    log(`Ritim: ${err.message || err}`, false);
  } finally {
    beatBusy = false;
  }
}

function wireBeats() {
  const root = byId("tab-beats");
  if (!root || root.dataset.wired) return;
  root.dataset.wired = "1";

  for (const id of ["bt-color", "bt-dcolor"]) {
    const select = byId(id);
    MARKER_COLORS.forEach((name, i) => {
      const o = document.createElement("option");
      o.value = String(i);
      o.textContent = name;
      select.appendChild(o);
    });
  }
  byId("bt-dcolor").value = "1";
  try {
    writeSettings(JSON.parse(localStorage.getItem(BEAT_SETTINGS_KEY) || "null"));
  } catch {
    /* ignore broken settings */
  }
  refreshLabels();
  renderPresets();

  for (const id of [...NUMBER_FIELDS, ...TEXT_FIELDS]) {
    byId(id).addEventListener("input", () => onSettingChanged(id));
    byId(id).addEventListener("change", () => onSettingChanged(id));
  }
  for (const id of [...SELECT_FIELDS, ...CHECK_FIELDS]) byId(id).addEventListener("change", () => onSettingChanged(id));

  byId("bt-shift-dec").addEventListener("click", () => {
    downbeatShift--;
    onSettingChanged("shift");
  });
  byId("bt-shift-inc").addEventListener("click", () => {
    downbeatShift++;
    onSettingChanged("shift");
  });
  byId("bt-adv-toggle").addEventListener("click", () => {
    const adv = byId("bt-adv");
    adv.classList.toggle("hidden");
    byId("bt-adv-toggle").textContent = `Analiz ayarları ${adv.classList.contains("hidden") ? "▸" : "▾"}`;
  });

  byId("bt-pick").addEventListener("click", () =>
    runBusy(async () => {
      beatPlan = null;
      await pickClip();
      await analyze();
    })
  );
  byId("bt-analyze").addEventListener("click", () => runBusy(() => analyze()));
  byId("bt-apply").addEventListener("click", () => runBusy(applyMarkers));
  byId("bt-clear").addEventListener("click", () => runBusy(clearMarkers));

  byId("bt-presets").addEventListener("change", () => {
    const name = byId("bt-presets").value;
    if (!name) return;
    writeSettings(loadPresets()[name]);
    byId("bt-preset-name").value = name;
    onSettingChanged("preset");
  });
  byId("bt-preset-save").addEventListener("click", () => {
    const name = (byId("bt-preset-name").value || "").trim();
    if (!name) return log("Ön ayar için bir ad yazın", false);
    const presets = loadPresets();
    presets[name] = readSettings();
    localStorage.setItem(BEAT_PRESETS_KEY, JSON.stringify(presets));
    renderPresets(name);
    log(`Ön ayar kaydedildi: ${name}`, false);
  });
  byId("bt-preset-del").addEventListener("click", () => {
    const name = byId("bt-presets").value;
    if (!name) return;
    const presets = loadPresets();
    delete presets[name];
    localStorage.setItem(BEAT_PRESETS_KEY, JSON.stringify(presets));
    renderPresets();
  });
}

// Wheel slice "Ritim marker": the selected music clip, analysed and marked with the
// settings last used in this tab (or the defaults), in one move.
PROBES["beats.applyToSelection"] = async () => {
  if (beatBusy) throw new Error("Ritim marker işlemi zaten sürüyor");
  beatBusy = true;
  try {
    beatClip = null;
    beatPlan = null;
    await pickClip();
    await analyze({ quiet: true });
    const r = await applyMarkers();
    return { ...r, message: `${r.added} ritim marker'ı eklendi (${beatPlan.analysis.bpm} BPM)` };
  } finally {
    beatBusy = false;
  }
};

wireBeats();
})();
