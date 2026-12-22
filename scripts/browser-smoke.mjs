import { chromium, request } from 'playwright';
import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';

const origin = process.env.PROJECTSIM_URL || 'http://127.0.0.1:5271';
const api = await request.newContext({ baseURL: origin });
let browser;
let mixed;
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

async function testLab(page) {
  const presets = await (await api.get('/api/presets')).json();
  mixed = presets.find(preset => preset.name === 'Mixed food sources').config;
  await post('reset', mixed);
  await post('control', { command: 'speed', speed: 1 });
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
  assert.match(await inspector.innerText(), /Behavior time remaining/);
  assert.match(await inspector.innerText(), /Social neighbors/);
  assert.match(await inspector.innerText(), /Social center/);
  assert.match(await inspector.innerText(), /Plant food detection/);
  assert.match(await inspector.innerText(), /Detected entities/);
  assert.match(await page.locator('#animalStatus').innerText(), /Behavior.*Activity/s);
  await inspector.getByRole('button', { name: 'Open individual history', exact: true }).click();
  await until(async () => /Full lifetime measurements/.test(await page.locator('#individualBiography').innerText()), 'living biography');
  assert.match(await page.locator('#individualBiography').innerText(), /Distance traveled/);
  assert.match(await page.locator('#individualBiography').innerText(), /Intention durations/);
  assert.match(await page.locator('#individualBiography').innerText(), /Activity durations/);

  await page.locator('#stepButton').click();
  await until(async () => (await state()).tick === 1, 'single step');
  const stepped = await state();
  assert.equal(stepped.stepPending, false);
  const mover = stepped.animals.find(item => item.currentActivity?.status === 'Running' && item.currentActivity.movementMode === 'Forage');
  assert.ok(mover);
  assert.equal(mover.currentActivity.effectiveMovementSpeed, mover.speed);
  await select.selectOption('animal:' + mover.id);
  await until(async () => /Movement mode\s+Forage/.test(await inspector.innerText()), 'moving animal inspection');
  assert.match(await inspector.innerText(), /Effective movement speed/);
  await page.locator('#speedInput').fill('40');
  await page.locator('#speedInput').dispatchEvent('change');
  await until(async () => (await state()).speed === 40, 'speed multiplier');
  await page.locator('#runButton').click();
  await until(async () => {
    const running = await state();
    return running.simulatedSeconds >= 80 && running.births > 0 && running.deadAnimals > 0;
  }, 'accelerated playback with births and deaths');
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
  assert.ok(paused.animals.every(item => item.isAlive));
  const carcass = paused.sources.find(item => item.kind === 'Carcass' && item.animalId);
  assert.ok(carcass, 'a death leaves a carcass with the original identity');
  await page.locator('#individualSearch').fill(String(carcass.animalId));
  await page.locator('#individualSearchForm button').click();
  await until(async () => await page.locator('#individualSearchResults li').count() > 0, 'historical individual search');
  await page.locator('#individualSearchResults li button').first().click();
  await until(async () => /Death record/.test(await page.locator('#individualBiography').innerText()), 'death biography');
  assert.match(await page.locator('#individualBiography').innerText(), /Deceased/);
  assert.match(await page.locator('#individualBiography').innerText(), /Final satiety/);
  assert.match(await page.locator('#individualBiography').innerText(), /Recent diagnostic history/);
  assert.equal(await select.locator(`option[value="animal:${carcass.animalId}"]`).count(), 0);
  assert.ok((await (await api.get('/api/aquarium')).json()).animals.every(item => item.id !== carcass.animalId));
  await select.selectOption('animal:' + newborn.id);
  await mkdir('artifacts', { recursive: true });
  await page.screenshot({ path: 'artifacts/viewer-population.png', fullPage: true });
  console.log('PASS ecosystem map, five graphs, resource and animal inspection, births, step and playback');

  const form = page.locator('#configForm');
  await form.locator('[name="seed"]').fill('123');
  await form.locator('summary').filter({ hasText: /^Species A$/ }).click();
  await form.locator('[name="species.0.initialPopulation"]').fill('5');
  await form.locator('[data-key="behavior-0"] > summary').click();
  await form.locator('[name="species.0.behavior.restWeight"]').fill('50');
  await form.locator('[name="species.0.behavior.maxSocialNeighbors"]').fill('3');
  await form.locator('[data-key="movement-0"] > summary').click();
  await form.locator('[name="species.0.movementModes.wander.speedMultiplier"]').fill('0.72');
  await form.locator('[name="species.0.movementModes.wander.energyCostPerMeterMultiplier"]').fill('0.95');
  await form.locator('summary').filter({ hasText: /^Food sources/ }).click();
  await form.locator('[data-key="source-0"] > summary').click();
  await form.locator('[name="sources.0.consumptionDurationSeconds"]').fill('1.5');
  await page.locator('#applyButton').click();
  await until(async () => (await state()).config.seed === 123, 'configuration applied');
  const edited = await state();
  assert.equal(edited.tick, 0);
  assert.equal(edited.config.sources[0].consumptionDurationSeconds, 1.5);
  assert.equal(edited.config.species[0].initialPopulation, 5);
  assert.equal(edited.config.species[0].behavior.restWeight, 50);
  assert.equal(edited.config.species[0].behavior.maxSocialNeighbors, 3);
  assert.equal(edited.config.species[0].movementModes.wander.speedMultiplier, 0.72);
  assert.equal(edited.config.species[0].movementModes.wander.energyCostPerMeterMultiplier, 0.95);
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
}

async function history(path, params) {
  const response = await api.get(path, { params });
  assert.equal(response.status(), 200, await response.text());
  return response.json();
}

async function testWorldHistory(page, world) {
  assert.equal(await page.locator('#worldTimelineId').innerText(), world.historyTimelineId);
  assert.match(await page.locator('#recentEventsTitle').innerText(), /diagnostics/i);
  assert.ok(await page.locator('#worldEventList .world-event-title').count() > 0);
  assert.match(await page.locator('#worldHistoryNote').innerText(), /simulated seconds/);

  const eventsPath = await page.locator('#worldEventHistoryLink').getAttribute('href');
  const events = await history(eventsPath, { limit: 1 });
  assert.equal(events.timelineId, world.historyTimelineId);
  assert.equal(events.records.length, 1);
  const event = events.records[0];
  assert.equal(event.category.toLowerCase(), 'event');
  assert.equal(event.worldId, world.id);
  const cursor = events.nextCursor;
  assert.equal(cursor.timelineId, event.timelineId);
  assert.equal(cursor.sequence, event.sequence);
  const next = await history(eventsPath, { after: `${cursor.timelineId}:${cursor.sequence}`, limit: 1 });
  assert.equal(next.timelineId, events.timelineId);
  assert.equal(next.records.length, 1);
  assert.ok(next.records[0].sequence > event.sequence);
  assert.equal(next.records[0].worldId, world.id);

  const metricsPath = await page.locator('#worldMetricHistoryLink').getAttribute('href');
  const metrics = await history(metricsPath, { limit: 1 });
  assert.equal(metrics.timelineId, events.timelineId);
  assert.equal(metrics.records.length, 1);
  assert.equal(metrics.records[0].category.toLowerCase(), 'metric');
  assert.equal(metrics.records[0].worldId, world.id);
  assert.ok(metrics.records[0].payload);
}

async function testChronicle(page, initial) {
  await page.locator('#chronicleLink').click();
  await page.waitForURL('**/chronicle/');
  await until(async () => (await page.locator('#schedules').textContent()).includes('Monthly'), 'Chronicle schedule');
  const response = await api.get('/api/chronicle');
  assert.equal(response.status(), 200);
  const overview = await response.json();
  assert.equal(overview.worldId, initial.world.id);
  assert.equal(overview.timelineId, initial.world.historyTimelineId);
  assert.deepEqual(overview.levels.map(level => level.intervalSimulatedSeconds / overview.dayLengthSeconds), [0.25, 1, 7, 30]);
  assert.ok(overview.persistedSimulatedSeconds <= (await state()).simulatedSeconds);
  if (overview.levels.some(level => level.latestMissing.some(period => period.state === 'dependency_blocked'))) {
    await page.getByText('Schedule and missing periods', { exact: true }).click();
    const blocked = page.locator('.missing-periods > li').filter({ hasText: 'dependency blocked' }).first();
    await until(async () => await blocked.isVisible(), 'Chronicle dependency-blocked period');
    assert.match(await blocked.innerText(), /Blocking source reports/);
    assert.equal(await blocked.locator(':scope > button').isDisabled(), true);
  }
  if (overview.latestReport) {
    const latest = await api.get('/api/chronicle/reports/' + overview.latestReport.id + '/revisions');
    assert.equal(latest.status(), 200);
    const revisions = await latest.json();
    assert.ok(revisions.latestRevision >= 1);
    const exact = await api.get('/api/chronicle/reports/' + overview.latestReport.id + '?revision=' + revisions.latestRevision);
    assert.equal(exact.status(), 200);
    assert.equal((await exact.json()).revision, revisions.latestRevision);
  }
  await page.locator('#level').selectOption('monthly');
  await page.locator('#backfillPanel summary').click();
  await page.locator('#previewBackfill').click();
  await until(async () => (await page.locator('#backfillPreview').innerText()).includes('request'), 'Chronicle backfill preview');
  if (overview.credentialStatus !== 'ready')
    assert.equal(await page.locator('#startBackfill').isHidden() || await page.locator('#startBackfill').isDisabled(), true);
  console.log('PASS Chronicle identity, simulated schedules, report level selection and read-only backfill preview');
}

async function testForever(page, initial) {
  const presetRequests = [];
  page.on('request', request => {
    if (new URL(request.url()).pathname === '/api/presets') presetRequests.push(request.url());
  });
  await page.goto(origin);
  const title = page.locator('#experimentTitle');
  await until(async () => await title.innerText() === initial.world.name, 'Forever World viewer');
  assert.match(await page.locator('#experimentSubtitle').innerText(), /Persistent world/);
  assert.equal(await page.locator('#worldId').innerText(), initial.world.id);
  assert.equal(await page.locator('#worldVersion').innerText(), initial.world.applicationVersion);
  assert.ok(Number.isFinite(Date.parse(initial.world.latestSaveAtUtc)));
  assert.notEqual(await page.locator('#worldLatestSave').innerText(), '—');
  assert.equal(await page.locator('#worldHistory').isVisible(), true);
  await testWorldHistory(page, initial.world);
  assert.equal(await page.locator('#stepButton').isVisible(), false);
  assert.equal(await page.locator('#resetButton').isVisible(), false);
  assert.equal(await page.locator('#experimentSetup').isVisible(), false);
  assert.equal(await page.locator('#saveButton').isVisible(), true);
  assert.deepEqual(presetRequests, []);
  assert.match(await page.locator('#vitalLabel').innerText(), /Natural births \/ spawned \/ deaths/);

  const spawner = initial.spawners[0];
  assert.ok(spawner);
  const canvas = page.locator('#worldCanvas');
  const box = await canvas.boundingBox();
  const scale = Math.min((box.width - 50) / initial.config.width, (box.height - 50) / initial.config.height);
  await canvas.click({ position: {
    x: (box.width - initial.config.width * scale) / 2 + spawner.x * scale,
    y: (box.height - initial.config.height * scale) / 2 + spawner.y * scale
  } });
  const select = page.locator('#entitySelect');
  const inspector = page.locator('#inspector');
  assert.equal(await select.inputValue(), 'spawner:' + spawner.id);
  assert.match(await inspector.innerText(), /Minimum living population/);
  assert.match(await inspector.innerText(), /Spawn radius/);
  assert.match(await inspector.innerText(), /Successful spawns/);
  if (initial.settlements?.length) {
    const settlement = initial.settlements[0];
    await select.selectOption('settlement:' + settlement.id);
    assert.ok((await inspector.innerText()).includes(settlement.name));
    assert.match(await inspector.innerText(), /Associated entities\s+Shared storage/);
    const human = initial.animals.find(item => item.homeSettlementId === settlement.id);
    if (human) {
      await select.selectOption('animal:' + human.id);
      assert.ok((await inspector.innerText()).includes(settlement.name));
      assert.match(await inspector.innerText(), /Time away from home/);
    }
    assert.match(await page.locator('#worldTime').innerText(), /Day \d+.*\d\d:\d\d/);
    console.log('PASS Live settlement and human home inspection and simulated clock');
  }
  const other = initial.spawners[1];
  await select.selectOption('spawner:' + other.id);
  assert.match(await inspector.innerText(), new RegExp(`Spawner ${other.id}`));
  if (initial.config.width >= 64 && initial.config.height >= 48) {
    assert.ok((await canvas.getAttribute('aria-label')).includes(`${initial.config.width} by ${initial.config.height} meters`));
    const source = initial.sources.reduce((furthest, item) => item.x + item.y > furthest.x + furthest.y ? item : furthest);
    assert.ok(source.x > 32 && source.y > 24);
    for (const viewport of [{ width: 1440, height: 1100 }, { width: 430, height: 900 }]) {
      await page.setViewportSize(viewport);
      await until(async () => (await canvas.boundingBox())?.width > 0, 'expanded canvas');
      await canvas.scrollIntoViewIfNeeded();
      const rect = await canvas.boundingBox();
      const resizeScale = Math.min((rect.width - 50) / initial.config.width, (rect.height - 50) / initial.config.height);
      await canvas.click({ position: {
        x: (rect.width - initial.config.width * resizeScale) / 2 + source.x * resizeScale,
        y: (rect.height - initial.config.height * resizeScale) / 2 + source.y * resizeScale
      } });
      assert.equal(await select.inputValue(), 'source:' + source.id);
      if (viewport.width === 1440) {
        await mkdir('artifacts', { recursive: true });
        await canvas.screenshot({ path: 'artifacts/viewer-expanded-world.png' });
      }
    }
    console.log('PASS expanded world map and plant selection at desktop and mobile widths');
  }
  if (initial.builders?.sources.length) {
    const source = initial.builders.sources.find(item => item.resource === 'Wood');
    await select.selectOption('material:' + source.id);
    assert.match(await inspector.innerText(), /Wood source|Wood tree/i);
    assert.match(await inspector.innerText(), /Replenish/i);
    const materialStorage = initial.containers.find(item => item.kind === 'Storage' && item.inventory.acceptedTypes.includes('Wood'));
    await select.selectOption('container:' + materialStorage.id);
    assert.match(await inspector.innerText(), /Material storage/i);
    const human = initial.animals.find(item => item.displayName);
    if (human) {
      await select.selectOption('animal:' + human.id);
      assert.ok((await inspector.innerText()).includes(human.displayName));
      const biography = await (await api.get('/api/individuals/' + human.id)).json();
      assert.equal(biography.displayName, human.displayName);
    }
    const aquarium = await (await api.get('/api/aquarium')).json();
    assert.equal(aquarium.builders.sources.length, initial.builders.sources.length);
    console.log('PASS Forever World material sources, storage, human names and Aquarium builder feed');
  }
  if (initial.agriculture) {
    const wild = initial.builders.sources.filter(source => source.resource === 'RootVegetableSeed');
    assert.equal(wild.length, 6);
    await select.selectOption('material:' + wild[0].id);
    assert.match(await inspector.innerText(), /Wild root vegetable/i);
    assert.equal((await (await api.get('/api/aquarium')).json()).agriculture.settings.crop.growthDurationSeconds,
      initial.agriculture.settings.crop.growthDurationSeconds);
    console.log('PASS deployed wild seed inspector and Aquarium agriculture feed');
  }
  console.log('PASS Forever World identity, event and metric history, save status, spawner map and inspector, hidden Lab controls');

  if (process.env.PROJECTSIM_DISPOSABLE !== '1') return;
  const run = page.locator('#runButton');
  try {
    if (!(await state()).isRunning) {
      await run.click();
      await until(async () => (await state()).isRunning, 'resume disposable world');
    }
    await run.click();
    await until(async () => !(await state()).isRunning, 'pause disposable world');
    const paused = await state();
    await page.waitForTimeout(200);
    assert.equal((await state()).tick, paused.tick);

    const speed = initial.speed === 5 ? 2 : 5;
    await page.locator('#speedInput').fill(String(speed));
    await page.locator('#speedInput').dispatchEvent('change');
    await until(async () => (await state()).speed === speed, 'adjust Forever World playback');
    const [response] = await Promise.all([
      page.waitForResponse(response => new URL(response.url()).pathname === '/api/save'),
      page.locator('#saveButton').click()
    ]);
    assert.equal(response.status(), 200, await response.text());
    const saved = await response.json();
    assert.equal(saved.world.saveStatus, 'Saved');
    assert.ok(Date.parse(saved.world.latestSaveAtUtc) >= Date.parse(paused.world.latestSaveAtUtc));
    const checkpoint = await state();
    assert.equal(checkpoint.tick, paused.tick);

    await run.click();
    await until(async () => (await state()).tick > paused.tick, 'advance after resume');
    console.log('PASS Forever World pause, playback speed, manual save and resume');
  } finally {
    await post('control', { command: 'speed', speed: initial.speed });
    await post('control', { command: initial.isRunning ? 'start' : 'pause' });
  }
}

async function testPredatorPresentation(browser, initial) {
  const page = await browser.newPage({ viewport: { width: 1440, height: 1100 } });
  page.on('pageerror', error => errors.push(error.message));
  const prototype = initial.animals.find(animal => animal.isAlive);
  assert.ok(prototype);
  const preyId = 900001;
  const predatorId = 900002;
  const carcassId = 900003;
  const waterId = 900008;
  const hydrationSettings = { maxHydration: 100, thirstThreshold: 45, basalWaterPerSecond: .025, waterPerMeter: .05, detectionRange: 14 };
  const water = { id: waterId, x: 9, y: 8, interactionRange: 1.5, hydrationPerDrink: 100, drinkingDurationSeconds: 8 };
  const perception = { plantFood: 0, sameSpecies: 8, predators: 0, prey: 10, carcasses: 15 };
  const predator = { ...prototype, id: predatorId, species: 'Species C', x: 20, y: 15,
    satiety: 100, maxSatiety: 300, hungerThreshold: 150, hydration: 35, hydrationSettings, compatibleFoodTypes: ['Meat'],
    behavior: 'Hunt', behaviorTargetId: preyId, behaviorDestination: { x: 23, y: 15 },
    activity: 'MoveTo', hasPlan: true, targetSourceId: preyId, socialNeighbors: [], socialCenter: null,
    perception, detectedEntities: [{ id: preyId, kind: 'Prey' }, { id: carcassId, kind: 'Carcass' }, { id: waterId, kind: 'WaterSource' }],
    currentActivity: { name: 'MoveTo', status: 'Running', elapsedSeconds: 2, durationSeconds: null,
      progress: .2, targetId: preyId, destination: { x: 23, y: 15 }, movementMode: 'Run', effectiveMovementSpeed: 1.65 }
  };
  const prey = { ...prototype, id: preyId, species: 'Species A', x: 23, y: 15, behavior: 'Flee', behaviorDestination: { x: 27, y: 15 } };
  const carcass = { ...initial.sources[0], id: carcassId, kind: 'Carcass', foodType: 'Meat', x: 13, y: 9,
    food: 6, capacity: 8, animalId: 900009, species: 'Species A', deathCause: 'Dehydration', nextProductionAt: null, expiresAt: initial.simulatedSeconds + 300 };
  const snapshot = { ...initial, isRunning: false, executionState: 'Paused',
    config: { ...initial.config, species: [...initial.config.species.filter(species => species.name !== 'Species C'),
      { ...initial.config.species[0], name: 'Species C', perception,
        predator: { preySpecies: ['Species A', 'Species B'], increasedWanderingThreshold: 230, attackRange: 1, attackRecoverySeconds: 2, attackSuccessProbability: .6 } }],
      carcass: { meatUnits: 8, decaySeconds: 86400, energyPerUnit: 60, consumptionDurationSeconds: 8, interactionRange: 1 } },
    sources: [...initial.sources, carcass], waterSources: [water], animals: [predator, prey] };
  await page.route('**/api/state', route => route.fulfill({ json: snapshot }));
  await page.goto(origin);
  await page.locator('#entitySelect option[value="animal:900002"]').waitFor({ state: 'attached' });
  if (initial.mode !== 'ForeverWorld') {
    const index = snapshot.config.species.findIndex(species => species.name === 'Species C');
    assert.equal(await page.locator(`[name="species.${index}.perception.prey"]`).inputValue(), '10');
    assert.equal(await page.locator(`[name="species.${index}.predator.attackSuccessProbability"]`).inputValue(), '0.6');
    assert.equal(await page.locator('[name="carcass.meatUnits"]').inputValue(), '8');
  }
  await page.locator('#entitySelect').selectOption('animal:' + predatorId);
  const inspector = page.locator('#inspector');
  assert.match(await inspector.innerText(), /Prey target\s+900001/);
  assert.match(await inspector.innerText(), /Living prey detection\s+10.0 m/);
  assert.match(await inspector.innerText(), /Detected entities\s+Prey 900001, Carcass 900003, WaterSource 900008/);
  assert.match(await inspector.innerText(), /Movement mode\s+Run/);
  assert.match(await inspector.innerText(), /Hydration\s+35.0 \/ 100.0/);
  assert.match(await inspector.innerText(), /Thirst threshold\s+45.0/);
  assert.match(await inspector.innerText(), /Basal water consumption/);
  assert.match(await inspector.innerText(), /Detected water sources\s+900008/);
  await page.locator('#entitySelect').selectOption('water:' + waterId);
  assert.match(await inspector.innerText(), /Water source 900008/);
  assert.match(await inspector.innerText(), /Hydration per drink\s+100.0/);
  assert.match(await inspector.innerText(), /Drinking duration\s+8.0 sim s/);
  await page.locator('#entitySelect').selectOption('source:' + carcassId);
  assert.match(await inspector.innerText(), /Carcass 900003/);
  assert.match(await inspector.innerText(), /Available meat\s+6 \/ 8/);
  assert.match(await inspector.innerText(), /Decay remaining/);
  assert.match(await inspector.innerText(), /Animal identity\s+900009/);
  assert.match(await inspector.innerText(), /Cause of death\s+Dehydration/);
  assert.doesNotMatch(await inspector.innerText(), /Next production/);
  const rendered = await page.evaluate(async snapshot => {
    const { WorldMap, sourceSprite, speciesSprite } = await import('/world-map.js');
    const canvas = document.createElement('canvas');
    canvas.style.cssText = 'width:900px;height:600px';
    document.body.append(canvas);
    const map = new WorldMap(canvas, { aquarium: true });
    const sprites = [];
    const labels = [];
    let thoughts = [];
    map.sprite = key => sprites.push(key);
    map.drawThoughts = candidates => { thoughts = candidates.map(candidate => candidate.kind); };
    const fillText = map.ctx.fillText.bind(map.ctx);
    map.ctx.fillText = (text, ...args) => { labels.push(text); fillText(text, ...args); };
    const animals = [...snapshot.animals,
      { ...snapshot.animals[0], id: 900004, x: 6, y: 6, behavior: 'SearchForFood' },
      { ...snapshot.animals[0], id: 900005, x: 10, y: 10, behavior: 'Scavenge', targetSourceId: 900003 },
      { ...snapshot.animals[0], id: 900006, x: 15, y: 4, behavior: 'Wander' },
      { ...snapshot.animals[0], id: 900007, x: 18, y: 4, behavior: 'Socialize' },
      { ...snapshot.animals[0], id: 900010, x: 7, y: 8, behavior: 'SeekWater' },
      { ...snapshot.animals[0], id: 900011, x: 12, y: 8, behavior: 'SearchForWater' },
      { ...snapshot.animals[0], id: 900012, x: 25, y: 8, isAlive: false, behavior: 'SeekWater' }];
    map.update({ ...snapshot, animals });
    map.draw(performance.now());
    map.disconnect();
    canvas.remove();
    return { predatorSprite: speciesSprite('Species C'), carcassSprite: sourceSprite('Carcass'),
      sprites, thoughts, labels };
  }, snapshot);
  assert.equal(rendered.predatorSprite, 'c');
  assert.equal(rendered.carcassSprite, 'carcass');
  assert.ok(rendered.sprites.includes('c') && rendered.sprites.includes('carcass') && rendered.sprites.includes('water'));
  assert.equal(rendered.sprites.filter(sprite => sprite === 'c').length, 7);
  assert.ok(rendered.labels.includes('6'));
  assert.deepEqual(rendered.thoughts, ['Hunt', 'Flee', 'Hungry', 'Meat', 'Water', 'Water']);
  snapshot.animals[0] = { ...predator, behavior: 'SeekWater', behaviorTargetId: waterId,
    activity: 'Drink', targetSourceId: waterId,
    currentActivity: { name: 'Drink', status: 'Running', elapsedSeconds: 1, durationSeconds: 8, targetId: waterId } };
  await page.locator('#entitySelect').selectOption('animal:' + predatorId);
  await until(async () => /Water intention\s+Drinking/.test(await inspector.innerText()), 'drinking inspection');
  await page.evaluate(() => document.fonts.ready);
  await mkdir('artifacts', { recursive: true });
  await page.screenshot({ path: 'artifacts/viewer-predators.png', fullPage: true });
  await page.close();
  console.log('PASS predator, carcass and water sprites, food quantity, water thoughts, hydration and carcass inspection, dead animal removal');
}

async function testHumanPresentation(browser, initial) {
  const page = await browser.newPage({ viewport: { width: 1440, height: 1100 } });
  page.on('pageerror', error => errors.push(error.message));
  const prototype = initial.animals.find(animal => animal.isAlive);
  assert.ok(prototype);
  const humanConfig = { inventoryCapacity: 10, desiredFoodReserve: 3, sharedStorageTarget: 12, designatedStorageIndex: 0 };
  const humanSpecies = { ...initial.config.species[0], name: 'Human', human: humanConfig };
  const inventory = { capacity: 10, occupied: 3, available: 7, quantities: { Apple: 2, Berry: 1 }, acceptedTypes: ['Apple', 'Berry'] };
  const settlement = { id: 910010, name: 'First Settlement', position: { x: 82, y: 55 }, radius: 6,
    associatedEntityIds: [910002], inhabitantIds: [910001], inhabitantsAtHomeIds: [] };
  const worldTime = { dayNumber: 3, timeOfDaySeconds: 21 * 3600 + 15 * 60, dayProgress: 21.25 / 24, phase: 'Night', darkness: 1 };
  const human = { ...prototype, id: 910001, species: 'Human', x: 80, y: 56, inventory, human: humanConfig,
    homeSettlementId: settlement.id, homeSettlement: settlement, distanceFromHome: 12, secondsAwayFromHome: 300, isAtHome: false,
    designatedStorageId: 910002, designatedStoragePosition: { x: 82, y: 56 }, behavior: 'GatherForStorage',
    activity: 'Gather', hasPlan: true, remainingPlan: ['Deposit'],
    currentActivity: { name: 'Gather', status: 'Running', elapsedSeconds: 1, durationSeconds: 3, progress: 1 / 3, targetId: initial.sources[0].id } };
  const storage = { id: 910002, kind: 'Storage', position: { x: 82, y: 56 }, interactionRange: 1.5,
    inventory: { ...inventory, capacity: 50, occupied: 7, available: 43, quantities: { Apple: 5, Berry: 2 } } };
  const dropped = { ...storage, id: 910003, kind: 'DroppedResources', position: { x: 88, y: 60 }, inventory };
  const snapshot = { ...initial, isRunning: false, executionState: 'Paused',
    config: { ...initial.config, width: 96, height: 72,
      species: [...initial.config.species.filter(species => species.name !== 'Human'), humanSpecies] },
    animals: [human], containers: [storage, dropped], settlements: [settlement], worldTime };
  await page.route('**/api/state', route => route.fulfill({ json: snapshot }));
  await page.goto(origin);
  const select = page.locator('#entitySelect');
  const inspector = page.locator('#inspector');
  await select.locator('option[value="animal:910001"]').waitFor({ state: 'attached' });
  await select.selectOption('animal:910001');
  assert.match(await inspector.innerText(), /Personal inventory\s+Apples 2, Berries 1/);
  assert.match(await inspector.innerText(), /Inventory occupied \/ capacity\s+3 \/ 10/);
  assert.match(await inspector.innerText(), /Desired personal food reserve\s+3/);
  assert.match(await inspector.innerText(), /Designated storage location\s+82.0, 56.0 m/);
  assert.match(await inspector.innerText(), /Behavior\s+GatherForStorage/);
  assert.match(await inspector.innerText(), /Home settlement\s+First Settlement \(910010\)/);
  assert.match(await inspector.innerText(), /Distance from home\s+12.0 m/);
  assert.match(await inspector.innerText(), /Time away from home\s+300.0 sim s/);
  assert.match(await page.locator('#worldTime').innerText(), /Day 3.*21:15.*Night/);
  await select.selectOption('settlement:910010');
  assert.match(await inspector.innerText(), /Associated entities\s+Shared storage 910002/);
  assert.match(await inspector.innerText(), /Living inhabitants\s+1 \(910001\)/);
  assert.match(await inspector.innerText(), /Inhabitants currently within settlement\s+0 \(None\)/);
  await select.selectOption('animal:910001');
  snapshot.animals[0] = { ...human, behavior: 'ReturnHome', behaviorDestination: { x: 81, y: 54 } };
  await until(async () => /Return home intention\s+ReturnHome to 81.0, 54.0 m/.test(await inspector.innerText()), 'return home inspection');
  for (const name of ['Gather', 'ConsumeFromInventory', 'Deposit', 'Withdraw']) {
    snapshot.animals[0] = { ...human, activity: name, currentActivity: { ...human.currentActivity, name } };
    await until(async () => new RegExp(`Activity\\s+${name}`).test(await inspector.innerText()), `${name} inspection`);
  }
  await select.selectOption('container:910002');
  assert.match(await inspector.innerText(), /Shared storage 910002/);
  assert.match(await inspector.innerText(), /Inventory contents\s+Apples 5, Berries 2/);
  assert.match(await inspector.innerText(), /Occupied \/ capacity\s+7 \/ 50/);
  await select.selectOption('container:910003');
  assert.match(await inspector.innerText(), /Dropped resources 910003/);
  for (const viewport of [{ width: 1440, height: 1100 }, { width: 430, height: 900 }]) {
    await page.setViewportSize(viewport);
    const canvas = page.locator('#worldCanvas');
    await canvas.scrollIntoViewIfNeeded();
    const box = await canvas.boundingBox();
    const scale = Math.min((box.width - 50) / 96, (box.height - 50) / 72);
    await canvas.click({ position: {
      x: (box.width - 96 * scale) / 2 + storage.position.x * scale,
      y: (box.height - 72 * scale) / 2 + storage.position.y * scale
    } });
    assert.equal(await select.inputValue(), 'container:910002');
  }
  await page.setViewportSize({ width: 1440, height: 1100 });
  const rendered = await page.evaluate(async snapshot => {
    const { WorldMap, speciesSprite } = await import('/world-map.js');
    const canvas = document.createElement('canvas');
    canvas.style.cssText = 'width:900px;height:675px';
    document.body.append(canvas);
    const map = new WorldMap(canvas, { aquarium: true });
    const sprites = [];
    const labels = [];
    let thoughts = [];
    map.sprite = key => sprites.push(key);
    map.drawThoughts = candidates => { thoughts = candidates.map(candidate => candidate.kind); };
    const fillText = map.ctx.fillText.bind(map.ctx);
    map.ctx.fillText = (text, ...args) => { labels.push(text); fillText(text, ...args); };
    map.update({ ...snapshot, animals: [
      { ...snapshot.animals[0], activity: 'Gather', behavior: 'GatherForStorage' },
      { ...snapshot.animals[0], id: 910004, activity: 'MoveTo', behavior: 'Deposit', x: 70 },
      { ...snapshot.animals[0], id: 910005, activity: 'Withdraw', behavior: 'Withdraw', x: 60 }
    ] });
    map.draw(performance.now());
    const storagePoint = map.point(snapshot.containers[0]);
    map.disconnect();
    canvas.remove();
    return { humanSprite: speciesSprite('Human'), sprites, labels, thoughts, storageVisible: Number.isFinite(storagePoint.x) && Number.isFinite(storagePoint.y) };
  }, snapshot);
  assert.equal(rendered.humanSprite, 'human');
  assert.ok(rendered.sprites.includes('human') && rendered.sprites.includes('storage') && rendered.sprites.includes('dropped'));
  assert.ok(rendered.labels.includes('7') && rendered.labels.includes('3') && rendered.labels.includes('First Settlement'));
  assert.deepEqual(rendered.thoughts, ['Gather', 'Transport', 'Transport']);
  assert.equal(rendered.storageVisible, true);
  await page.locator('#entitySelect').selectOption('animal:910001');
  await mkdir('artifacts', { recursive: true });
  await page.screenshot({ path: 'artifacts/viewer-humans.png', fullPage: true });
  const aquarium = await (await api.get('/api/aquarium')).json();
  await page.route('**/api/aquarium', route => route.fulfill({ json: { ...aquarium, ...snapshot,
    name: aquarium.name, species: [{ name: 'Human', living: 1 }], food: aquarium.food } }));
  await page.goto(origin + '/aquarium/');
  await page.locator('body[data-ready="true"]').waitFor();
  assert.match(await page.locator('#populationCounts').innerText(), /Human\s+1/);
  assert.match(await page.locator('#worldTime').innerText(), /Day 3.*21:15.*Night/);
  const lighting = await page.evaluate(async snapshot => {
    const { WorldMap } = await import('/world-map.js');
    const results = [];
    for (const aquarium of [false, true]) {
      const canvas = document.createElement('canvas');
      canvas.style.cssText = 'width:900px;height:675px';
      document.body.append(canvas);
      const map = new WorldMap(canvas, { aquarium });
      const paints = [];
      const fillRect = map.ctx.fillRect.bind(map.ctx);
      map.ctx.fillRect = (...args) => { paints.push(map.ctx.fillStyle); fillRect(...args); };
      const fillText = map.ctx.fillText.bind(map.ctx);
      map.ctx.fillText = (...args) => { paints.push(`text:${args[0]}`); fillText(...args); };
      map.drawThoughts = () => paints.push('thoughts');
      const levels = [];
      for (const darkness of [0, .5, 1]) {
        paints.length = 0;
        map.update({ ...snapshot, worldTime: { ...snapshot.worldTime, darkness }, animals: [
          { ...snapshot.animals[0], behavior: 'ReturnHome' }
        ] });
        map.draw(performance.now());
        const tint = paints.findIndex(paint => paint.startsWith('rgba(20, 32, 66,'));
        const count = paints.indexOf('text:7');
        levels.push({ darkness: map.darkness(performance.now()), tint,
          informationAfterTint: count > tint && paints.indexOf('thoughts') > tint,
          settlementDrawn: paints.includes('text:First Settlement') });
      }
      map.disconnect();
      canvas.remove();
      results.push(levels);
    }
    return results;
  }, snapshot);
  for (const levels of lighting) {
    assert.deepEqual(levels.map(level => level.darkness), [0, .5, 1]);
    assert.ok(levels.every(level => level.tint >= 0 && level.informationAfterTint && level.settlementDrawn));
  }
  await page.screenshot({ path: 'artifacts/aquarium-humans.png' });
  await page.close();
  console.log('PASS human inventory and activities, designated storage, shared and dropped storage, resource thoughts, larger map and human Aquarium population');
}

async function testBuilderPreset(browser) {
  const presets = await (await api.get('/api/presets')).json();
  const preset = presets.find(item => item.name === 'The First Builders');
  assert.ok(preset);
  await post('reset', preset.config);
  let snapshot = await state();
  assert.equal(snapshot.builders.sources.filter(source => source.resource === 'Wood').length, 18);
  assert.equal(snapshot.builders.sources.filter(source => source.resource === 'Stone').length, 12);
  assert.equal(snapshot.builders.projects.length, 0);
  assert.equal(snapshot.builders.shelters.length, 0);
  await post('control', { command: 'start' });
  await until(async () => {
    snapshot = await state();
    return snapshot.animals.some(animal => animal.human);
  }, 'First Builders ordinary human spawn');
  await post('control', { command: 'pause' });
  snapshot = await state();
  const human = snapshot.animals.find(animal => animal.human);
  assert.ok(human.displayName);
  const materialStore = snapshot.containers.find(container => container.inventory.acceptedTypes.includes('Wood'));
  assert.ok(materialStore);
  const page = await browser.newPage({ viewport: { width: 1440, height: 1100 } });
  page.on('pageerror', error => errors.push(error.message));
  await page.goto(origin);
  const select = page.locator('#entitySelect');
  await select.locator(`option[value="material:${snapshot.builders.sources[0].id}"]`).waitFor({ state: 'attached' });
  await select.selectOption('material:' + snapshot.builders.sources[0].id);
  assert.match(await page.locator('#inspector').innerText(), /Available quantity \/ capacity\s+8 \/ 8/);
  await select.selectOption('container:' + materialStore.id);
  assert.match(await page.locator('#inspector').innerText(), /Material storage/);
  await select.selectOption('animal:' + human.id);
  assert.ok((await page.locator('#inspector').innerText()).includes(human.displayName));
  await page.screenshot({ path: 'artifacts/viewer-first-builders-lab.png', fullPage: true });
  const aquarium = await (await api.get('/api/aquarium')).json();
  assert.equal(aquarium.builders.sources.length, 30);
  assert.equal(aquarium.animals.find(animal => animal.id === human.id).displayName, human.displayName);
  await page.goto(origin + '/aquarium/');
  await page.locator('body[data-ready="true"]').waitFor();
  await page.screenshot({ path: 'artifacts/aquarium-first-builders-lab.png' });
  await page.close();
  console.log('PASS real First Builders Lab preset, material sources/storage, names and Aquarium API');
}

async function testEcologicalRecoveryPreset() {
  const presets = await (await api.get('/api/presets')).json();
  const preset = presets.find(item => item.name === 'Ecological Recovery');
  assert.ok(preset);
  await post('reset', preset.config);
  const initial = await state();
  const aquarium = await (await api.get('/api/aquarium')).json();
  assert.equal(initial.config.decisionPolicy, 'Asynchronous');
  assert.equal(initial.burrows.length, 8);
  assert.ok(initial.burrows.every(burrow => burrow.capacity === 3 && burrow.occupantIds.length === 0));
  assert.deepEqual(aquarium.burrows.map(burrow => burrow.id), initial.burrows.map(burrow => burrow.id));
  for (const animal of aquarium.animals) {
    assert.equal(animal.endurance, animal.maxEndurance);
    assert.equal(animal.exhausted, false);
  }
  assert.equal(initial.agriculture.settings.crop.foodYield, 48);
  assert.equal(initial.agriculture.settings.minimumPlots, 2);
  assert.deepEqual(initial.spawners.map(spawner => spawner.cooldownSeconds), [21600, 21600, 86400, 3600]);
  await post('control', { command: 'start' });
  await until(async () => (await state()).tick > initial.tick + 5, 'Ecological Recovery asynchronous playback');
  await post('control', { command: 'pause' });
  console.log('PASS real Ecological Recovery Lab preset and Aquarium API');
}

async function testBuilderPresentation(browser, initial) {
  const page = await browser.newPage({ viewport: { width: 1440, height: 1100 } });
  page.on('pageerror', error => errors.push(error.message));
  const prototype = initial.animals.find(animal => animal.isAlive);
  const humanConfig = { inventoryCapacity: 10, desiredFoodReserve: 3 };
  const human = { ...prototype, id: 920001, species: 'Human', displayName: 'Ada', x: 30, y: 30,
    human: humanConfig, shelterId: 920005, behavior: 'Rest', activity: 'RestInShelter',
    inventory: { capacity: 10, occupied: 5, available: 5, quantities: { Apple: 1, Wood: 2, Stone: 1, StoneAxe: 1 }, acceptedTypes: ['Apple', 'Wood', 'Stone', 'StoneAxe'] },
    currentActivity: { name: 'RestInShelter', status: 'Running', elapsedSeconds: 10, durationSeconds: 60 } };
  const builders = {
    sources: [
      { id: 920002, resource: 'Wood', position: { x: 12, y: 12 }, available: 6, capacity: 8, gatherDurationSeconds: 30, replenishmentSeconds: 3600, nextReplenishmentAt: 4000, interactionRange: 1.5 },
      { id: 920003, resource: 'Stone', position: { x: 18, y: 12 }, available: 9, capacity: 12, gatherDurationSeconds: 45, replenishmentSeconds: null, nextReplenishmentAt: null, interactionRange: 1.5 }
    ],
    projects: [{ id: 920004, settlementId: 920010, result: 'Shelter', position: { x: 24, y: 24 },
      requiredMaterials: { Wood: 12, Stone: 4 }, deliveredMaterials: { Wood: 8, Stone: 4 }, requiredWorkSeconds: 600, completedWorkSeconds: 120 }],
    shelters: [{ id: 920005, settlementId: 920010, position: { x: 30, y: 30 }, capacity: 2, occupantIds: [920001] }], settlements: []
  };
  const container = { id: 920006, kind: 'Storage', position: { x: 35, y: 30 }, interactionRange: 1.5,
    inventory: { capacity: 100, occupied: 7, available: 93, quantities: { Wood: 5, Stone: 2 }, acceptedTypes: ['Wood', 'Stone'] } };
  const snapshot = { ...initial, isRunning: false, builders, animals: [human], containers: [container], sources: [], waterSources: [], spawners: [], settlements: [],
    worldTime: { ...initial.worldTime, darkness: 0 },
    config: { ...initial.config, width: 48, height: 40, species: [{ ...initial.config.species[0], name: 'Human', human: humanConfig }] } };
  await page.route('**/api/state', route => route.fulfill({ json: snapshot }));
  await page.goto(origin);
  const select = page.locator('#entitySelect');
  const inspector = page.locator('#inspector');
  await select.locator('option[value="animal:920001"]').waitFor({ state: 'attached' });
  await select.selectOption('animal:920001');
  assert.match(await inspector.innerText(), /Ada/);
  assert.match(await inspector.innerText(), /Tool possession\s+Stone axe 1/);
  assert.match(await inspector.innerText(), /Shelter occupancy\s+Inside shelter 920005/);
  assert.match(await inspector.innerText(), /Personal inventory\s+Apples 1, Wood 2, Stone 1, Stone axe 1/);
  await select.selectOption('material:920002');
  assert.match(await inspector.innerText(), /Available quantity \/ capacity\s+6 \/ 8/);
  await select.selectOption('material:920003');
  assert.match(await inspector.innerText(), /Finite reserve/);
  await select.selectOption('project:920004');
  assert.match(await inspector.innerText(), /Required materials\s+Wood 12, Stone 4/);
  assert.match(await inspector.innerText(), /Delivered materials\s+Wood 8, Stone 4/);
  assert.match(await inspector.innerText(), /Completed work\s+120.0 sim s/);
  assert.match(await inspector.innerText(), /Remaining work\s+480.0 sim s/);
  await select.selectOption('shelter:920005');
  assert.match(await inspector.innerText(), /Occupancy \/ capacity\s+1 \/ 2/);
  assert.match(await inspector.innerText(), /Occupants\s+Ada/);
  await select.selectOption('container:920006');
  assert.match(await inspector.innerText(), /Material storage 920006/);
  const rendered = await page.evaluate(async snapshot => {
    const { WorldMap } = await import('/world-map.js');
    const canvas = document.createElement('canvas');
    canvas.style.cssText = 'width:900px;height:675px';
    document.body.append(canvas);
    const map = new WorldMap(canvas, { aquarium: true });
    const sprites = [];
    const labels = [];
    map.sprite = key => sprites.push(key);
    const fillText = map.ctx.fillText.bind(map.ctx);
    map.ctx.fillText = (text, ...args) => { labels.push(text); fillText(text, ...args); };
    map.update(snapshot);
    map.draw(performance.now());
    const person = map.point(snapshot.animals[0], true);
    const shelter = map.point(snapshot.builders.shelters[0]);
    map.disconnect();
    canvas.remove();
    return { sprites, labels, occupantVisible: Math.hypot(person.x - shelter.x, person.y - shelter.y) > 10 };
  }, snapshot);
  for (const sprite of ['wood', 'stone', 'construction', 'shelter', 'materials', 'human']) assert.ok(rendered.sprites.includes(sprite), sprite);
  assert.ok(rendered.labels.includes('1/2'));
  assert.equal(rendered.occupantVisible, true);
  await mkdir('artifacts', { recursive: true });
  await select.selectOption('project:920004');
  await page.screenshot({ path: 'artifacts/viewer-builders.png', fullPage: true });
  await page.close();
  console.log('PASS material sources, tools, construction progress, shelters, explicit living occupants and persistent names presentation');
}

async function testAgriculturePresentation(browser, initial) {
  const page = await browser.newPage({ viewport: { width: 1440, height: 1100 } });
  page.on('pageerror', error => errors.push(error.message));
  const stages = [
    ['Prepared', 0], ['Growing', .05], ['Growing', .4], ['Growing', .8], ['ReadyToHarvest', 1]
  ];
  const agriculture = { plots: stages.map(([state, growthProgress], index) => ({
    id: 930001 + index, position: { x: 9 + index * 6, y: 20 }, settlementId: 930010,
    cropType: 'RootVegetable', state, sownAt: state === 'Prepared' ? null : 0,
    elapsedGrowthSeconds: growthProgress * 172800, growthProgress,
    secondsUntilMaturity: (1 - growthProgress) * 172800, foodYield: 48, remainingFood: state === 'ReadyToHarvest' ? 31 : 0,
    remainingSeeds: state === 'ReadyToHarvest' ? 4 : 0, interactionRange: 1.5, sowingReserved: false, size: 2
  })) };
  const seedSource = { id: 930006, resource: 'RootVegetableSeed', position: { x: 20, y: 10 },
    available: 4, capacity: 4, gatherDurationSeconds: 20, replenishmentSeconds: 7200,
    nextReplenishmentAt: 7200, interactionRange: 1.5 };
  const burrow = { id: 930008, position: { x: 18, y: 29 }, capacity: 3, detectionRange: 12, interactionRange: 1,
    occupantIds: [930012], totals: { attempts: 2, entries: 1, exits: 0, occupiedSeconds: 30 } };
  const species = initial.config.species.find(item => item.name === 'Species B') ??
    { ...initial.config.species[0], name: 'Species B' };
  const existing = initial.animals.find(item => item.species === species.name);
  const animal = { ...existing, species: species.name, isAlive: true, satiety: 80, maxSatiety: 100,
    remainingPlan: [], compatibleFoodTypes: species.compatibleFoodTypes };
  const animals = [
    { ...animal, id: 930012, x: 18, y: 29, burrowId: burrow.id, endurance: 20, maxEndurance: 100, exhausted: false },
    { ...animal, id: 930013, x: 35, y: 26, endurance: 0, maxEndurance: 100, exhausted: true,
      currentActivity: { name: 'MoveTo', movementMode: 'Flee', effectiveMovementSpeed: .62 } }
  ];
  const well = { id: 930009, x: 7, y: 5, settlementId: 930010, interactionRange: 1.5 };
  const wellProject = { id: 930011, position: { x: 15, y: 5 }, result: 'Well', settlementId: 930010,
    requiredMaterials: { Stone: 16, Wood: 8 }, deliveredMaterials: { Stone: 4, Wood: 2 },
    requiredWorkSeconds: 900, completedWorkSeconds: 0 };
  const snapshot = { ...initial, isRunning: false, agriculture, agricultureTotals: { foodProduced: 48, foodHarvested: 17 },
    animals, burrows: [burrow], containers: [], sources: [], food: [{ foodType: 'RootVegetable', available: 31 }],
    waterSources: [well], spawners: [], settlements: [],
    builders: { sources: [seedSource], projects: [wellProject], shelters: [], settlements: [], materialStorages: [] },
    worldTime: { ...initial.worldTime, darkness: 0 },
    config: { ...initial.config, width: 48, height: 40, species: [species] } };
  await page.route('**/api/state', route => route.fulfill({ json: snapshot }));
  await page.goto(origin);
  const select = page.locator('#entitySelect');
  const inspector = page.locator('#inspector');
  await select.locator('option[value="plot:930005"]').waitFor({ state: 'attached' });
  await select.selectOption('plot:930005');
  assert.match(await inspector.innerText(), /Ready to harvest/);
  assert.match(await inspector.innerText(), /Crop yield when fully grown\s+48/);
  assert.match(await inspector.innerText(), /Remaining harvestable food\s+31/);
  assert.match(await page.locator('#cropProductionValue').innerText(), /48 root vegetables produced.*17 harvested/);
  assert.match(await inspector.innerText(), /Remaining harvestable seeds\s+4/);
  assert.match(await inspector.innerText(), /Time until maturity\s+0.0 sim s/);
  await select.selectOption('plot:930003');
  assert.match(await inspector.innerText(), /Growth progress\s+40.0%/);
  await select.selectOption('plot:930001');
  assert.match(await inspector.innerText(), /Awaiting sowing/);
  await select.selectOption('material:930006');
  assert.match(await inspector.innerText(), /Wild root vegetable plant/);
  assert.match(await inspector.innerText(), /Gather duration\s+20.0 sim s/);
  await select.selectOption('burrow:930008');
  assert.match(await inspector.innerText(), /Occupancy \/ capacity\s+1 \/ 3/);
  assert.match(await inspector.innerText(), /Occupants\s+930012/);
  await select.selectOption('water:930009');
  assert.match(await inspector.innerText(), /Well 930009.*Unlimited/s);
  await select.selectOption('project:930011');
  assert.match(await inspector.innerText(), /Well construction.*900.0 sim s/s);
  await select.selectOption('animal:930012');
  assert.match(await inspector.innerText(), /Inside burrow 930008/);
  await select.selectOption('animal:930013');
  assert.match(await inspector.innerText(), /Endurance\s+0.0 \/ 100.0/);
  assert.match(await inspector.innerText(), /Exhausted.*limited to ordinary speed/);
  const rendered = await page.evaluate(async snapshot => {
    const { WorldMap } = await import('/world-map.js');
    const canvas = document.createElement('canvas');
    canvas.style.cssText = 'width:900px;height:675px';
    document.body.append(canvas);
    const map = new WorldMap(canvas, { aquarium: true });
    const sprites = [];
    const labels = [];
    map.sprite = key => sprites.push(key);
    const fillText = map.ctx.fillText.bind(map.ctx);
    map.ctx.fillText = (text, ...args) => { labels.push(text); fillText(text, ...args); };
    map.update(snapshot);
    map.draw(performance.now());
    map.disconnect();
    canvas.remove();
    return { sprites, labels };
  }, snapshot);
  for (const sprite of ['wild-seeds', 'farm-prepared', 'farm-sown', 'farm-growing', 'farm-leafy', 'farm-mature']) {
    assert.ok(rendered.sprites.includes(sprite), sprite);
    assert.equal((await api.get(`/sprites/${sprite}.svg`)).status(), 200);
  }
  assert.equal(rendered.labels.some(label => String(label).includes('%')), false);
  assert.ok(rendered.labels.includes('31'));
  assert.ok(rendered.labels.includes('1/3'));
  assert.ok(rendered.sprites.includes('burrow'));
  assert.equal(rendered.sprites.filter(sprite => sprite === 'well').length, 2);
  for (const sprite of ['burrow', 'well']) {
    assert.equal(await page.evaluate(async key => (await fetch(`/sprites/${key}.png`)).ok, sprite), true);
  }
  await select.selectOption('plot:930005');
  await mkdir('artifacts', { recursive: true });
  await page.screenshot({ path: 'artifacts/viewer-agriculture.png', fullPage: true });
  await page.route('**/api/aquarium', route => route.fulfill({ json: { ...snapshot, name: 'Ecological Recovery' } }));
  await page.goto(origin + '/aquarium/');
  await until(async () => !(await page.locator('#ecologySummary').isHidden()), 'Aquarium ecology summary');
  assert.match(await page.locator('#ecologySummary').innerText(), /1 in burrows.*1 exhausted.*1 well.*17 root vegetables harvested/);
  await page.close();
  console.log('PASS burrow occupancy, exhaustion, wells, crop yield and Aquarium ecology presentation');
}

async function testAquarium(browser, initial) {
  const page = await browser.newPage({ viewport: { width: 1366, height: 768 } });
  page.on('pageerror', error => errors.push(error.message));
  const aquarium = await (await api.get('/api/aquarium')).json();
  assert.equal(aquarium.name, initial.world?.name ?? (initial.config.experiment === 'AppleWorld' ? 'Apple World' : 'Population Dynamics'));
  assert.equal(aquarium.config.width, initial.config.width);
  assert.ok(aquarium.animals.every(animal => !('perception' in animal) && !('detectedEntities' in animal) && !('behaviorTargetId' in animal)));
  assert.equal(aquarium.history, undefined);
  assert.deepEqual(aquarium.waterSources.map(source => source.id), initial.waterSources.map(source => source.id));
  const apiMethods = [];
  page.on('request', request => {
    if (new URL(request.url()).pathname.startsWith('/api/')) apiMethods.push(request.method());
  });
  await page.goto(origin + '/aquarium/');
  await page.locator('body[data-ready="true"]').waitFor();
  assert.equal(await page.locator('#worldName').innerText(), aquarium.name);
  assert.equal(await page.locator('#playbackSpeed').innerText(), `${aquarium.speed}×`);
  assert.match(await page.locator('#populationCounts').innerText(), /Species/);
  assert.match(await page.locator('#foodCounts').innerText(), /Apples/);
  const thoughts = page.getByRole('button', { name: /thought/i });
  assert.equal(await thoughts.getAttribute('aria-pressed'), 'true');
  await thoughts.click();
  assert.equal(await thoughts.getAttribute('aria-pressed'), 'false');
  await thoughts.click();
  const canvas = page.locator('#worldCanvas');
  const fullscreen = page.locator('#fullscreenButton');
  await fullscreen.click();
  await until(() => page.evaluate(() => document.fullscreenElement !== null), 'enter fullscreen');
  await fullscreen.click();
  await until(() => page.evaluate(() => document.fullscreenElement === null), 'exit fullscreen');

  for (const viewport of [{ width: 1366, height: 768 }, { width: 1920, height: 1080 }]) {
    await page.setViewportSize(viewport);
    await until(async () => (await canvas.boundingBox())?.height > viewport.height * .8, 'large aquarium canvas');
    assert.equal(await page.evaluate(() => document.documentElement.scrollHeight <= innerHeight), true);
    await page.evaluate(() => document.fonts.ready);
    await mkdir('artifacts', { recursive: true });
    const suffix = initial.world ? 'forever' : 'lab';
    await page.screenshot({ path: `artifacts/aquarium-${suffix}-${viewport.width}.png` });
  }

  let blocked = true;
  await page.route('**/api/aquarium', route => blocked ? route.fulfill({ status: 503 }) : route.continue());
  await page.locator('#connectionMessage').waitFor();
  const age = await page.locator('#worldAge').innerText();
  await page.waitForTimeout(350);
  assert.equal(await page.locator('#worldAge').innerText(), age);
  blocked = false;
  await page.locator('#connectionMessage').waitFor({ state: 'hidden' });
  assert.ok(apiMethods.length > 1);
  assert.deepEqual([...new Set(apiMethods)], ['GET']);

  const pausedAquarium = {
    ...aquarium, isRunning: false,
    sources: aquarium.sources.map((source, index) => index ? source : { ...source, food: 0 })
  };
  await page.evaluate(() => {
    const ctx = document.getElementById('worldCanvas').getContext('2d');
    const fillText = ctx.fillText;
    window.zeroFoodDrawn = false;
    ctx.fillText = function (text, ...args) {
      if (text === '0' && this.fillStyle === '#fff8e6') window.zeroFoodDrawn = true;
      fillText.call(this, text, ...args);
    };
  });
  await page.route('**/api/aquarium', route => route.fulfill({ json: pausedAquarium }));
  await until(() => page.evaluate(() => window.zeroFoodDrawn), 'numeric label for empty plant');

  const interpolation = await page.evaluate(async () => {
    const { WorldMap } = await import('/world-map.js');
    const canvas = document.createElement('canvas');
    const map = new WorldMap(canvas, { aquarium: true });
    const initial = {
      id: 'test', generation: 1, tick: 1, isRunning: true,
      config: { width: 10, height: 10, species: [{ name: 'Species A' }] },
      sources: [], animals: [{ id: 1, x: 1, y: 1, species: 'Species A' }]
    };
    map.update(initial);
    const moved = { ...initial, tick: 2, animals: [{ ...initial.animals[0], x: 3, y: 3 }] };
    map.update(moved);
    const track = map.tracks.get(1);
    const halfway = map.position(track, (track.start + track.end) / 2);
    map.update({ ...moved, isRunning: false });
    const paused = map.tracks.get(1);
    map.disconnect();
    map.update({ ...moved, generation: 2, tick: 0 });
    const reset = map.tracks.get(1);
    return { halfway, paused: { x: paused.x, angle: paused.angle, snapped: paused.start === paused.end },
      reset: { angle: reset.angle, snapped: reset.start === reset.end } };
  });
  assert.deepEqual(interpolation, {
    halfway: { x: 2, y: 2 }, paused: { x: 3, angle: Math.PI / 4, snapped: true },
    reset: { angle: 0, snapped: true }
  });
  await page.close();
  console.log('PASS Aquarium read-only playback, fullscreen, responsive canvas, reconnection, and interpolation');
}

try {
  const initial = await state();
  browser = await chromium.launch({ channel: 'msedge', headless: true });
  const page = await browser.newPage({ viewport: { width: 1440, height: 1100 } });
  page.on('pageerror', error => errors.push(error.message));
  await testAquarium(browser, initial);
  await testPredatorPresentation(browser, initial);
  await testHumanPresentation(browser, initial);
  await testBuilderPresentation(browser, initial);
  await testAgriculturePresentation(browser, initial);
  if (initial.mode === 'ForeverWorld') {
    await testForever(page, initial);
    await testChronicle(page, initial);
  }
  else {
    await testLab(page);
    await testBuilderPreset(browser);
    await testEcologicalRecoveryPreset();
  }
  assert.deepEqual(errors, []);
} finally {
  await browser?.close();
  try {
    if (mixed) {
      await post('control', { command: 'speed', speed: 1 });
      await post('reset', mixed);
    }
  } finally {
    await api.dispose();
  }
}
