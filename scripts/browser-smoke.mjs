import { chromium, request } from 'playwright';
import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';

const origin = process.env.PROJECTSIM_URL || 'http://127.0.0.1:5271';
const api = await request.newContext({ baseURL: origin });
const presets = await (await api.get('/api/presets')).json();
const abundant = presets.find(p => p.name === 'Abundant').config;
async function state() { return (await api.get('/api/state')).json(); }
async function until(predicate, label) {
  for (let i = 0; i < 80; i++) {
    if (await predicate()) return;
    await new Promise(resolve => setTimeout(resolve, 100));
  }
  throw new Error(`Timed out: ${label}`);
}
let browser;
const pageErrors = [];
try {
  assert.equal((await api.post('/api/reset', { data: abundant })).status(), 200);
  browser = await chromium.launch({ channel: 'msedge', headless: true });
  const page = await browser.newPage({ viewport: { width: 1440, height: 1100 } });
  page.on('pageerror', error => pageErrors.push(error.message));
  await page.goto(origin);
  await page.locator('#tickValue').waitFor();
  await until(async () => (await page.locator('#tickValue').innerText()).trim() === '0', 'initial tick');
  for (const id of ['worldCanvas', 'populationChart', 'applesChart', 'satietyChart']) {
    assert.equal(await page.locator(`#${id}`).isVisible(), true, `${id} visible`);
    assert.equal(await page.locator(`#${id}`).evaluate(c => c.width > 0 && c.height > 0), true, `${id} dimensions`);
  }
  assert.equal((await state()).livingAnimals, 3);
  console.log('PASS rendered world, counters and historical chart canvases');

  const options = page.locator('#entitySelect option');
  const animalOption = await options.last().getAttribute('value');
  await page.locator('#entitySelect').selectOption(animalOption);
  await until(async () => /satiety/i.test(await page.locator('#inspector').innerText()), 'animal inspection');
  console.log('PASS entity selection and state inspection');

  await page.locator('#stepButton').click();
  await until(async () => (await state()).tick === 1, 'single step');
  assert.equal((await state()).isRunning, false);
  await page.locator('#speedInput').fill('20');
  await page.locator('#speedInput').dispatchEvent('change');
  await until(async () => (await state()).speed === 20, 'speed change');
  await page.locator('#runButton').click();
  await until(async () => (await state()).tick >= 8, 'start');
  await page.locator('#runButton').click();
  await until(async () => !(await state()).isRunning, 'pause');
  const pausedTick = (await state()).tick;
  await page.waitForTimeout(300);
  assert.equal((await state()).tick, pausedTick, 'pause freezes tick');
  assert.ok((await state()).history.length > 1, 'history recorded');
  await until(async () => Number((await page.locator('#tickValue').innerText()).trim()) === pausedTick, 'rendered tick catches up');
  await mkdir('artifacts', { recursive: true });
  await page.screenshot({ path: 'artifacts/viewer-desktop.png', fullPage: true });
  console.log('PASS start, pause, single step, speed and recorded history');

  await page.locator('#resetButton').click();
  await until(async () => (await state()).tick === 0, 'reset');
  assert.equal((await state()).isRunning, false);
  const before = (await state()).animals;
  await page.locator('#configForm [name="seed"]').fill('123');
  await page.locator('#applyButton').click();
  await until(async () => (await state()).config.seed === 123, 'edited seed applies');
  const after = await state();
  assert.equal(after.tick, 0);
  assert.notDeepEqual(after.animals, before, 'seed changes placement');
  await page.locator('#presetSelect').selectOption({ label: 'Starvation' });
  await page.locator('#applyButton').click();
  await until(async () => (await state()).config.treeCount === 1, 'preset applies');
  console.log('PASS parameter editing, seed and preset reset');
  for (let i=0; i<70; i++) await api.post('/api/control', { data: { command: 'step' } });
  await until(async () => (await page.locator('#deadValue').innerText()).trim() === '3', 'starvation rendering');
  assert.equal((await page.locator('#livingValue').innerText()).trim(), '0');
  console.log('PASS starvation, death counters and population history rendering');

  await page.setViewportSize({ width: 900, height: 1000 });
  await page.waitForTimeout(350);
  assert.equal(await page.locator('#worldCanvas').isVisible(), true);
  await page.screenshot({ path: 'artifacts/viewer-narrow.png', fullPage: true });
  assert.deepEqual(pageErrors, [], 'no uncaught browser errors');
  console.log('PASS narrow viewport and no browser exceptions');
} finally {
  await api.post('/api/control', { data: { command: 'speed', speed: 5 } });
  await api.post('/api/reset', { data: abundant });
  await browser?.close();
  await api.dispose();
}
