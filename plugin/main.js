// Orbit panel for Premiere Pro. Beat markers live in beats.js.
//
// Connection: connects to the Orbit helper app's local WebSocket (127.0.0.1 only),
//             pairs once with the code the helper shows, then reconnects by itself.
// Commands:   the wheel's panel slices (PiP, effect presets, beat markers...) arrive here
//             as JSON-RPC requests and run through the Premiere DOM API.
// Presets: apply an effect preset the helper parsed from a .prfpset file. Every probe can run
//          from the panel buttons (no helper needed) or from the bridge console.
//
// Plain JavaScript, no build step: load this folder with UXP Developer Tool.

const ppro = require("premierepro");
const uxp = require("uxp");

const PORT = 52741;
const URLS = [`ws://127.0.0.1:${PORT}/orbit`, `ws://localhost:${PORT}/orbit`];
const HEALTH = [`http://127.0.0.1:${PORT}/health`, `http://localhost:${PORT}/health`];
const TOKEN_KEY = "orbit.token";
const MARKER_TAG = "orbit:marker";

function platformName() {
  try {
    return require("os").platform();
  } catch {
    return "unknown";
  }
}

let socket = null;
let urlIndex = 0;
let paired = false;
let heartbeatTimer = null;
let reconnectTimer = null;
let reconnectDelay = 1000;
let heartbeatSeq = 0;
let panelVisible = false;
let nextId = 1;
const pending = new Map();

// ---------------------------------------------------------------- UI helpers

const $ = (sel) => document.querySelector(sel);

function log(message, sendToBridge = true) {
  const line = `${new Date().toLocaleTimeString()} ${message}`;
  const el = $("#log");
  if (el) {
    el.textContent += line + "\n";
    el.scrollTop = el.scrollHeight;
  }
  console.log(line);
  if (sendToBridge) notify("log", { message });
}

function setStatus(text, kind) {
  const el = $("#status");
  if (!el) return;
  el.textContent = text;
  el.className = `status ${kind}`;
}

// ---------------------------------------------------------------- transport

function send(obj) {
  if (socket && socket.readyState === 1) socket.send(JSON.stringify(obj));
}

function notify(method, params) {
  if (paired) send({ jsonrpc: "2.0", method, params });
}

function request(method, params, timeoutMs = 0) {
  if (!socket || socket.readyState !== 1) return Promise.reject(new Error("Yardımcı uygulamaya bağlı değil"));
  const id = nextId++;
  send({ jsonrpc: "2.0", id, method, params });
  return new Promise((resolve, reject) => {
    pending.set(id, { resolve, reject });
    if (timeoutMs > 0) {
      setTimeout(() => {
        if (!pending.has(id)) return;
        pending.delete(id);
        reject(new Error(`${method}: ${Math.round(timeoutMs / 1000)} sn içinde yanıt gelmedi`));
      }, timeoutMs);
    }
  });
}

function connect() {
  clearTimeout(reconnectTimer);
  if (socket && (socket.readyState === 0 || socket.readyState === 1)) return;
  const url = URLS[urlIndex % URLS.length];
  setStatus(`Bağlanıyor: ${url}`, "wait");
  log(`Connecting to ${url}`, false);
  let opened = false;
  try {
    socket = new WebSocket(url);
  } catch (err) {
    log(`WebSocket constructor threw for ${url}: ${err}`, false);
    scheduleReconnect(true);
    return;
  }

  socket.onopen = async () => {
    opened = true;
    reconnectDelay = 1000;
    log(`WebSocket open: ${url}`, false);
    const code = ($("#code") && $("#code").value || "").trim();
    try {
      const result = await request("hello", {
        url,
        hostVersion: uxp.host.version,
        uxpVersion: uxp.versions ? uxp.versions.uxp : "?",
        platform: platformName(),
        token: localStorage.getItem(TOKEN_KEY) || undefined,
        pairingCode: code || undefined,
      });
      if (result && result.token) localStorage.setItem(TOKEN_KEY, result.token);
      paired = true;
      setStatus(`Bağlı (${url.includes("localhost") ? "localhost" : "127.0.0.1"})`, "on");
      log(`Orbit'e bağlandı (${url})`);
      notify("lifecycle", { event: "connected", panelVisible });
      startHeartbeat((result && result.heartbeatSeconds) || 2);
    } catch (err) {
      setStatus("Eşleştirme gerekli: kodu girip Bağlan'a bas", "wait");
      log(`hello rejected: ${err.message || err}`, false);
      localStorage.removeItem(TOKEN_KEY);
    }
  };

  socket.onmessage = (event) => onMessage(event.data);

  socket.onerror = (event) => {
    log(`WebSocket error on ${url}: ${event && event.message ? event.message : "(no detail)"}`, false);
  };

  socket.onclose = (event) => {
    paired = false;
    stopHeartbeat();
    for (const [, p] of pending) p.reject(new Error("socket closed"));
    pending.clear();
    log(`WebSocket closed (code ${event.code}) on ${url}`, false);
    if (!opened) diagnoseHttp();
    scheduleReconnect(!opened);
  };
}

function scheduleReconnect(tryNextUrl) {
  if (tryNextUrl) urlIndex++;
  setStatus(`Bağlı değil, ${Math.round(reconnectDelay / 1000)} sn sonra tekrar`, "off");
  reconnectTimer = setTimeout(connect, reconnectDelay);
  reconnectDelay = Math.min(reconnectDelay * 2, 15000);
}

// If WebSocket fails, check whether plain HTTP reaches the bridge. This tells
// "bridge not running" apart from "manifest/OS blocks ws://".
async function diagnoseHttp() {
  for (const url of HEALTH) {
    try {
      const res = await fetch(url);
      log(`HTTP ${url} -> ${res.status} (bridge is reachable over HTTP; WebSocket was refused)`, false);
      return;
    } catch (err) {
      log(`HTTP ${url} failed: ${err.message || err}`, false);
    }
  }
}

function startHeartbeat(seconds) {
  stopHeartbeat();
  heartbeatTimer = setInterval(() => {
    notify("heartbeat", { seq: ++heartbeatSeq, panelVisible, t: Date.now() });
  }, seconds * 1000);
}

function stopHeartbeat() {
  if (heartbeatTimer) clearInterval(heartbeatTimer);
  heartbeatTimer = null;
}

async function onMessage(data) {
  let msg;
  try {
    msg = JSON.parse(data);
  } catch {
    return;
  }
  if (msg.id !== undefined && pending.has(msg.id) && !msg.method) {
    const p = pending.get(msg.id);
    pending.delete(msg.id);
    if (msg.error) p.reject(new Error(msg.error.message));
    else p.resolve(msg.result);
    return;
  }
  if (!msg.method) return;
  const handler = PROBES[msg.method];
  if (!handler) {
    send({ jsonrpc: "2.0", id: msg.id, error: { code: -32601, message: `unknown method ${msg.method}` } });
    return;
  }
  try {
    const result = await handler(msg.params || {});
    send({ jsonrpc: "2.0", id: msg.id, result: result === undefined ? null : result });
  } catch (err) {
    log(`${msg.method} threw: ${err.message || err}`);
    send({ jsonrpc: "2.0", id: msg.id, error: { code: -32000, message: String(err.message || err) } });
  }
}

// ---------------------------------------------------------------- Premiere commands

async function activeContext() {
  const project = await ppro.Project.getActiveProject();
  if (!project) throw new Error("Açık proje yok");
  const sequence = await project.getActiveSequence();
  if (!sequence) throw new Error("Etkin sekans yok");
  return { project, sequence };
}

// All edits go through lockedAccess + executeTransaction (required since 26.3).
// buildActions runs inside the lock and returns the actions for one undo step.
function transact(project, undoName, buildActions) {
  let ok = false;
  project.lockedAccess(() => {
    ok = project.executeTransaction((compound) => {
      for (const action of buildActions()) compound.addAction(action);
    }, undoName);
  });
  return ok;
}

async function selectedTrackItems(sequence) {
  const selection = await sequence.getSelection();
  return selection ? await selection.getTrackItems() : [];
}

async function selectedVideoItems(sequence) {
  const items = await selectedTrackItems(sequence);
  return items.filter((i) => i instanceof ppro.VideoClipTrackItem);
}

function makePoint(x, y) {
  try {
    return new ppro.PointF(x, y);
  } catch {
    try {
      return ppro.PointF(x, y);
    } catch {
      return { x, y };
    }
  }
}

function describeValue(v) {
  if (v === null || v === undefined) return v;
  if (typeof v !== "object") return v;
  if (v.value !== undefined) return describeValue(v.value);
  if (v.x !== undefined && v.y !== undefined) return { x: v.x, y: v.y };
  try {
    return JSON.parse(JSON.stringify(v));
  } catch {
    return String(v);
  }
}

async function findComponent(trackItem, matchName) {
  const chain = await trackItem.getComponentChain();
  const count = chain.getComponentCount();
  for (let i = 0; i < count; i++) {
    const component = chain.getComponentAtIndex(i);
    if ((await component.getMatchName()) === matchName) return { chain, component, index: i };
  }
  return { chain, component: null, index: -1 };
}

async function paramsOf(component) {
  const out = [];
  const count = component.getParamCount();
  for (let i = 0; i < count; i++) {
    const p = component.getParam(i);
    let value;
    try {
      value = describeValue(await p.getStartValue());
    } catch (err) {
      value = `error: ${err.message || err}`;
    }
    out.push({ index: i, name: p.displayName, value });
  }
  return out;
}

// ---------------------------------------------------------------- effect presets
//
// Premiere has no shortcut and UXP has no API for effect presets, so the helper
// parses the .prfpset file and sends its effects here as JSON (see
// src/Orbit.Core/Presets/EffectPresets.cs). This re-creates them with UXP calls.

function pointOf(desc) {
  if (!desc) return null;
  if (Array.isArray(desc) && desc.length >= 2) return { x: desc[0], y: desc[1] };
  if (typeof desc.x === "number" && typeof desc.y === "number") return desc;
  return null;
}

// The preset stores points as 0..1 of the frame. UXP may use pixels: we decide per
// parameter from its current value (a default like 960,540 means pixels).
async function pointUnits(param, frame) {
  let p = null;
  try {
    p = pointOf(describeValue(await param.getStartValue()));
  } catch {
    // keep normalized
  }
  return p && (Math.abs(p.x) > 2 || Math.abs(p.y) > 2)
    ? { w: frame.width, h: frame.height, mode: "pixels" }
    : { w: 1, h: 1, mode: "normalized" };
}

function presetValue(v, units) {
  switch (v.kind) {
    case "number":
      return v.value;
    case "bool":
      return !!v.value;
    case "point":
      return makePoint(v.x * units.w, v.y * units.h);
    case "color":
      return new ppro.Color(v.r, v.g, v.b, v.a);
    default:
      throw new Error(`unknown value kind ${v.kind}`);
  }
}

function sameValue(desc, v) {
  if (v.kind === "number") return typeof desc === "number" && Math.abs(desc - v.value) < 1e-6;
  if (v.kind === "bool") return desc === !!v.value;
  return false;
}

// Premiere's raw interpolation codes in .prfpset (0 linear, 4 hold, 5+ bezier) are
// read from sample files, not documented: the Windows test list checks them.
function interpolationMode(code) {
  const modes = (ppro.Constants && ppro.Constants.InterpolationMode) || ppro.InterpolationMode || {};
  if (code === 4) return modes.HOLD;
  if (code >= 5) return modes.BEZIER;
  return modes.LINEAR;
}

// Keyframe offsets are relative to the preset's anchor; map them onto this clip
// following the preset type chosen when it was saved (scale / in / out).
function keyframeTicks(offset, comp, clip) {
  let t = offset;
  if (comp.anchorType === 0 && comp.durationTicks > 0) t = (offset * clip.durTicks) / comp.durationTicks;
  else if (comp.anchorType === 2) t = clip.durTicks - (comp.durationTicks - offset);
  return ppro.TickTime.createWithTicks(String(Math.round(clip.inTicks + t)));
}

// Finds the live parameter for a preset parameter: same index if the name and value
// type agree, otherwise by name (the preset may come from another Premiere version).
async function liveParams(component) {
  const out = [];
  for (let i = 0; i < component.getParamCount(); i++) {
    const param = component.getParam(i);
    let kind = "unknown";
    try {
      kind = valueKind(describeValue(await param.getStartValue()));
    } catch {
      // unreadable: do not rule it out
    }
    out.push({ param, kind, name: (param.displayName || "").trim() });
  }
  return out;
}

function valueKind(desc) {
  if (typeof desc === "number") return "number";
  if (typeof desc === "boolean") return "bool";
  if (pointOf(desc)) return "point";
  return "unknown";
}

// A number never goes into a checkbox and a point never into a slider, even if the
// index says so: the index can shift between Premiere versions.
function fits(entry, p) {
  if (entry.kind === "unknown") return true;
  if (p.value.kind === "color") return entry.kind === "unknown";
  return entry.kind === p.value.kind;
}

function matchParam(live, p) {
  const name = (p.name || "").trim();
  const byIndex = live[p.index];
  const nameOk = (l) => !name || !l.name || l.name === name;
  if (byIndex && nameOk(byIndex) && fits(byIndex, p)) return byIndex.param;
  const byName = name ? live.find((l) => l.name === name && fits(l, p)) : null;
  return byName ? byName.param : null;
}

// Builds the actions that give `component` the preset's values. Nothing runs yet.
async function presetParamActions(component, comp, clip, frame, report) {
  const actions = [];
  const live = await liveParams(component);
  let set = 0;
  for (const p of comp.params) {
    if (p.unsupported) {
      report.skipped.push(`${comp.displayName} / ${p.name.trim() || "#" + p.index}: ${p.unsupported}`);
      continue;
    }
    if (!p.value) continue; // group headers and other layout-only controls
    const param = matchParam(live, p);
    const label = `${comp.displayName} / ${p.name.trim() || "#" + p.index}`;
    if (!param) {
      report.skipped.push(`${label}: no parameter with this name and value type on this effect`);
      continue;
    }
    try {
      const units = p.value.kind === "point" ? await pointUnits(param, frame) : null;
      if (units) report.pointUnits = units.mode;
      const keyframes = p.keyframes || [];
      if (keyframes.length > 0 && (await param.areKeyframesSupported())) {
        actions.push(param.createSetTimeVaryingAction(true));
        for (const k of keyframes) {
          const kf = param.createKeyframe(presetValue(k.value, units));
          kf.position = keyframeTicks(k.offsetTicks, comp, clip);
          actions.push(param.createAddKeyframeAction(kf));
          const mode = interpolationMode(k.interpolation);
          if (mode !== undefined) actions.push(param.createSetInterpolationAtKeyframeAction(kf.position, mode, true));
          report.keyframes++;
        }
      } else {
        if (param.isTimeVarying()) actions.push(param.createSetTimeVaryingAction(false));
        actions.push(param.createSetValueAction(param.createKeyframe(presetValue(p.value, units)), true));
      }
      set++;
    } catch (err) {
      report.skipped.push(`${label}: ${err.message || err}`);
    }
  }
  return { actions, set };
}

// One parameter whose preset value differs from the new effect's default: used to
// check whether values set on a not-yet-added effect survived adding it.
async function probeParam(component, comp) {
  const live = await liveParams(component);
  for (const p of comp.params) {
    if (p.unsupported || !p.value || (p.value.kind !== "number" && p.value.kind !== "bool")) continue;
    const param = matchParam(live, p);
    if (!param) continue;
    try {
      const before = describeValue(await param.getStartValue());
      if (!sameValue(before, p.value)) return p;
    } catch {
      // try the next one
    }
  }
  return null;
}

async function applyPreset(preset) {
  const { project, sequence } = await activeContext();
  const items = await selectedVideoItems(sequence);
  if (items.length === 0) throw new Error("Timeline'da en az bir video klibi seçin");
  const frame = await sequence.getFrameSize();
  const t0 = Date.now();
  const report = {
    preset: preset.name,
    clips: items.length,
    effectsAdded: 0,
    effectsEdited: 0,
    paramsSet: 0,
    keyframes: 0,
    undoSteps: 0,
    pointUnits: null,
    skipped: [],
  };

  // 1. Prepare: create new effects (not added yet) and resolve built-in ones (Motion, Opacity...).
  const jobs = [];
  for (const item of items) {
    const chain = await item.getComponentChain();
    const clip = { inTicks: (await item.getInPoint()).ticksNumber, durTicks: (await item.getDuration()).ticksNumber };
    for (const comp of preset.components) {
      if (comp.intrinsic) {
        const { component } = await findComponent(item, comp.matchName);
        if (!component) report.skipped.push(`${comp.displayName}: not on this clip`);
        else jobs.push({ add: false, item, chain, comp, clip, target: component });
        continue;
      }
      try {
        const created = await ppro.VideoFilterFactory.createComponent(comp.matchName);
        jobs.push({ add: true, item, chain, comp, clip, target: created, probe: await probeParam(created, comp) });
      } catch (err) {
        report.skipped.push(`${comp.displayName} (${comp.matchName}): effect not installed? ${err.message || err}`);
      }
    }
  }
  if (jobs.length === 0) throw new Error(`Uygulanacak bir şey yok. ${report.skipped.join("; ")}`);

  // 2. One undo step: set values on the new effects, then add them; edit built-in ones in place.
  for (const job of jobs) {
    const scratch = { skipped: [], keyframes: 0, pointUnits: null };
    try {
      const built = await presetParamActions(job.target, job.comp, job.clip, frame, scratch);
      job.actions = built.actions;
      job.set = built.set;
      job.scratch = scratch;
    } catch (err) {
      job.actions = [];
      job.set = 0;
      job.scratch = scratch;
      job.buildError = String(err.message || err);
    }
  }
  const ok1 = transact(project, `Orbit: ${preset.name}`, () => {
    const all = [];
    for (const job of jobs) {
      if (job.add) all.push(...job.actions, job.chain.createAppendComponentAction(job.target));
      else all.push(...job.actions);
    }
    return all;
  });
  if (!ok1) throw new Error("Premiere işlemi reddetti");
  report.undoSteps = 1;

  // 3. Did values set before adding survive? If not, set them on the added effects (second undo step).
  const redo = [];
  for (const job of jobs) {
    if (!job.add) continue;
    const chain = await job.item.getComponentChain();
    const key = job.item;
    const matches = [];
    for (let i = 0; i < chain.getComponentCount(); i++) {
      const c = chain.getComponentAtIndex(i);
      if ((await c.getMatchName()) === job.comp.matchName) matches.push(c);
    }
    // New effects were appended in job order, so they are the last ones with this match name.
    const addedHere = jobs.filter((j) => j.add && j.item === key && j.comp.matchName === job.comp.matchName);
    const order = addedHere.indexOf(job);
    job.added = matches[matches.length - addedHere.length + order];
    let survived = !job.buildError;
    if (survived && !job.probe && job.set > 0) report.unverified = (report.unverified || 0) + 1;
    if (survived && job.probe && job.added) {
      const param = matchParam(await liveParams(job.added), job.probe);
      const now = param ? describeValue(await param.getStartValue()) : undefined;
      survived = sameValue(now, job.probe.value);
    }
    if (!survived && job.added) redo.push(job);
  }
  if (redo.length > 0) {
    for (const job of redo) {
      job.scratch = { skipped: [], keyframes: 0, pointUnits: null };
      const built = await presetParamActions(job.added, job.comp, job.clip, frame, job.scratch);
      job.actions = built.actions;
      job.set = built.set;
    }
    const ok2 = transact(project, `Orbit: ${preset.name} (values)`, () => redo.flatMap((j) => j.actions));
    report.undoSteps = 2;
    report.secondPass = { effects: redo.length, ok: ok2 };
  }

  for (const job of jobs) {
    if (job.add) report.effectsAdded++;
    else report.effectsEdited++;
    report.paramsSet += job.set || 0;
    report.keyframes += job.scratch.keyframes;
    report.pointUnits = report.pointUnits || job.scratch.pointUnits;
    for (const s of job.scratch.skipped) if (!report.skipped.includes(s)) report.skipped.push(s);
    if (job.buildError) report.skipped.push(`${job.comp.displayName}: ${job.buildError}`);
  }
  report.ms = Date.now() - t0;
  log(
    `Preset '${preset.name}': ${report.effectsAdded} added, ${report.effectsEdited} edited, ${report.paramsSet} values, ` +
      `${report.keyframes} keyframes, ${report.undoSteps} undo step(s), ${report.skipped.length} skipped`
  );
  return report;
}

const PROBES = {
  async "env.info"() {
    const info = {
      hostName: uxp.host.name,
      hostVersion: uxp.host.version,
      uiLocale: uxp.host.uiLocale,
      platform: platformName(),
      hasLockedAccess: false,
      hasPointF: typeof ppro.PointF,
    };
    try {
      const { project, sequence } = await activeContext();
      info.hasLockedAccess = typeof project.lockedAccess === "function";
      info.project = project.name;
      info.sequence = sequence.name;
      info.timebase = await sequence.getTimebase();
      const frame = await sequence.getFrameSize();
      info.frameSize = { width: frame.width, height: frame.height };
    } catch (err) {
      info.context = String(err.message || err);
    }
    return info;
  },

  async "effects.list"() {
    const matchNames = await ppro.VideoFilterFactory.getMatchNames();
    const displayNames = await ppro.VideoFilterFactory.getDisplayNames();
    // Adobe's own effects use "PR.ADBE" / "AE.ADBE" prefixes. Anything else is
    // likely third party (Red Giant, BCC, Sapphire...): worth knowing for pinning.
    const thirdParty = matchNames.filter((m) => !/^(PR|AE)\.ADBE /.test(m));
    return {
      count: matchNames.length,
      displayNameCount: displayNames.length,
      thirdPartyCount: thirdParty.length,
      thirdParty,
      effects: matchNames.map((m, i) => ({ matchName: m, displayName: displayNames[i] })),
    };
  },

  async "effects.apply"({ matchName }) {
    const { project, sequence } = await activeContext();
    const items = await selectedVideoItems(sequence);
    if (items.length === 0) throw new Error("Timeline'da en az bir video klibi seçin");
    const prepared = [];
    for (const item of items) {
      prepared.push({
        chain: await item.getComponentChain(),
        component: await ppro.VideoFilterFactory.createComponent(matchName),
      });
    }
    const ok = transact(project, `Orbit: ${matchName}`, () =>
      prepared.map((p) => p.chain.createAppendComponentAction(p.component))
    );
    return { ok, clips: items.length, matchName };
  },

  async "transitions.list"() {
    const names = await ppro.TransitionFactory.getVideoTransitionMatchNames();
    return { count: names.length, transitions: names };
  },

  async "transitions.apply"({ matchName, atStart = false }) {
    const { project, sequence } = await activeContext();
    const items = await selectedVideoItems(sequence);
    if (items.length === 0) throw new Error("Timeline'da en az bir video klibi seçin");
    const transition = await ppro.TransitionFactory.createVideoTransition(matchName);
    let options;
    try {
      options = new ppro.AddTransitionOptions();
    } catch {
      options = ppro.AddTransitionOptions();
    }
    options.setApplyToStart(!!atStart);
    const ok = transact(project, `Orbit: ${matchName}`, () =>
      items.map((i) => i.createAddVideoTransitionAction(transition, options))
    );
    return { ok, clips: items.length, matchName, atStart: !!atStart };
  },

  async "markers.addAtPlayhead"({ name = "Orbit" }) {
    const { project, sequence } = await activeContext();
    const markers = await ppro.Markers.getMarkers(sequence);
    const at = await sequence.getPlayerPosition();
    const ok = transact(project, "Orbit: marker", () => [
      markers.createAddMarkerAction(name, ppro.Marker.MARKER_TYPE_COMMENT, at, ppro.TickTime.TIME_ZERO, MARKER_TAG),
    ]);
    return { ok, seconds: at.seconds };
  },

  // Load test for the beat marker feature: many markers in one undo step.
  async "markers.addMany"({ count = 200, intervalSeconds = 0.5 }) {
    const { project, sequence } = await activeContext();
    const markers = await ppro.Markers.getMarkers(sequence);
    const start = (await sequence.getPlayerPosition()).seconds;
    const t0 = Date.now();
    const ok = transact(project, `Orbit: ${count} markers`, () => {
      const actions = [];
      for (let i = 0; i < count; i++) {
        const t = ppro.TickTime.createWithSeconds(start + i * intervalSeconds);
        actions.push(
          markers.createAddMarkerAction(`Beat ${i + 1}`, ppro.Marker.MARKER_TYPE_COMMENT, t, ppro.TickTime.TIME_ZERO, MARKER_TAG)
        );
      }
      return actions;
    });
    return { ok, count, ms: Date.now() - t0 };
  },

  async "motion.inspect"() {
    const { sequence } = await activeContext();
    const [item] = await selectedVideoItems(sequence);
    if (!item) throw new Error("Timeline'da bir video klibi seçin");
    const chain = await item.getComponentChain();
    const components = [];
    for (let i = 0; i < chain.getComponentCount(); i++) {
      const c = chain.getComponentAtIndex(i);
      components.push({ index: i, matchName: await c.getMatchName(), displayName: await c.getDisplayName() });
    }
    const { component } = await findComponent(item, "AE.ADBE Motion");
    return { components, motion: component ? await paramsOf(component) : "Motion component not found" };
  },

  // Picture-in-picture: scale to 50% and move to a corner. Logs the raw
  // Position value first so we learn whether UXP uses pixels or 0..1.
  async "pip.apply"({ corner = "tr" }) {
    const { project, sequence } = await activeContext();
    const [item] = await selectedVideoItems(sequence);
    if (!item) throw new Error("Timeline'da bir video klibi seçin");
    const { component } = await findComponent(item, "AE.ADBE Motion");
    if (!component) throw new Error("Klipte Motion bileşeni bulunamadı");

    let position = null;
    let scale = null;
    for (let i = 0; i < component.getParamCount(); i++) {
      const p = component.getParam(i);
      if (p.displayName === "Position") position = p;
      if (p.displayName === "Scale") scale = p;
    }
    // Non-English Premiere shows translated names; Motion's first two params are Position and Scale.
    if (!position && component.getParamCount() > 1) position = component.getParam(0);
    if (!scale && component.getParamCount() > 1) scale = component.getParam(1);
    if (!position || !scale) throw new Error("Position/Scale parametreleri bulunamadı (Tanılama > Motion oku)");

    const before = describeValue(await position.getStartValue());
    const frame = await sequence.getFrameSize();
    const normalized = before && typeof before.x === "number" && before.x <= 2;
    const unitW = normalized ? 1 : frame.width;
    const unitH = normalized ? 1 : frame.height;
    const targets = {
      tl: [0.27, 0.27], tr: [0.73, 0.27], bl: [0.27, 0.73], br: [0.73, 0.73], reset: [0.5, 0.5],
    };
    const [fx, fy] = targets[corner] || targets.tr;
    const scaleValue = corner === "reset" ? 100 : 50;

    const ok = transact(project, `Orbit: PiP ${corner}`, () => [
      scale.createSetValueAction(scale.createKeyframe(scaleValue), true),
      position.createSetValueAction(position.createKeyframe(makePoint(fx * unitW, fy * unitH)), true),
    ]);
    const after = describeValue(await position.getStartValue());
    return { ok, message: corner === "reset" ? "PiP sıfırlandı" : "PiP uygulandı", corner, positionUnits: normalized ? "normalized 0..1" : "pixels", before, after, scale: scaleValue };
  },

  async "export.frame"() {
    const { sequence } = await activeContext();
    const at = await sequence.getPlayerPosition();
    const frame = await sequence.getFrameSize();
    const folder = await uxp.storage.localFileSystem.getTemporaryFolder();
    const name = `orbit-frame-${Date.now()}.png`;
    const ok = await ppro.Exporter.exportSequenceFrame(sequence, at, name, folder.nativePath, frame.width, frame.height);
    return { ok, path: `${folder.nativePath}/${name}`, seconds: at.seconds };
  },

  // What the beat marker feature needs: source file and timing of the clip.
  async "selection.info"() {
    const { sequence } = await activeContext();
    const items = await selectedTrackItems(sequence);
    const out = [];
    for (const item of items) {
      const info = {
        name: await item.getName(),
        kind: item instanceof ppro.VideoClipTrackItem ? "video" : item instanceof ppro.AudioClipTrackItem ? "audio" : "other",
      };
      try {
        info.startSeconds = (await item.getStartTime()).seconds;
        info.inPointSeconds = (await item.getInPoint()).seconds;
        info.speed = await item.getSpeed();
        const projectItem = await item.getProjectItem();
        const clip = ppro.ClipProjectItem.cast(projectItem);
        info.mediaPath = await clip.getMediaFilePath();
      } catch (err) {
        info.error = String(err.message || err);
      }
      out.push(info);
    }
    return { count: out.length, items: out };
  },

  // Effect preset sent by the helper (parsed from a .prfpset file).
  async "preset.apply"({ preset }) {
    if (!preset || !Array.isArray(preset.components)) throw new Error("preset missing");
    return applyPreset(preset);
  },

  // Runs every non-destructive probe and reports pass/fail for each.
  async "probe.all"() {
    const results = {};
    for (const name of ["env.info", "effects.list", "transitions.list", "selection.info", "motion.inspect"]) {
      try {
        const r = await PROBES[name]({});
        let detail = "ok";
        if (name === "effects.list") detail = `${r.count} effects, ${r.thirdPartyCount} look third party`;
        if (name === "transitions.list") detail = `${r.count} transitions`;
        if (name === "selection.info") detail = `${r.count} selected`;
        if (name === "env.info") detail = `Premiere ${r.hostVersion}, lockedAccess=${r.hasLockedAccess}`;
        results[name] = { ok: true, detail };
      } catch (err) {
        results[name] = { ok: false, detail: String(err.message || err) };
      }
      notify("probeResult", { name, ...results[name] });
      log(`${results[name].ok ? "PASS" : "FAIL"} ${name}: ${results[name].detail}`, false);
    }
    return results;
  },
};

// ---------------------------------------------------------------- panel wiring

async function runFromButton(method) {
  const params = method === "pip.apply" ? { corner: "tr" } : {};
  try {
    const result = await PROBES[method](params);
    const text = JSON.stringify(result, null, 1);
    log(`${method}: ${text.length > 1500 ? text.slice(0, 1500) + " ..." : text}`, false);
    notify("probeResult", { name: method, ok: true, detail: text.slice(0, 300) });
  } catch (err) {
    log(`${method} FAILED: ${err.message || err}`, false);
    notify("probeResult", { name: method, ok: false, detail: String(err.message || err) });
  }
}

function wireUi() {
  const button = $("#connect");
  if (button && !button.dataset.wired) {
    button.dataset.wired = "1";
    button.addEventListener("click", () => {
      if (socket) socket.close();
      reconnectDelay = 1000;
      urlIndex = 0;
      connect();
    });
    document.querySelectorAll("button[data-probe]").forEach((b) =>
      b.addEventListener("click", () => runFromButton(b.dataset.probe))
    );
    document.querySelectorAll("button.tab").forEach((b) =>
      b.addEventListener("click", () => {
        document.querySelectorAll("button.tab").forEach((t) => t.classList.toggle("active", t === b));
        document.querySelectorAll(".tabpage").forEach((page) => page.classList.toggle("hidden", page.id !== `tab-${b.dataset.tab}`));
      })
    );
  }
}

// Panel lifecycle: tells the bridge when the panel is shown or hidden, so the
// heartbeat log answers "does the plugin keep running with the panel closed?".
uxp.entrypoints.setup({
  plugin: {
    create() {
      notify("lifecycle", { event: "plugin.create" });
    },
    destroy() {
      notify("lifecycle", { event: "plugin.destroy" });
    },
  },
  panels: {
    orbitPanel: {
      show() {
        panelVisible = true;
        wireUi();
        notify("lifecycle", { event: "panel.show" });
      },
      hide() {
        panelVisible = false;
        notify("lifecycle", { event: "panel.hide" });
      },
      destroy() {
        panelVisible = false;
        notify("lifecycle", { event: "panel.destroy" });
      },
    },
  },
});

wireUi();
connect();
