import { WorldMap, speciesSprite, worldTimeLabel } from '/world-map.js';

const element = id => document.getElementById(id);
const map = new WorldMap(element('worldCanvas'), { aquarium: true });
map.setThoughts(true);
const populations = new Map();
const foods = new Map();
let timer = null;
let pending = null;
let failures = 0;
let hasSnapshot = false;

function age(seconds) {
  const total = Math.max(0, Math.floor(seconds));
  const days = Math.floor(total / 86400);
  const hours = String(Math.floor(total / 3600) % 24).padStart(2, '0');
  const minutes = String(Math.floor(total / 60) % 60).padStart(2, '0');
  const remaining = String(total % 60).padStart(2, '0');
  return `${days ? `${days}d ` : ''}${hours}:${minutes}:${remaining}`;
}

function setText(target, text) {
  if (target.textContent !== text) target.textContent = text;
}

function countItems(container, items, cache) {
  const active = new Set();
  for (const item of items) {
    active.add(item.name);
    let row = cache.get(item.name);
    if (!row) {
      const wrapper = document.createElement('span');
      wrapper.className = 'count';
      const image = document.createElement('img');
      image.src = item.image;
      image.alt = '';
      const label = document.createElement('span');
      label.textContent = item.name;
      const value = document.createElement('strong');
      wrapper.append(image, label, value);
      container.append(wrapper);
      row = { wrapper, value };
      cache.set(item.name, row);
    }
    setText(row.value, String(item.count));
  }
  for (const [name, row] of cache) {
    if (active.has(name)) continue;
    row.wrapper.remove();
    cache.delete(name);
  }
}

function render(snapshot) {
  setText(element('worldName'), snapshot.name);
  document.title = `${snapshot.name} · Aquarium`;
  setText(element('worldAge'), age(snapshot.simulatedSeconds));
  setText(element('worldTime'), worldTimeLabel(snapshot.worldTime));
  element('worldAge').dateTime = `PT${Math.max(0, snapshot.simulatedSeconds)}S`;
  element('playback').dataset.state = snapshot.isRunning ? 'running' : 'paused';
  setText(element('runningStatus'), snapshot.isRunning ? 'Running' : 'Paused');
  setText(element('playbackSpeed'), `${snapshot.speed}×`);
  countItems(element('populationCounts'), snapshot.species.map((species, index) => ({
    name: species.name,
    count: species.living,
    image: `/sprites/${speciesSprite(species.name, index)}.svg`
  })), populations);
  countItems(element('foodCounts'), snapshot.food.map(food => ({
    name: food.foodType === 'Apple' ? 'Apples' : food.foodType === 'Berry' ? 'Berries' : food.foodType === 'RootVegetable' ? 'Root vegetables' : food.foodType,
    count: food.available,
    image: `/sprites/${food.foodType === 'RootVegetable' ? 'farm-mature' : food.foodType === 'Meat' ? 'carcass' : food.foodType === 'Berry' ? 'berry' : 'apple'}.svg`
  })), foods);
  const ecology = [];
  if (snapshot.burrows?.length) {
    const hidden = snapshot.burrows.reduce((total, burrow) => total + (burrow.occupantIds?.length ?? 0), 0);
    ecology.push(`${hidden} in burrows`);
  }
  const exhausted = snapshot.animals.filter(animal => animal.exhausted).length;
  if (exhausted > 0) ecology.push(`${exhausted} exhausted`);
  const wells = snapshot.waterSources?.filter(source => source.settlementId != null).length ?? 0;
  if (wells > 0) ecology.push(`${wells} ${wells === 1 ? 'well' : 'wells'}`);
  if (snapshot.agriculture && snapshot.agricultureTotals) {
    ecology.push(`${snapshot.agriculture.plots.length} plots · ${snapshot.agricultureTotals.foodHarvested} root vegetables harvested since records began`);
  }
  const summary = element('ecologySummary');
  setText(summary, ecology.join(' · '));
  summary.hidden = ecology.length === 0;
  map.update(snapshot);
  hasSnapshot = true;
  element('connectionMessage').hidden = true;
  document.body.dataset.ready = 'true';
}

function schedule(delay) {
  clearTimeout(timer);
  if (!document.hidden) timer = setTimeout(poll, delay);
}

async function poll() {
  if (document.hidden || pending) return;
  const controller = new AbortController();
  pending = controller;
  const timeout = setTimeout(() => controller.abort(), 5000);
  try {
    const response = await fetch('/api/aquarium', { cache: 'no-store', signal: controller.signal });
    if (!response.ok) throw new Error(`World unavailable (${response.status})`);
    const snapshot = await response.json();
    if (document.hidden || pending !== controller) return;
    render(snapshot);
    failures = 0;
  } catch (error) {
    if (document.hidden || pending !== controller) return;
    failures++;
    map.disconnect();
    element('playback').dataset.state = 'disconnected';
    setText(element('runningStatus'), 'Reconnecting…');
    setText(element('playbackSpeed'), '');
    setText(element('connectionMessage'), hasSnapshot
      ? 'Connection interrupted · showing the last received state · retrying automatically'
      : 'Waiting for the world · retrying automatically');
    element('connectionMessage').hidden = false;
  } finally {
    clearTimeout(timeout);
    if (pending === controller) {
      pending = null;
      schedule(failures ? Math.min(10000, 500 * 2 ** Math.min(failures - 1, 5)) : 300);
    }
  }
}

const thoughtsButton = element('thoughtsButton');
thoughtsButton.addEventListener('click', () => {
  const enabled = thoughtsButton.getAttribute('aria-pressed') !== 'true';
  thoughtsButton.setAttribute('aria-pressed', String(enabled));
  map.setThoughts(enabled);
});

const fullscreenButton = element('fullscreenButton');
fullscreenButton.disabled = !document.fullscreenEnabled;
fullscreenButton.addEventListener('click', async () => {
  element('presentationError').hidden = true;
  try {
    if (document.fullscreenElement) await document.exitFullscreen();
    else await document.documentElement.requestFullscreen();
  } catch {
    setText(element('presentationError'), 'Fullscreen could not open. Use the browser fullscreen control.');
    element('presentationError').hidden = false;
  }
});
document.addEventListener('fullscreenchange', () => {
  const active = Boolean(document.fullscreenElement);
  fullscreenButton.setAttribute('aria-pressed', String(active));
  setText(fullscreenButton, active ? 'Exit fullscreen' : 'Fullscreen');
});

document.addEventListener('visibilitychange', () => {
  clearTimeout(timer);
  map.disconnect();
  if (document.hidden) {
    pending?.abort();
    pending = null;
  } else {
    schedule(0);
  }
});
window.addEventListener('pagehide', () => {
  clearTimeout(timer);
  pending?.abort();
  pending = null;
  map.disconnect();
});
window.addEventListener('pageshow', event => {
  if (event.persisted) schedule(0);
});
schedule(0);

