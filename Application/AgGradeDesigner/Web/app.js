"use strict";

// ---- Messages to AgGrade Designer ------------------------------------------------------------------

const pending = new Map();
let nextId = 1;

/** Sends a request to LidarPageBridge.cs and resolves with its result. */
function ask(action, data = {}) {
  return new Promise((resolve, reject) => {
    const id = nextId++;
    pending.set(id, { resolve, reject });
    window.chrome.webview.postMessage({ id, action, data });
  });
}

window.chrome.webview.addEventListener("message", event => {
  const { id, ok, result, error } = event.data;
  const request = pending.get(id);
  pending.delete(id);
  if (ok) request.resolve(result); else request.reject(new Error(error));
});

// ---- Map -----------------------------------------------------------------------------------------

const $ = id => document.getElementById(id);
const SEARCH_ZOOM = 14;
const IMAGERY_ZOOM = 13;     // Farther out, a topo map with roads and town names is easier to search.
const DETAIL_ZOOM = 16;      // USGS cached tiles stop here, so a sharper picture is added when available.
const DETAIL_DELAY_MS = 500;

const map = L.map("map", { doubleClickZoom: false, maxZoom: 20, zoomControl: false });
L.control.zoom({ position: "topright" }).addTo(map);
L.control.scale({ position: "bottomright" }).addTo(map);
map.attributionControl.setPrefix(false);

const CREDITS = 'Imagery and elevation: <a href="https://www.usgs.gov/" target="_blank">USGS</a>, USDA. Search: © <a href="https://www.openstreetmap.org/copyright" target="_blank">OpenStreetMap</a>';
const usgsTiles = (name, options) =>
  L.tileLayer(`https://basemap.nationalmap.gov/arcgis/rest/services/${name}/MapServer/tile/{z}/{y}/{x}`, { attribution: CREDITS, ...options }).addTo(map);
usgsTiles("USGSTopo", { maxZoom: IMAGERY_ZOOM - 1 });
usgsTiles("USGSImageryOnly", { minZoom: IMAGERY_ZOOM, maxNativeZoom: DETAIL_ZOOM, maxZoom: 20 });

// Close in, one NAIP picture (about 2 ft pixels) is laid over the tiles to show field edges clearly.
// That server draws each picture on demand and is sometimes overloaded, so it gets a single request
// per view, and the tiles underneath simply stay visible when it does not answer.
map.createPane("detail").style.zIndex = 250;
let detailLayer = null;
let detailTimer = 0;
let detailRequest = null;

function refreshDetail() {
  clearTimeout(detailTimer);
  detailRequest = null;
  if (map.getZoom() < DETAIL_ZOOM) {
    if (detailLayer) { detailLayer.remove(); detailLayer = null; }
    return;
  }
  detailTimer = setTimeout(() => {
    const bounds = map.getBounds(), size = map.getSize();
    const southWest = L.CRS.EPSG3857.project(bounds.getSouthWest()), northEast = L.CRS.EPSG3857.project(bounds.getNorthEast());
    const picture = new Image();
    detailRequest = picture;
    picture.onload = () => {
      if (detailRequest !== picture) return;     // The map has moved on.
      const previous = detailLayer;
      detailLayer = L.imageOverlay(picture.src, bounds, { pane: "detail" }).addTo(map);
      if (previous) previous.remove();
    };
    picture.src = "https://imagery.nationalmap.gov/arcgis/rest/services/USGSNAIPPlus/ImageServer/exportImage" +
      `?bbox=${southWest.x},${southWest.y},${northEast.x},${northEast.y}&bboxSR=3857&imageSR=3857` +
      `&size=${size.x},${size.y}&format=jpg&f=image`;
  }, DETAIL_DELAY_MS);
}

map.on("moveend", refreshDetail);
map.on("moveend", () => {
  const center = map.getCenter();
  ask("saveView", { latitude: center.lat, longitude: center.lng, zoom: map.getZoom() }).catch(() => {});
});

// ---- Outline drawing -----------------------------------------------------------------------------

const CLOSE_DISTANCE_PX = 12;
const SQUARE_METERS_PER_ACRE = 4046.8564224;
const METERS_PER_FOOT = 0.3048;

let corners = [];            // L.LatLng, in order
let drawing = false;
let undoStack = [];            // Earlier versions of corners, for Undo
let outlineProblem = null;

const outlineLayer = L.polygon([], { color: "#ffd23f", weight: 3, fill: false, interactive: false }).addTo(map);
const rubberLine = L.polyline([], { color: "#ffd23f", weight: 2, dashArray: "6 6", interactive: false }).addTo(map);
const handles = L.layerGroup().addTo(map);
let reliefLayer = null;
map.createPane("relief").style.zIndex = 300;     // Always beneath the outline.

function rememberCorners() {
  undoStack.push(corners.slice());
}

/** Flat x, y in metres. Good enough for the live acreage; the program recalculates it precisely. */
function toMeters(point) {
  const radians = Math.PI / 180;
  const latitude = corners[0].lat * radians;
  return {
    x: (point.lng - corners[0].lng) * (111412.84 * Math.cos(latitude) - 93.5 * Math.cos(3 * latitude)),
    y: (point.lat - corners[0].lat) * (111132.92 - 559.82 * Math.cos(2 * latitude))
  };
}

function measureOutline() {
  const flat = corners.map(toMeters);
  let twiceArea = 0, perimeter = 0;
  flat.forEach((a, i) => {
    const b = flat[(i + 1) % flat.length];
    twiceArea += a.x * b.y - b.x * a.y;
    perimeter += Math.hypot(b.x - a.x, b.y - a.y);
  });
  return { area: Math.abs(twiceArea) / 2, perimeter };
}

function outlineCrossesItself() {
  const flat = corners.map(toMeters), n = flat.length;
  const side = (a, b, p) => (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x) > 0;
  for (let i = 0; i < n; i++) {
    for (let j = i + 2; j < n; j++) {
      if (i === 0 && j === n - 1) continue;
      const a = flat[i], b = flat[i + 1], c = flat[j], d = flat[(j + 1) % n];
      if (side(a, b, c) !== side(a, b, d) && side(c, d, a) !== side(c, d, b)) return true;
    }
  }
  return false;
}

/** Relief belongs to one exact outline, so any edit removes it. */
function discardResults() {
  if (reliefLayer) { reliefLayer.remove(); reliefLayer = null; }
  $("results").hidden = true;
  updateMapOptions();
}

/** Offers the check box once there is something for it to show. */
function updateMapOptions() {
  $("showReliefLabel").hidden = !reliefLayer;
}

function outlineChanged() {
  discardResults();
  drawOutline();
  drawHandles();
  updatePanel();
}

function drawOutline() {
  outlineProblem = !drawing && corners.length >= 3 && outlineCrossesItself()
    ? "The outline crosses itself. Drag the corners so the lines do not cross." : null;
  outlineLayer.setLatLngs(drawing ? [] : corners);
  outlineLayer.setStyle({ color: outlineProblem ? "#ff4d3d" : "#ffd23f" });
  rubberLine.setLatLngs(drawing ? corners : []);
}

function handle(latlng, className, size, title) {
  return L.marker(latlng, {
    draggable: !drawing, title, keyboard: false,
    icon: L.divIcon({ className, iconSize: [size, size] })
  });
}

function drawHandles() {
  handles.clearLayers();
  corners.forEach((corner, i) => {
    const isFirst = drawing && i === 0;
    const marker = handle(corner, isFirst ? "corner first" : "corner", isFirst ? 16 : 13,
      drawing ? (isFirst ? "Click to finish" : "") : "Drag to move, right-click to remove").addTo(handles);
    if (drawing) {
      marker.on("click", () => { if (isFirst) finishDrawing(); });
      return;
    }
    marker.on("dragstart", rememberCorners);
    marker.on("drag", e => { corners[i] = e.latlng; drawOutline(); });
    marker.on("dragend", outlineChanged);
    marker.on("contextmenu", () => {
      if (corners.length <= 3) return;
      rememberCorners();
      corners.splice(i, 1);
      outlineChanged();
    });
  });
  if (drawing || corners.length < 3) return;

  // A faint handle halfway along each edge adds a corner when dragged.
  corners.forEach((corner, i) => {
    const next = corners[(i + 1) % corners.length];
    const middle = handle(L.latLng((corner.lat + next.lat) / 2, (corner.lng + next.lng) / 2), "middle", 10, "Drag to add a corner").addTo(handles);
    middle.on("dragstart", e => { rememberCorners(); corners.splice(i + 1, 0, e.target.getLatLng()); });
    middle.on("drag", e => { corners[i + 1] = e.latlng; drawOutline(); });
    middle.on("dragend", outlineChanged);
  });
}

function startDrawing() {
  corners = [];
  undoStack = [];
  drawing = true;
  map.getContainer().classList.add("drawing");
  outlineChanged();
}

function finishDrawing() {
  if (corners.length < 3) return;
  drawing = false;
  map.getContainer().classList.remove("drawing");
  outlineChanged();
}

function clearOutline() {
  corners = [];
  undoStack = [];
  drawing = false;
  map.getContainer().classList.remove("drawing");
  outlineChanged();
}

function undo() {
  if (busy || !undoStack.length) return;
  corners = undoStack.pop();
  outlineChanged();
}

map.on("click", e => {
  if (!drawing || busy) return;
  const at = map.latLngToContainerPoint(e.latlng);
  const distanceTo = corner => at.distanceTo(map.latLngToContainerPoint(corner));
  if (corners.length >= 3 && distanceTo(corners[0]) < CLOSE_DISTANCE_PX) { finishDrawing(); return; }
  // The second click of a double-click lands on the corner just placed.
  if (corners.length && distanceTo(corners[corners.length - 1]) < 4) return;
  rememberCorners();
  corners.push(e.latlng);
  outlineChanged();
});
map.on("dblclick", () => { if (drawing && !busy) finishDrawing(); });
map.on("mousemove", e => { if (drawing && corners.length) rubberLine.setLatLngs([...corners, e.latlng]); });

document.addEventListener("keydown", e => {
  if (e.target.matches("input")) return;
  if (e.ctrlKey && e.key.toLowerCase() === "z") { e.preventDefault(); undo(); }
  else if (drawing && e.key === "Backspace") { e.preventDefault(); undo(); }
  else if (drawing && e.key === "Enter" && !e.target.matches("button")) finishDrawing();
  else if (drawing && e.key === "Escape") clearOutline();
});

// ---- Panel ---------------------------------------------------------------------------------------

const SETTING_IDS = ["passSpacingFt", "pointSpacingFt", "boundarySpacingFt", "passDirectionDegrees", "elevationNoiseFt", "wanderFt", "seed"];
let busy = false;
let defaults = null;

const number = (value, digits = 0) => value.toLocaleString("en-US", { minimumFractionDigits: digits, maximumFractionDigits: digits });
const compass = degrees => ["north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest"][Math.round(degrees / 45) % 8];

function readSettings() {
  const settings = {};
  for (const id of SETTING_IDS) settings[id] = $(id).value === "" ? null : Number($(id).value);
  return settings;
}

function writeSettings(settings) {
  for (const id of SETTING_IDS) $(id).value = settings[id] ?? "";
  updatePanel();
}

function settingsAreValid() {
  return SETTING_IDS.every(id => $(id).checkValidity() && (id === "passDirectionDegrees" || $(id).value !== ""));
}

function updatePanel() {
  const finished = !drawing && corners.length >= 3;
  const usable = finished && !outlineProblem && !busy;

  $("drawHelp").textContent = drawing
    ? "Click each corner of the field, using as many as you need. Double-click or click the first corner to finish."
    : finished
      ? "Drag corners to adjust. Drag a small white dot to add a corner. Right-click a corner to remove it."
      : "Zoom in on a field, then click Draw outline. Any shape works.";
  $("drawButton").textContent = drawing ? "Finish outline" : finished ? "Redraw" : "Draw outline";
  $("drawButton").disabled = busy || (drawing && corners.length < 3);
  $("undoButton").disabled = busy || !undoStack.length;
  $("clearButton").disabled = busy || (!corners.length && !drawing);
  $("openButton").disabled = busy;
  $("checkButton").disabled = !usable;
  $("generateButton").disabled = !usable || !settingsAreValid();
  $("outlineError").hidden = !outlineProblem;
  $("outlineError").textContent = outlineProblem ?? "";

  const measured = corners.length >= 3 ? measureOutline() : null;
  $("acreage").hidden = !measured || !!outlineProblem;
  $("estimate").textContent = "";
  if (measured) {
    const acres = measured.area / SQUARE_METERS_PER_ACRE;
    $("acreage").textContent = `${number(acres, acres < 100 ? 1 : 0)} acres`;
    if (usable && settingsAreValid()) {
      const s = readSettings();
      const count = measured.area / METERS_PER_FOOT ** 2 / (s.passSpacingFt * s.pointSpacingFt) + measured.perimeter / METERS_PER_FOOT / s.boundarySpacingFt;
      $("estimate").textContent = `About ${number(Number(count.toPrecision(2)))} points.`;
    }
  }
  if (!settingsAreValid()) $("estimate").textContent = "One of the survey settings is out of range.";
}

function showMessage(text) {
  $("messageText").textContent = text;
  $("message").hidden = false;
}

/** Runs one slow action at a time, showing progress and reporting any failure. */
async function run(label, work) {
  if (busy) return;
  busy = true;
  $("message").hidden = true;
  $("busy").textContent = label;
  $("busy").hidden = false;
  handles.clearLayers();     // The outline must not change while its elevations are on the way.
  updatePanel();
  try {
    await work();
  } catch (failure) {
    showMessage(failure.message);
  } finally {
    busy = false;
    $("busy").hidden = true;
    drawHandles();
    updatePanel();
  }
}

const outlineData = () => corners.map(corner => ({ latitude: corner.lat, longitude: corner.lng }));

async function check() {
  const result = await ask("check", { outline: outlineData() });
  const a = result.analysis;
  if (reliefLayer) reliefLayer.remove();
  reliefLayer = L.imageOverlay(result.picture, [
    [result.southEast.latitude, result.northWest.longitude],
    [result.northWest.latitude, result.southEast.longitude]
  ], { pane: "relief", opacity: 0.75, interactive: false });
  if ($("showRelief").checked) reliefLayer.addTo(map);

  $("lowLabel").textContent = `Low ${number(a.lowFt, 1)} ft`;
  $("highLabel").textContent = `High ${number(a.highFt, 1)} ft`;
  $("relief").textContent = `${number(a.reliefFt, 1)} ft`;
  $("slope").textContent = `${number(a.slopePercent, 2)}% to the ${compass(a.fallDirectionDegrees)}`;
  $("cut").textContent = `${number(a.cutPerAcreCy)} CY/acre`;
  const source = result.sources[0];
  $("source").textContent = source
    ? `${number(source.resolutionM, source.resolutionM < 10 && source.resolutionM % 1 ? 1 : 0)} m${source.collectedYear ? `, ${source.collectedYear}` : ""}`
    : "Unknown";
  $("source").title = result.sources.map(s => s.name).join(", ");

  const notes = [];
  if (result.isCoarse) notes.push("USGS has no 1 m lidar for all of this field, so its shape is only approximate.");
  if (a.looksLeveled) notes.push("This field is already close to a plane, so there will be little dirt to move.");
  $("fieldNote").textContent = notes.join(" ");
  $("fieldNote").hidden = !notes.length;
  $("results").hidden = false;
  updateMapOptions();
}

/** Designer closes this window and loads the survey when it is ready. */
async function generate() {
  await ask("generate", { name: $("fieldName").value.trim(), outline: outlineData(), settings: readSettings() });
}

async function openField() {
  const field = await ask("openField");
  if (!field) return;
  undoStack = [];
  drawing = false;
  map.getContainer().classList.remove("drawing");
  corners = field.outline.map(p => L.latLng(p.latitude, p.longitude));
  $("fieldName").value = field.name;
  writeSettings(field.settings);
  outlineChanged();
  map.fitBounds(L.latLngBounds(corners).pad(0.15));
}

$("searchForm").addEventListener("submit", e => {
  e.preventDefault();
  const text = $("searchText").value.trim();
  if (!text) return;
  run("Searching…", async () => {
    const place = await ask("search", { text });
    if (place) map.setView([place.latitude, place.longitude], SEARCH_ZOOM);
    else showMessage("No place matched. Try a nearby town, or type a latitude and longitude.");
  });
});
$("drawButton").addEventListener("click", () => drawing ? finishDrawing() : startDrawing());
$("undoButton").addEventListener("click", undo);
$("clearButton").addEventListener("click", clearOutline);
$("openButton").addEventListener("click", () => run("Opening…", openField));
$("checkButton").addEventListener("click", () => run("Getting elevations from USGS…", check));
$("generateButton").addEventListener("click", () => run("Generating the survey…", generate));
$("resetButton").addEventListener("click", () => writeSettings(defaults));
$("messageClose").addEventListener("click", () => { $("message").hidden = true; });
$("showRelief").addEventListener("change", e => {
  if (reliefLayer) { if (e.target.checked) reliefLayer.addTo(map); else reliefLayer.remove(); }
});
for (const id of SETTING_IDS) $(id).addEventListener("input", updatePanel);

ask("start").then(start => {
  defaults = start.survey;
  map.setView([start.latitude, start.longitude], start.zoom);
  writeSettings(defaults);
}).catch(failure => showMessage(failure.message));
