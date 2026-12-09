import { chromium, request } from 'playwright';
import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';

const origin = process.env.PROJECTSIM_URL || 'http://127.0.0.1:5271';
const api = await request.newContext({ baseURL: origin });
const presets = await (await api.get('/api/presets')).json();
const mixed = presets.find(preset => preset.name === 'Mixed food sources').config;
let browser;
const errors = [];

async function state() {
  const response = await api.get('/api/state');
  assert.equal(response.status(), 200);
  return response.json();
}
async function post(path, data) {
  const response = await api.post('/api/' + path, { data, timeout: 5000 });
  assert.equal(response.status(), 200, await response.text());
}
async function until(predicate, label) {
  for (let attempt = 0; attempt < 100; attempt++) {
    if (await predicate()) return;
    await new Promise(resolve => setTimeout(resolve, 80));
  }
  throw Error('Timed out: ' + label);
}

try {
  await post('reset', mixed);
  await post('control', { command: 'speed', speed: 1 });
  browser = await chromium.launch({ channel: 'msedge', headless: true });
  const page = await browser.newPage({ viewport: { width: 1440, height: 1100 } });
  page.on('pageerror', error => errors.push(error.message));
  const select = page.locator('#entitySelect');
  const inspector = page.locator('#inspector');
  await page.goto(origin);
  await until(async () => await page.locator('#statusBadge').innerText() === 'Paused', 'paused ecosystem');
  assert.equal(await page.locator('#experimentTitle').innerText(), 'Population Dynamics');
  for (const id of ['worldCanvas', 'populationChart', 'birthsDeathsChart', 'causesChart', 'foodChart', 'satietyChart']) {
    assert.equal(await page.locator('#' + id).isVisible(), true);
  }
  const initial = await state();
  const bush = initial.sources.find(source => source.kind === 'BerryBush');
  await select.selectOption('source:' + bush.id);
  assert.match(await inspector.innerText(), /Berry bush/);
  const animal = initial.animals.find(item => item.species === 'Species B');
  await select.selectOption('animal:' + animal.id);
  assert.match(await inspector.innerText(), /maximum lifespan/);
  assert.match(await inspector.innerText(), /Decision policy/);
  assert.match(await inspector.innerText(), /Reproduction/);

  await page.locator('#stepButton').click();
  await until(async () => (await state()).tick === 1, 'single step');
  assert.equal((await state()).stepPending, false);
  await page.locator('#speedInput').fill('40');
  await page.locator('#speedInput').dispatchEvent('change');
  await until(async () => (await state()).speed === 40, 'speed multiplier');
  await page.locator('#runButton').click();
  await until(async () => (await state()).simulatedSeconds >= 80, 'accelerated playback');
  await page.locator('#runButton').click();
  await until(async () => !(await state()).isRunning, 'pause');
  const paused = await state();
  await page.waitForTimeout(200);
  assert.equal((await state()).tick, paused.tick);
  assert.ok(paused.births > 0);
  assert.ok(paused.history.length < paused.tick);
  const newborn = paused.animals.find(item => item.id > initial.animals.at(-1).id);
  await select.selectOption('animal:' + newborn.id);
  assert.match(await inspector.innerText(), /Satiety/);
  const deceased = paused.animals.find(item => !item.isAlive);
  assert.ok(deceased);
  await select.selectOption('animal:' + deceased.id);
  assert.match(await inspector.innerText(), /Cause of death/);
  assert.match(await inspector.innerText(), /Starvation|Old age/i);
  await select.selectOption('animal:' + newborn.id);
  await mkdir('artifacts', { recursive: true });
  await page.screenshot({ path: 'artifacts/viewer-population.png', fullPage: true });
  console.log('PASS ecosystem map, five graphs, resource and animal inspection, births, step and playback');

  const form = page.locator('#configForm');
  await form.locator('[name="seed"]').fill('123');
  await form.locator('summary').filter({ hasText: /^Species A$/ }).click();
  await form.locator('[name="species.0.initialPopulation"]').fill('5');
  await form.locator('summary').filter({ hasText: /^Food sources/ }).click();
  await form.locator('[data-key="source-0"] > summary').click();
  await form.locator('[name="sources.0.consumptionDurationSeconds"]').fill('1.5');
  await page.locator('#applyButton').click();
  await until(async () => (await state()).config.seed === 123, 'configuration applied');
  const edited = await state();
  assert.equal(edited.tick, 0);
  assert.equal(edited.config.sources[0].consumptionDurationSeconds, 1.5);
  assert.equal(edited.config.species[0].initialPopulation, 5);
  console.log('PASS world, resource and species parameter edits');

  await page.locator('#experimentSelect').selectOption('AppleWorld');
  await page.locator('#presetSelect').selectOption({ label: 'Scheduled demonstration' });
  await page.locator('#applyButton').click();
  await until(async () => await page.locator('#experimentTitle').innerText() === 'Apple World', 'experiment switching');
  assert.equal((await state()).config.decisionPolicy, 'Scheduled');
  await page.locator('#runButton').click();
  await until(async () => (await state()).isWaitingForDecisions, 'scheduled boundary wait');
  const waiting = await state();
  assert.ok(Math.abs(waiting.simulatedSeconds - waiting.config.decisionLatencySeconds) < 1e-8);
  assert.ok(waiting.animals.every(item => item.decisionPending));
  await select.selectOption('animal:' + waiting.animals[0].id);
  await until(async () => /Computing/.test(await inspector.innerText()), 'decision status inspection');
  await page.locator('#runButton').click();
  await until(async () => (await state()).executionState === 'Paused', 'pause while waiting');
  await page.locator('#resetButton').click();
  await until(async () => (await state()).generation !== waiting.generation, 'reset during decision work');
  assert.ok((await state()).animals.every(item => !item.decisionPending));
  console.log('PASS Apple World, scheduled waiting, pause and reset');
  assert.deepEqual(errors, []);
} finally {
  await browser?.close();
  try {
    await post('control', { command: 'speed', speed: 1 });
    await post('reset', mixed);
  } finally {
    await api.dispose();
  }
}
