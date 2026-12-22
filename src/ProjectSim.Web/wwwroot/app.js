import { WorldMap, sourceSprite, speciesSprite, spriteUrl, worldTimeLabel } from './world-map.js';

import { bindExport, exportBounds } from './export.js';

'use strict';

const $ = id => document.getElementById(id);
const reviewExport = $('reviewExport');
const reviewRange = reviewExport.elements.range;
const previousRange = reviewRange.querySelector('option[value=previous]');
let reviewTimeline = null;
let previousReviewEnd = null;

function reviewStorageKey(timeline) {
  return `projectsim.review.end.${timeline}`;
}

function setReviewTimeline(timeline) {
  if (timeline === reviewTimeline) return;
  reviewTimeline = timeline;
  previousReviewEnd = null;
  if (timeline) {
    try {
      const end = localStorage.getItem(reviewStorageKey(timeline));
      if (end?.trim() && Number.isFinite(Number(end)) && Number(end) >= 0) previousReviewEnd = end;
    } catch { /* The browser may block storage. */ }
  }
  previousRange.disabled = previousReviewEnd === null;
  if (previousRange.disabled && reviewRange.value === 'previous') reviewRange.value = '7';
  invalidateReviewExport();
}

reviewRange.addEventListener('change', () => {
  const custom = reviewRange.value === 'custom';
  reviewExport.querySelector('[data-custom-range]').hidden = !custom;
  reviewExport.elements.from.disabled = !custom;
  reviewExport.elements.to.disabled = !custom;
});
const invalidateReviewExport = bindExport(reviewExport, fields => {
  const parameters = exportBounds(fields);
  const sections = fields.getAll('sections');
  if (!sections.length) throw Error('Select at least one section to export.');
  const range = fields.get('range');
  if (range === 'previous') {
    if (previousReviewEnd === null || Number(previousReviewEnd) >= state.simulatedSeconds)
      throw Error('Wait until simulated time advances past the previous review.');
    parameters.set('range', 'custom');
    parameters.set('from', previousReviewEnd);
  } else {
    parameters.set('range', range);
  }
  parameters.set('sections', sections.join(','));
  parameters.set('detailed', String(fields.has('detailed')));
  return parameters;
}, {
  onDownload(headers) {
    const end = headers.get('X-Review-End');
    if (!reviewTimeline || !end?.trim() || !Number.isFinite(Number(end)) || Number(end) < 0) return;
    previousReviewEnd = end;
    previousRange.disabled = false;
    try { localStorage.setItem(reviewStorageKey(reviewTimeline), end); }
    catch { /* Keep the end available while this page is open. */ }
  }
});

const speciesColors = ['#d1813c', '#487eb0', '#9d639c', '#6f8b3c'];
const foodColors = { Apple: '#4d814b', Berry: '#8c5c9e', Meat: '#ad6654', RootVegetable: '#bb965c' };
const foodNames = { Apple: 'Apples', Berry: 'Berries', Meat: 'Meat', Wood: 'Wood', Stone: 'Stone', StoneAxe: 'Stone axe', RootVegetable: 'Root vegetables', RootVegetableSeed: 'Root vegetable seeds' };
const containerNames = { Storage: 'Shared storage', MaterialStorage: 'Material storage', DroppedResources: 'Dropped resources' };
const sourceNames = { AppleTree: 'Apple tree', BerryBush: 'Berry bush', Carcass: 'Carcass' };
const perceptionFields = [['plantFood', 'Plant food'], ['sameSpecies', 'Same species'], ['predators', 'Predators'], ['prey', 'Living prey'], ['carcasses', 'Carcasses']];
const spawnerColor = '#185d64';
const form = $('configForm');
let state = null;
let presets = null;
let selected = '';
let busy = false;
const worldMap = new WorldMap($('worldCanvas'), { drawOverlays: drawWorldOverlays });
let draft = null;
let networkFailed = false;
let biographyRequest = 0;
let registryRequest = 0;
let registryBefore = null;

const worldFields = [
  ['seed', 'Seed', -2147483648, 2147483647, true],
  ['width', 'Width (m)', 1, 10000],
  ['height', 'Height (m)', 1, 10000],
  ['tickSeconds', 'Seconds per tick', .001, 60],
  ['populationLimit', 'Living population safety limit', 1, 10000, true],
  ['individualVariation', 'Individual variation (0 disables)', 0, .5],
  ['historyIntervalSeconds', 'History sampling (sim s)', .001, 1000000],
  ['historyCapacity', 'History sample limit', 2, 10000, true],
  ['waitDurationSeconds', 'Wait duration (sim s)', .001, 1000000],
  ['decisionLatencySeconds', 'Scheduled latency (sim s)', 0, 1000000],
  ['demoDecisionDelaySeconds', 'Demo computation delay (wall s)', 0, 120],
  ['decisionTimeoutWallSeconds', 'Decision timeout (wall s)', .001, 300]
];
const speciesFields = [
  ['initialPopulation', 'Initial population', 0, 10000, true],
  ['movementSpeed', 'Base movement speed (m/s)', 0, 10000],
  ['basalEnergyPerSecond', 'Basal energy per second', 0, 1000000],
  ['movementEnergyPerMeter', 'Base movement energy per meter', 0, 1000000],
  ['maxSatiety', 'Maximum satiety', .001, 1000000],
  ['initialSatiety', 'Initial satiety', 0, 1000000],
  ['hungerThreshold', 'Hunger threshold', 0, 1000000],
  ['minimumReproductiveAgeSeconds', 'Reproductive age (sim s)', 0, 1000000],
  ['reproductionCooldownSeconds', 'Reproduction cooldown (sim s)', .001, 1000000],
  ['reproductionSatietyThreshold', 'Reproduction satiety threshold', 0, 1000000],
  ['reproductionEnergyCost', 'Reproduction energy cost', 0, 1000000],
  ['offspringInitialSatiety', 'Offspring initial satiety', .001, 1000000],
  ['maximumLifespanSeconds', 'Maximum lifespan (sim s)', .001, 1000000],
  ['decisionIntervalSeconds', 'Decision interval (sim s)', .001, 1000000]
];
const hydrationFields = [
  ['maxHydration', 'Maximum hydration', .001, 1000000],
  ['initialHydration', 'Initial hydration', .001, 1000000],
  ['offspringInitialHydration', 'Offspring initial hydration', .001, 1000000],
  ['basalWaterPerSecond', 'Basal water per second', 0, 1000000],
  ['waterPerMeter', 'Base movement water per meter', 0, 1000000],
  ['thirstThreshold', 'Thirst threshold', 0, 1000000],
  ['detectionRange', 'Water detection range (m)', 0, 10000]
];
const movementModes = ['Socialize', 'Wander', 'Forage', 'Run', 'Flee'];
const sourceFields = [
  ['initialFood', 'Initial food units', 0, 100000, true],
  ['capacity', 'Maximum food units', 1, 100000, true],
  ['productionIntervalSeconds', 'Production interval (sim s)', .001, 1000000],
  ['productionVariationSeconds', 'Production variation (sim s)', 0, 1000000],
  ['energyPerUnit', 'Energy per food unit', 0, 1000000],
  ['hydrationPerUnit', 'Hydration per food unit', 0, 1000000],
  ['consumptionDurationSeconds', 'Consumption duration (sim s)', 0, 1000000],
  ['interactionRange', 'Interaction range (m)', 0, 10000]
];
const behaviorFields = [
  ['restWeight', 'Rest relative weight', 0, 1000000],
  ['wanderWeight', 'Wander relative weight', 0, 1000000],
  ['socializeWeight', 'Socialize relative weight', 0, 1000000],
  ['minRestSeconds', 'Minimum rest duration (sim s)', .001, 1000000],
  ['maxRestSeconds', 'Maximum rest duration (sim s)', .001, 1000000],
  ['minWanderDistance', 'Minimum wander distance (m)', 0, 10000],
  ['maxWanderDistance', 'Maximum wander distance (m)', 0, 10000],
  ['fleeDistance', 'Desired escape distance (m)', .001, 10000],
  ['minFleeSeconds', 'Minimum fleeing duration (sim s)', 0, 1000000],
  ['fleeAngleVariationDegrees', 'Flee heading variation (degrees)', 0, 180],
  ['minSearchLegDistance', 'Minimum search leg distance (m)', .001, 10000],
  ['maxSearchLegDistance', 'Maximum search leg distance (m)', .001, 10000],
  ['searchAngleVariationDegrees', 'Search heading variation (degrees)', 0, 180],
  ['minSocializeSeconds', 'Minimum socialize duration (sim s)', .001, 1000000],
  ['maxSocializeSeconds', 'Maximum socialize duration (sim s)', .001, 1000000],
  ['maxSocialNeighbors', 'Maximum social neighbors', 1, 10000, true],
  ['maxSocialDistance', 'Maximum social distance (m)', .001, 10000],
  ['desiredSocialProximity', 'Desired social proximity (m)', 0, 10000]
];

function clone(value) {
  return structuredClone(value);
}
function format(value, digits = 1) {
  return value == null || !Number.isFinite(Number(value)) ? '—' : Number(value).toFixed(digits);
}
function inventoryContents(inventory) {
  return Object.entries(inventory.quantities).map(([type, quantity]) => `${foodNames[type] ?? type} ${quantity}`).join(', ') || 'Empty';
}
function isMaterialStorage(container) {
  return container.kind === 'MaterialStorage' || container.kind === 'Storage' && container.inventory.acceptedTypes.includes('Wood');
}
function containerName(container) {
  return isMaterialStorage(container) ? 'Material storage' : containerNames[container.kind] ?? container.kind;
}
function individualLabel(individual) {
  return `${individual.displayName ? individual.displayName + ' - ' : ''}${individual.species} - ${individual.id}`;
}
function materialContents(quantities) {
  return Object.entries(quantities ?? {}).map(([type, count]) => `${foodNames[type] ?? type} ${count}`).join(', ') || 'None';
}
function materialSourceName(source) {
  return source.resource === 'Wood' ? 'Wood tree' : source.resource === 'RootVegetableSeed' ? 'Wild root vegetable plant' : 'Stone deposit';
}
function settlementLabel(id) {
  const settlement = state.settlements?.find(item => item.id === id);
  return settlement ? `${settlement.name} (${id})` : id;
}
function builderCollections() {
  return { material: state?.builders?.sources, project: state?.builders?.projects, shelter: state?.builders?.shelters, plot: state?.agriculture?.plots, burrow: state?.burrows };
}
function experimentName(value) {
  return value === 'AppleWorld' ? 'Apple World' : 'Population Dynamics';
}
function speciesColor(name) {
  const index = state.config.species.findIndex(species => species.name === name);
  return speciesColors[Math.max(0, index) % speciesColors.length];
}
function showError(error) {
  $('errorMessage').textContent = error ? String(error.message || error) : '';
}
async function request(path, body) {
  const response = await fetch(path, {
    method: body === undefined ? 'GET' : 'POST',
    headers: body === undefined ? {} : { 'Content-Type': 'application/json' },
    body: body === undefined ? undefined : JSON.stringify(body)
  });
  const result = await response.json().catch(() => null);
  if (!response.ok || result === null) throw Error(result?.error || result?.detail || `Request failed (${response.status})`);
  return result;
}
async function refresh() {
  state = await request('/api/state');
  if (form.dataset.generation !== String(state.generation)) {
    selected = '';
    clearIndividualHistory();
    if (state.mode !== 'ForeverWorld') {
      presets ??= await request('/api/presets');
      draft = clone(state.config);
      $('experimentSelect').value = draft.experiment;
      populatePresets();
      renderConfig();
    }
    form.dataset.generation = state.generation;
  }
  render();
}
async function action(path, body) {
  if (busy) return;
  busy = true;
  setControls();
  try {
    await request(path, body);
    await refresh();
    showError(null);
  } catch (error) {
    showError(error);
  } finally {
    busy = false;
    setControls();
  }
}
function setControls() {
  for (const id of ['runButton', 'stepButton', 'resetButton', 'saveButton', 'speedInput', 'experimentSelect', 'presetSelect', 'applyButton']) {
    const control = $(id);
    if (control) control.disabled = busy || !state;
  }
}
$('runButton').onclick = () => action('/api/control', { command: state.isRunning || state.stepPending ? 'pause' : 'start' });
$('stepButton').onclick = () => action('/api/control', { command: 'step' });
$('resetButton').onclick = () => action('/api/reset', state.config);
$('saveButton').onclick = () => action('/api/save', {});
$('speedInput').onchange = () => {
  const speed = Number($('speedInput').value);
  if (!Number.isFinite(speed) || speed < .1 || speed > 100) {
    showError('Speed must be between 0.1× and 100× real time.');
    return;
  }
  action('/api/control', { command: 'speed', speed });
};
form.onsubmit = event => {
  event.preventDefault();
  if (state && form.reportValidity()) action('/api/reset', draft);
};
form.addEventListener('invalid', event => {
  let details = event.target.closest('details');
  while (details) {
    details.open = true;
    details = details.parentElement.closest('details');
  }
}, true);
form.oninput = () => {
  $('presetSelect').value = '';
  showError(null);
};
function populatePresets() {
  const select = $('presetSelect');
  select.replaceChildren(new Option('Custom configuration', ''));
  for (const [index, preset] of presets.entries()) {
    if (preset.config.experiment === $('experimentSelect').value) select.add(new Option(preset.name, String(index)));
  }
  const match = presets.findIndex(preset => JSON.stringify(preset.config) === JSON.stringify(draft));
  select.value = match < 0 ? '' : String(match);
}
$('experimentSelect').onchange = () => {
  const index = presets.findIndex(preset => preset.config.experiment === $('experimentSelect').value);
  if (index < 0) return;
  draft = clone(presets[index].config);
  populatePresets();
  $('presetSelect').value = String(index);
  renderConfig();
};
$('presetSelect').onchange = () => {
  const preset = presets[Number($('presetSelect').value)];
  if ($('presetSelect').value === '' || !preset) return;
  draft = clone(preset.config);
  renderConfig();
};
function group(title, open = false, key = title) {
  const details = document.createElement('details');
  details.className = 'config-group';
  details.dataset.key = key;
  details.open = open;
  const summary = document.createElement('summary');
  summary.textContent = title;
  const grid = document.createElement('div');
  grid.className = 'field-grid';
  details.append(summary, grid);
  return { details, grid };
}
function numberField(container, object, prefix, [key, label, min, max, integer], fallback) {
  const wrap = document.createElement('label');
  wrap.textContent = label;
  const input = document.createElement('input');
  input.type = 'number';
  input.name = prefix + key;
  input.min = min;
  input.max = max;
  input.step = integer ? '1' : 'any';
  input.required = true;
  input.value = object[key] ?? fallback;
  input.oninput = () => { object[key] = input.valueAsNumber; };
  wrap.append(input);
  container.append(wrap);
}
function selectField(container, object, prefix, key, label, options) {
  const wrap = document.createElement('label');
  wrap.textContent = label;
  const select = document.createElement('select');
  select.name = prefix + key;
  for (const value of options) select.add(new Option(value.replace(/([a-z])([A-Z])/g, '$1 $2'), value));
  select.value = object[key];
  select.onchange = () => { object[key] = select.value; $('presetSelect').value = ''; };
  wrap.append(select);
  container.append(wrap);
}
function renderConfig() {
  const openGroups = new Set([...form.querySelectorAll('details[open]')].map(details => details.dataset.key));
  form.replaceChildren();
  const world = group('World and decision timing', true);
  selectField(world.grid, draft, '', 'decisionPolicy', 'Decision timing policy', ['Synchronous', 'Scheduled', 'Asynchronous']);
  for (const field of worldFields) numberField(world.grid, draft, '', field);
  form.append(world.details);
  for (const [index, species] of draft.species.entries()) {
    const section = group(species.name);
    const prefix = `species.${index}.`;
    const nameLabel = document.createElement('label');
    nameLabel.textContent = 'Species name';
    nameLabel.className = 'full';
    const input = document.createElement('input');
    input.name = prefix + 'name';
    input.value = species.name;
    input.required = true;
    input.maxLength = 80;
    input.oninput = () => { species.name = input.value; section.details.querySelector('summary').textContent = input.value || 'Species'; };
    nameLabel.append(input);
    section.grid.append(nameLabel);
    for (const field of speciesFields) numberField(section.grid, species, prefix, field);
    if (species.hydration) {
      const hydration = group('Hydration', false, `hydration-${index}`);
      for (const field of hydrationFields) numberField(hydration.grid, species.hydration, prefix + 'hydration.', field);
      hydration.details.classList.add('full');
      section.grid.append(hydration.details);
    }
    if (species.endurance) {
      const endurance = group('Endurance', false, `endurance-${index}`);
      for (const field of [
        ['maximum', 'Maximum endurance', .001, 1000000],
        ['sprintCostPerSecond', 'Sprint cost per simulated second', .001, 1000000],
        ['restRecoveryPerSecond', 'Rest recovery per simulated second', .001, 1000000],
        ['resumeSprintFraction', 'Reserve fraction needed to resume sprinting', .001, 1]
      ]) numberField(endurance.grid, species.endurance, prefix + 'endurance.', field);
      endurance.details.classList.add('full');
      section.grid.append(endurance.details);
    }
    if (species.human) {
      const human = group('Human resources', false, `human-${index}`);
      for (const field of [
        ['inventoryCapacity', 'Personal inventory capacity', 1, 100000, true],
        ['desiredFoodReserve', 'Desired personal food reserve', 0, 100000, true],
        ['sharedStorageTarget', 'Shared storage target', 0, 100000, true],
        ['gatherDurationSeconds', 'Gather duration (sim s)', .001, 1000000]
      ]) numberField(human.grid, species.human, prefix + 'human.', field);
      human.details.classList.add('full');
      section.grid.append(human.details);
    }
    const behavior = group('Spontaneous behavior', false, `behavior-${index}`);
    for (const field of behaviorFields) numberField(behavior.grid, species.behavior, prefix + 'behavior.', field);
    if (species.behavior.wanderExcursion) {
      for (const field of [
        ['minLegDistance', 'Minimum excursion leg distance (m)', .001, 10000],
        ['maxLegDistance', 'Maximum excursion leg distance (m)', .001, 10000],
        ['minLegs', 'Minimum legs per excursion', 1, 10000, true],
        ['maxLegs', 'Maximum legs per excursion', 1, 10000, true]
      ]) numberField(behavior.grid, species.behavior.wanderExcursion, prefix + 'behavior.wanderExcursion.', field);
    }
    behavior.details.classList.add('full');
    section.grid.append(behavior.details);
    if (species.perception) {
      const perception = group('Perception distances', false, `perception-${index}`);
      for (const [key, label] of perceptionFields) numberField(perception.grid, species.perception, prefix + 'perception.', [key, `${label} detection (m)`, 0, 10000]);
      perception.details.classList.add('full');
      section.grid.append(perception.details);
    }
    if (species.predator) {
      const hunting = group('Hunting', false, `predator-${index}`);
      numberField(hunting.grid, species.predator, prefix + 'predator.',
        ['opportunisticScavengingThreshold', 'Opportunistic scavenging satiety threshold', 0, species.maxSatiety],
        species.hungerThreshold);
      for (const field of [
        ['increasedWanderingThreshold', 'Increased wandering satiety threshold', 0, 1000000],
        ['attackRange', 'Attack range (m)', 0, 10000],
        ['attackRecoverySeconds', 'Attack recovery (sim s)', 0, 1000000],
        ['attackSuccessProbability', 'Attack success probability', 0, 1]
      ]) numberField(hunting.grid, species.predator, prefix + 'predator.', field);
      hunting.details.classList.add('full');
      section.grid.append(hunting.details);
    }
    const movement = group('Movement modes', false, `movement-${index}`);
    for (const mode of movementModes) {
      const key = mode.toLowerCase();
      const multipliers = species.movementModes[key];
      const modePrefix = prefix + `movementModes.${key}.`;
      numberField(movement.grid, multipliers, modePrefix, ['speedMultiplier', `${mode} speed multiplier`, Number.MIN_VALUE, 100]);
      numberField(movement.grid, multipliers, modePrefix, ['energyCostPerMeterMultiplier', `${mode} energy per meter multiplier`, 0, 100]);
      numberField(movement.grid, multipliers, modePrefix, ['waterCostPerMeterMultiplier', `${mode} water per meter multiplier`, 0, 100], 1);
    }
    movement.details.classList.add('full');
    section.grid.append(movement.details);
    const reproduction = document.createElement('label');
    reproduction.className = 'checkbox-label full';
    const enabled = document.createElement('input');
    enabled.type = 'checkbox';
    enabled.name = prefix + 'reproductionEnabled';
    enabled.checked = species.reproductionEnabled;
    enabled.onchange = () => { species.reproductionEnabled = enabled.checked; };
    reproduction.append(enabled, document.createTextNode('Reproduction enabled'));
    section.grid.append(reproduction);
    for (const type of ['Apple', 'Berry', 'Meat', 'RootVegetable']) {
      const label = document.createElement('label');
      label.className = 'checkbox-label';
      const compatible = document.createElement('input');
      compatible.type = 'checkbox';
      compatible.name = prefix + 'compatibleFoodTypes.' + type;
      compatible.checked = species.compatibleFoodTypes.includes(type);
      compatible.onchange = () => {
        species.compatibleFoodTypes = ['Apple', 'Berry', 'Meat', 'RootVegetable'].filter(value => value === type ? compatible.checked : species.compatibleFoodTypes.includes(value));
      };
      label.append(compatible, document.createTextNode(`Can eat ${foodNames[type].toLowerCase()}`));
      section.grid.append(label);
    }
    form.append(section.details);
  }
  if (draft.carcass) {
    const carcass = group('Carcasses', false, 'carcass');
    for (const field of [
      ['meatUnits', 'Meat units per carcass', 1, 100000, true],
      ['decaySeconds', 'Decay lifetime (sim s)', .001, 1000000],
      ['energyPerUnit', 'Energy per meat unit', 0, 1000000],
      ['hydrationPerUnit', 'Hydration per meat unit', 0, 1000000],
      ['consumptionDurationSeconds', 'Consumption duration (sim s)', 0, 1000000],
      ['interactionRange', 'Interaction range (m)', 0, 10000]
    ]) numberField(carcass.grid, draft.carcass, 'carcass.', field);
    form.append(carcass.details);
  }
  const resources = group(`Food sources (${draft.sources.length})`, false, 'sources');
  resources.grid.className = '';
  for (const [index, source] of draft.sources.entries()) {
    const sourceSection = group(`${index + 1} · ${sourceNames[source.kind] ?? source.kind} at ${format(source.position.x)}, ${format(source.position.y)}`, false, `source-${index}`);
    const prefix = `sources.${index}.`;
    selectField(sourceSection.grid, source, prefix, 'kind', 'Source kind', ['AppleTree', 'BerryBush']);
    selectField(sourceSection.grid, source, prefix, 'foodType', 'Food type', ['Apple', 'Berry']);
    numberField(sourceSection.grid, source.position, prefix + 'position.', ['x', 'Position X (m)', 0, 10000]);
    numberField(sourceSection.grid, source.position, prefix + 'position.', ['y', 'Position Y (m)', 0, 10000]);
    for (const field of sourceFields) numberField(sourceSection.grid, source, prefix, field);
    const remove = document.createElement('button');
    remove.type = 'button';
    remove.className = 'remove-source full';
    remove.textContent = 'Remove source';
    remove.onclick = () => { draft.sources.splice(index, 1); renderConfig(); $('presetSelect').value = ''; };
    sourceSection.grid.append(remove);
    resources.grid.append(sourceSection.details);
  }
  const sourceActions = document.createElement('div');
  sourceActions.className = 'source-actions';
  for (const type of ['Apple', 'Berry']) {
    const add = document.createElement('button');
    add.type = 'button';
    add.textContent = type === 'Apple' ? '+ Apple tree' : '+ Berry bush';
    add.onclick = () => {
      draft.sources.push({
        kind: type === 'Apple' ? 'AppleTree' : 'BerryBush', foodType: type,
        position: { x: draft.width / 2, y: draft.height / 2 }, initialFood: 8, capacity: 12,
        productionIntervalSeconds: 3, productionVariationSeconds: .5,
        energyPerUnit: 24, hydrationPerUnit: type === 'Apple' ? 8 : 12, consumptionDurationSeconds: 1, interactionRange: 1
      });
      renderConfig();
      $('presetSelect').value = '';
    };
    sourceActions.append(add);
  }
  resources.grid.append(sourceActions);
  form.append(resources.details);
  if (draft.waterSources) {
    const waters = group(`Water sources (${draft.waterSources.length})`, false, 'waterSources');
    waters.grid.className = '';
    for (const [index, source] of draft.waterSources.entries()) {
      const section = group(`Water source at ${format(source.position.x)}, ${format(source.position.y)}`, false, `water-${index}`);
      const prefix = `waterSources.${index}.`;
      numberField(section.grid, source.position, prefix + 'position.', ['x', 'Position X (m)', 0, draft.width]);
      numberField(section.grid, source.position, prefix + 'position.', ['y', 'Position Y (m)', 0, draft.height]);
      for (const field of [
        ['interactionRange', 'Interaction range (m)', 0, 10000],
        ['hydrationPerDrink', 'Hydration per drink', .001, 1000000],
        ['drinkingDurationSeconds', 'Drinking duration (sim s)', .001, 1000000]
      ]) numberField(section.grid, source, prefix, field);
      waters.grid.append(section.details);
    }
    form.append(waters.details);
  }
  if (draft.storages?.length) {
    const storages = group(`Shared storage (${draft.storages.length})`, false, 'storages');
    storages.grid.className = '';
    for (const [index, storage] of draft.storages.entries()) {
      const section = group(`Storage at ${format(storage.position.x)}, ${format(storage.position.y)}`, false, `storage-${index}`);
      const prefix = `storages.${index}.`;
      numberField(section.grid, storage.position, prefix + 'position.', ['x', 'Position X (m)', 0, draft.width]);
      numberField(section.grid, storage.position, prefix + 'position.', ['y', 'Position Y (m)', 0, draft.height]);
      numberField(section.grid, storage, prefix, ['capacity', 'Inventory capacity', 1, 100000, true]);
      numberField(section.grid, storage, prefix, ['interactionRange', 'Interaction range (m)', 0, 10000]);
      for (const type of ['Apple', 'Berry', 'Meat', 'RootVegetable', 'Wood', 'Stone', 'StoneAxe', 'RootVegetableSeed']) {
        const label = document.createElement('label');
        label.className = 'checkbox-label';
        const accepted = document.createElement('input');
        accepted.type = 'checkbox';
        accepted.name = prefix + 'acceptedTypes.' + type;
        accepted.checked = storage.acceptedTypes.includes(type);
        accepted.onchange = () => {
          storage.acceptedTypes = ['Apple', 'Berry', 'Meat', 'RootVegetable', 'Wood', 'Stone', 'StoneAxe', 'RootVegetableSeed'].filter(value => value === type ? accepted.checked : storage.acceptedTypes.includes(value));
        };
        label.append(accepted, document.createTextNode(`Accept ${foodNames[type].toLowerCase()}`));
        section.grid.append(label);
      }
      storages.grid.append(section.details);
    }
    form.append(storages.details);
  }
  const note = document.createElement('p');
  note.className = 'hint';
  note.textContent = 'Durations use simulated seconds unless labelled wall time. Reproduction cost must cover offspring satiety. Individual variation applies to speed, basal consumption and lifespan.';
  const apply = document.createElement('button');
  apply.type = 'submit';
  apply.id = 'applyButton';
  apply.className = 'primary';
  apply.textContent = 'Apply configuration & reset';
  form.append(note, apply);
  for (const details of form.querySelectorAll('details')) {
    if (openGroups.has(details.dataset.key)) details.open = true;
  }
  setControls();
}

$('entitySelect').onchange = () => {
  selected = $('entitySelect').value;
  renderInspector();
  worldMap.invalidate();
};
function legend(containerId, entries) {
  const container = $(containerId);
  container.replaceChildren();
  for (const entry of entries) {
    const span = document.createElement('span');
    const swatch = document.createElement(entry.sprite ? 'img' : 'i');
    if (entry.sprite) {
      swatch.src = spriteUrl(entry.sprite);
      swatch.alt = '';
      if (entry.className) swatch.className = entry.className;
    } else {
      swatch.style.background = entry.color;
    }
    span.append(swatch, document.createTextNode(entry.label));
    container.append(span);
  }
}
function localDate(value) {
  return value == null ? '—' : new Date(value).toLocaleString();
}
function renderWorldDetails(world) {
  $('worldId').textContent = world.id;
  $('worldTimelineId').textContent = world.historyTimelineId;
  $('worldVersion').textContent = world.applicationVersion;
  $('worldCreated').textContent = localDate(world.createdAtUtc);
  $('worldLatestSave').textContent = localDate(world.latestSaveAtUtc);
  const status = $('worldSaveStatus');
  if (status.textContent !== world.saveStatus) status.textContent = world.saveStatus;
  $('worldSaveInterval').textContent = `${world.saveIntervalSeconds} wall s`;
  const error = $('worldSaveError');
  if (error.textContent !== (world.saveError ?? '')) error.textContent = world.saveError ?? '';
  error.hidden = !world.saveError;
}
function renderWorldHistory(world) {
  $('worldHistoryNote').textContent = `Metrics recorded every ${world.metricsIntervalSeconds} simulated seconds.`;
  const list = $('worldEventList');
  const signature = JSON.stringify(world.history);
  if (list.dataset.events === signature) return;
  list.dataset.events = signature;
  list.replaceChildren();
  for (const event of [...world.history].reverse()) {
    const item = document.createElement('li');
    const title = document.createElement('strong');
    title.className = 'world-event-title';
    title.textContent = event.type.replace(/([a-z])([A-Z])/g, (_, left, right) => left + ' ' + right.toLowerCase());
    const time = document.createElement('time');
    time.dateTime = event.atUtc;
    time.textContent = `${localDate(event.atUtc)} · ${format(event.simulatedSeconds)} sim s · Tick ${event.tick}`;
    item.append(title, time);
    if (event.description) {
      const description = document.createElement('span');
      description.className = 'world-event-description';
      description.textContent = event.description;
      item.append(description);
    }
    list.append(item);
  }
  if (!list.children.length) {
    const item = document.createElement('li');
    item.textContent = 'No significant events recorded yet.';
    list.append(item);
  }
}
function render() {
  const forever = state.mode === 'ForeverWorld';
  const world = state.world;
  const spawners = state.spawners ?? [];
  const title = forever ? world.name : experimentName(state.config.experiment);
  const experimentNumber = state.config.experiment === 'AppleWorld' ? '001' : '002';
  document.body.classList.toggle('forever-world', forever);
  $('experimentTitle').textContent = title;
  $('experimentSubtitle').textContent = forever ? 'ProjectSim · Persistent world' : `ProjectSim Lab · Experiment ${experimentNumber}`;
  document.title = title + (forever ? ' · ProjectSim' : ' · ProjectSim Lab');
  for (const id of ['stepButton', 'resetButton', 'experimentSetup']) $(id).hidden = forever;
  for (const id of ['saveButton', 'worldDetails', 'worldHistory', 'chronicleLink', 'reviewExportPanel']) $(id).hidden = !forever;
  setReviewTimeline(forever ? world.historyTimelineId : null);
  $('recentEventsTitle').textContent = forever ? 'Recent simulation diagnostics' : 'Recent events';
  if (forever) {
    renderWorldDetails(world);
    renderWorldHistory(world);
  }
  $('timeLabel').textContent = forever ? 'World age' : 'Simulated time';
  $('timeValue').textContent = `${format(state.simulatedSeconds)} s`;
  $('tickValue').textContent = `Tick ${state.tick}`;
  $('worldTime').textContent = worldTimeLabel(state.worldTime);
  $('livingValue').textContent = state.livingAnimals;
  const populations = state.species ?? state.config.species.map(species => ({
    name: species.name,
    living: state.animals.filter(animal => animal.isAlive && animal.species === species.name).length
  }));
  $('speciesValue').textContent = populations.map(species => `${species.name} ${species.living}`).join(' · ');
  const showSpawnCounts = forever || spawners.length > 0;
  $('vitalLabel').textContent = showSpawnCounts ? 'Natural births / spawned / deaths' : 'Births / deaths';
  $('vitalValue').textContent = [state.births ?? 0, ...(showSpawnCounts ? [state.spawned ?? 0] : []), state.deadAnimals].join(' / ');
  $('deadValue').textContent = `${state.dehydrationDeaths ?? 0} dehydration \u00b7 ${state.starvationDeaths ?? 0} starvation · ${state.oldAgeDeaths ?? 0} old age \u00b7 ${state.predationDeaths ?? 0} predation`;
  const cultivatedFood = (state.agriculture?.plots ?? []).reduce((total, plot) => total + plot.remainingFood, 0);
  $('foodValue').textContent = state.sources.reduce((total, source) => total + source.food, 0) + cultivatedFood;
  $('foodTypesValue').textContent = ['Apple', 'Berry', 'Meat', ...(state.agriculture ? ['RootVegetable'] : [])].map(type => `${type === 'RootVegetable' ? cultivatedFood : state.sources.filter(source => source.foodType === type).reduce((total, source) => total + source.food, 0)} ${foodNames[type].toLowerCase()}`).join(' \u00b7 ');
  const cropProduction = $('cropProductionValue');
  cropProduction.hidden = !state.agriculture || !state.agricultureTotals;
  if (!cropProduction.hidden) {
    const { foodProduced, foodHarvested } = state.agricultureTotals;
    cropProduction.textContent = `${foodProduced} root vegetables produced · ${foodHarvested} harvested since records began`;
  }
  $('statusBadge').textContent = state.executionState === 'WaitingForDecisions'
    ? (forever ? 'Running · waiting for decisions' : 'Waiting for decisions')
    : state.executionState;
  $('runButton').textContent = state.isRunning || state.stepPending ? 'Pause' : (forever ? 'Resume' : 'Start');
  $('executionNote').textContent = state.isWaitingForDecisions
    ? `Playback ${format(state.speed)}× real time. Waiting at ${format(state.simulatedSeconds, 2)} simulated seconds for required decision results.`
    : `Playback ${format(state.speed)}× real time. One tick advances ${format(state.config.tickSeconds, 3)} simulated seconds.${state.stepPending ? ' Single step pending.' : ''}`;
  const reached = state.populationLimitReached;
  $('limitMessage').hidden = !reached;
  $('limitMessage').textContent = `The population safety limit of ${state.config.populationLimit} living animals has been reached. New animals are blocked while the limit is full.`;
  if (document.activeElement !== $('speedInput')) $('speedInput').value = state.speed;
  const selector = $('entitySelect');
  const signature = `${Object.values(builderCollections()).flatMap(items => (items ?? []).map(item => item.id)).join(',')}|${state.generation}|${(state.settlements ?? []).map(settlement => `${settlement.id}:${settlement.name}`).join(',')}|${(state.containers ?? []).map(container => container.id).join(',')}|${(state.waterSources ?? []).map(source => source.id).join(',')}|${state.sources.map(source => source.id).join(',')}|${spawners.map(spawner => spawner.id).join(',')}|${state.animals.filter(animal => animal.isAlive).map(animal => animal.id).join(',')}`;
  if (selector.dataset.entities !== signature) {
    selector.replaceChildren(new Option('Select an entity', ''));
    for (const settlement of state.settlements ?? []) selector.add(new Option(settlement.name, `settlement:${settlement.id}`));
    for (const source of state.builders?.sources ?? []) selector.add(new Option(`${materialSourceName(source)} ${source.id}`, `material:${source.id}`));
    for (const project of state.builders?.projects ?? []) selector.add(new Option(`${project.result} construction ${project.id}`, `project:${project.id}`));
    for (const plot of state.agriculture?.plots ?? []) selector.add(new Option(`Farm plot ${plot.id}`, `plot:${plot.id}`));
    for (const shelter of state.builders?.shelters ?? []) selector.add(new Option(`Shelter ${shelter.id}`, `shelter:${shelter.id}`));
    for (const source of state.sources) selector.add(new Option(`${sourceNames[source.kind] ?? source.kind} ${source.id}`, `source:${source.id}`));
    for (const burrow of state.burrows ?? []) selector.add(new Option(`Burrow ${burrow.id}`, `burrow:${burrow.id}`));
    for (const source of state.waterSources ?? []) selector.add(new Option(`${source.settlementId == null ? 'Water source' : 'Well'} ${source.id}`, `water:${source.id}`));
    for (const container of state.containers ?? []) selector.add(new Option(`${containerName(container)} ${container.id}`, `container:${container.id}`));
    for (const spawner of spawners) selector.add(new Option(`${spawner.species} · Spawner ${spawner.id}`, `spawner:${spawner.id}`));
    for (const animal of state.animals.filter(animal => animal.isAlive)) selector.add(new Option(individualLabel(animal), `animal:${animal.id}`));
    selector.dataset.entities = signature;
  }
  const animalsById = new Map(state.animals.map(animal => [String(animal.id), animal]));
  for (const option of selector.options) {
    if (!option.value.startsWith('animal:')) continue;
    const animal = animalsById.get(option.value.slice(7));
    if (animal) option.textContent = individualLabel(animal);
  }
  selector.value = selected;
  if (selector.value !== selected) selected = '';
  const living = state.animals.filter(animal => animal.isAlive);
  const counts = new Map();
  const behaviorCounts = new Map();
  for (const animal of living) counts.set(animal.activity, (counts.get(animal.activity) || 0) + 1);
  for (const animal of living) behaviorCounts.set(animal.behavior ?? 'None', (behaviorCounts.get(animal.behavior ?? 'None') || 0) + 1);
  const behaviorSummary = document.createElement('div');
  behaviorSummary.textContent = 'Behavior — ' + [...behaviorCounts].map(([behavior, count]) => `${count} ${behavior}`).join(' · ');
  const activitySummary = document.createElement('div');
  activitySummary.textContent = 'Activity — ' + [...counts].map(([activity, count]) => `${count} ${activity}`).join(' · ');
  $('animalStatus').replaceChildren(behaviorSummary, activitySummary);
  legend('worldLegend', [
    { label: 'Apple tree', sprite: sourceSprite('AppleTree') }, { label: 'Berry bush', sprite: sourceSprite('BerryBush') },
    { label: 'Carcass', sprite: sourceSprite('Carcass') },
    ...state.config.species.map((species, index) => ({ label: species.name, sprite: speciesSprite(species.name, index) })),
    ...(spawners.length ? [{ label: 'Spawner', sprite: 'spawner' }] : []),
    { label: 'Water source', sprite: 'water' },
    ...((state.waterSources ?? []).some(source => source.settlementId != null) ||
      (state.builders?.projects ?? []).some(project => project.result === 'Well') ? [{ label: 'Well', sprite: 'well' }] : []),
    ...((state.burrows?.length ?? 0) ? [{ label: 'Burrow (occupants at entrance)', sprite: 'burrow' }] : []),
    ...(living.some(animal => animal.maxEndurance > 0) ? [
      { label: 'Endurance', color: '#b5b477' },
      { label: 'Exhausted', color: '#a84a30' }
    ] : []),
    ...((state.builders?.sources ?? []).some(source => source.resource === 'Wood') ? [{ label: 'Wood tree', sprite: 'wood' }] : []),
    ...((state.builders?.sources ?? []).some(source => source.resource === 'Stone') ? [{ label: 'Stone deposit', sprite: 'stone' }] : []),
    ...((state.builders?.sources ?? []).some(source => source.resource === 'RootVegetableSeed') ? [{ label: 'Wild root vegetable plant', sprite: 'wild-seeds' }] : []),
    ...((state.agriculture?.plots?.length ?? 0) ? [{ label: 'Farm plot', sprite: 'farm-growing' }, { label: 'Mature crop', sprite: 'farm-mature' }] : []),
    ...((state.builders?.projects?.length ?? 0) ? [{ label: 'Construction', sprite: 'construction' }] : []),
    ...((state.builders?.shelters?.length ?? 0) ? [{ label: 'Shelter (occupants at entrance)', sprite: 'shelter' }] : []),
    ...((state.containers ?? []).some(isMaterialStorage) ? [{ label: 'Material storage', sprite: 'materials' }] : []),
    ...((state.containers ?? []).some(container => container.kind === 'Storage' && !isMaterialStorage(container)) ? [{ label: 'Shared storage', sprite: 'storage' }] : []),
    ...((state.containers ?? []).some(container => container.kind === 'DroppedResources') ? [{ label: 'Dropped resources', sprite: 'dropped' }] : [])
  ]);
  renderInspector();
  $('worldCanvas').setAttribute('aria-label', `World map, ${state.config.width} by ${state.config.height} meters. Click an entity or use the entity selector to inspect it.`);
  worldMap.update(state);
  drawCharts();
  renderEvents();
  setControls();
}
function renderInspector() {
  const [kind, id] = selected.split(':');
  const collection = { ...builderCollections(), settlement: state?.settlements, container: state?.containers, source: state?.sources, water: state?.waterSources, spawner: state?.spawners, animal: state?.animals?.filter(animal => animal.isAlive) }[kind];
  const entity = collection?.find(item => String(item.id) === id);
  const panel = $('inspector');
  panel.replaceChildren();
  if (!entity) {
    panel.textContent = 'Click an entity on the map or choose one above.';
    return;
  }
  const title = document.createElement('h2');
  title.textContent = kind === 'source'
    ? `${sourceNames[entity.kind] ?? entity.kind} ${entity.id}`
    : kind === 'container' ? `${containerName(entity)} ${entity.id}`
    : kind === 'material' ? `${materialSourceName(entity)} ${entity.id}`
    : kind === 'project' ? `${entity.result} construction ${entity.id}`
    : kind === 'shelter' ? `Shelter ${entity.id}`
    : kind === 'plot' ? `Farm plot ${entity.id}`
    : kind === 'burrow' ? `Burrow ${entity.id}`
    : kind === 'water' ? `${entity.settlementId == null ? 'Water source' : 'Well'} ${entity.id}`
    : kind === 'settlement' ? entity.name
    : kind === 'animal' ? individualLabel(entity) : `Spawner ${entity.id} - ${entity.species}`;
  panel.append(title);
  if (kind === 'animal' || kind === 'source' && entity.animalId != null) {
    const historyButton = document.createElement('button');
    historyButton.type = 'button';
    historyButton.className = 'individual-link';
    historyButton.textContent = kind === 'animal' ? 'Open individual history' : `Open history of individual ${entity.animalId}`;
    historyButton.onclick = () => openIndividual(kind === 'animal' ? entity.id : entity.animalId, true);
    panel.append(historyButton);
  }
  let rows;
  if (kind === 'settlement') {
    const associated = (entity.associatedEntityIds ?? []).map(id => {
      const container = state.containers?.find(item => item.id === id);
      return container ? `${containerName(container)} ${id}` : `Entity ${id}`;
    });
    rows = [
      ['Name', entity.name],
      ['Entity ID', entity.id],
      ['Position (m)', `${format(entity.position.x)}, ${format(entity.position.y)}`],
      ['Radius', `${format(entity.radius)} m`],
      ['Associated entities', associated.join(', ') || 'None'],
      ...((state.agriculture?.settlements ?? []).filter(farm => farm.id === entity.id && farm.targetPlots != null)
        .map(farm => ['Planned / target farm plots', `${farm.plannedPlots} / ${farm.targetPlots}`])),
      ['Living inhabitants', `${entity.inhabitantIds.length} (${entity.inhabitantIds.join(', ') || 'None'})`],
      ['Inhabitants currently within settlement', `${entity.inhabitantsAtHomeIds.length} (${entity.inhabitantsAtHomeIds.join(', ') || 'None'})`]
    ];
  } else if (kind === 'material') {
    rows = [
      ['Resource', entity.resource],
      ['Position (m)', `${format(entity.position.x)}, ${format(entity.position.y)}`],
      ['Available quantity / capacity', `${entity.available} / ${entity.capacity}`],
      ['Gather duration', `${format(entity.gatherDurationSeconds)} sim s`],
      ['Replenishment', entity.replenishmentSeconds == null ? 'Finite reserve' : `1 unit / ${format(entity.replenishmentSeconds)} sim s`],
      ['Next replenishment', entity.nextReplenishmentAt == null ? 'None' : `${format(entity.nextReplenishmentAt)} sim s`],
      ['Interaction range', `${format(entity.interactionRange)} m`]
    ];
  } else if (kind === 'project') {
    rows = [
      ['Result', entity.result === 'FarmPlot' ? 'Farm plot' : entity.result],
      ['Settlement', settlementLabel(entity.settlementId)],
      ['Position (m)', `${format(entity.position.x)}, ${format(entity.position.y)}`],
      ['Required materials', materialContents(entity.requiredMaterials)],
      ['Delivered materials', materialContents(entity.deliveredMaterials)],
      ['Remaining materials', materialContents(Object.fromEntries(Object.entries(entity.requiredMaterials).map(([resource, count]) => [resource, count - (entity.deliveredMaterials[resource] ?? 0)])))],
      ['Required work', `${format(entity.requiredWorkSeconds)} sim s`],
      ['Completed work', `${format(entity.completedWorkSeconds)} sim s`],
      ['Remaining work', `${format(Math.max(0, entity.requiredWorkSeconds - entity.completedWorkSeconds))} sim s`]
    ];
  } else if (kind === 'plot') {
    rows = [
      ['Settlement', settlementLabel(entity.settlementId)],
      ['Position (m)', `${format(entity.position.x)}, ${format(entity.position.y)}`],
      ['Dimensions', `${format(entity.size ?? 2)} x ${format(entity.size ?? 2)} m`],
      ['Crop', entity.cropType === 'RootVegetable' ? 'Root vegetables' : entity.cropType],
      ['Plot state', { Prepared: 'Prepared', Growing: 'Growing', ReadyToHarvest: 'Ready to harvest' }[entity.state] ?? entity.state],
      ['Sown at', entity.sownAt == null ? 'Awaiting sowing' : `${format(entity.sownAt)} sim s`],
      ['Elapsed growth', `${format(entity.elapsedGrowthSeconds ?? 0)} sim s`],
      ['Growth progress', `${format(100 * (entity.growthProgress ?? 0))}%`],
      ['Time until maturity', entity.state === 'Prepared' ? 'Awaiting sowing' : `${format(entity.secondsUntilMaturity ?? 0)} sim s`],
      ...(entity.foodYield == null ? [] : [['Crop yield when fully grown', entity.foodYield]]),
      ['Remaining harvestable food', entity.remainingFood],
      ['Remaining harvestable seeds', entity.remainingSeeds],
      ['Sowing reservation', entity.sowingReserved ? 'In progress' : 'Available'],
      ['Interaction range', `${format(entity.interactionRange)} m`]
    ];
  } else if (kind === 'shelter') {
    rows = [
      ['Settlement', settlementLabel(entity.settlementId)],
      ['Position (m)', `${format(entity.position.x)}, ${format(entity.position.y)}`],
      ['Occupancy / capacity', `${entity.occupantIds.length} / ${entity.capacity}`],
      ['Occupants', entity.occupantIds.map(id => {
        const person = state.animals.find(item => item.id === id);
        return person ? individualLabel(person) : String(id);
      }).join(', ') || 'Empty'],
      ['Resting benefit', '0.5x basal energy and water consumption while resting inside']
    ];
  } else if (kind === 'burrow') {
    const occupants = entity.occupantIds ?? [];
    rows = [
      ['Position (m)', `${format(entity.position.x)}, ${format(entity.position.y)}`],
      ['Occupancy / capacity', `${occupants.length} / ${entity.capacity}`],
      ['Occupants', occupants.join(', ') || 'Empty'],
      ['Discovery radius', `${format(entity.detectionRange)} m`],
      ['Entry radius', `${format(entity.interactionRange)} m`],
      ['Escape attempts', entity.totals?.attempts],
      ['Entries / exits', `${entity.totals?.entries ?? 0} / ${entity.totals?.exits ?? 0}`],
      ['Total occupied time', duration(entity.totals?.occupiedSeconds ?? 0)]
    ];
  } else if (kind === 'container') {
    rows = [
      ['Position (m)', `${format(entity.position.x)}, ${format(entity.position.y)}`],
      ['Inventory contents', inventoryContents(entity.inventory)],
      ['Occupied / capacity', `${entity.inventory.occupied} / ${entity.inventory.capacity}`],
      ['Available capacity', entity.inventory.available],
      ['Accepted resources', entity.inventory.acceptedTypes.join(', ')],
      ['Interaction range', `${format(entity.interactionRange)} m`]
    ];
  } else if (kind === 'source') {
    rows = [
      ['Position (m)', `${format(entity.x)}, ${format(entity.y)}`],
      ['Food type', entity.foodType], [entity.kind === 'Carcass' ? 'Available meat' : 'Available food', `${entity.food} / ${entity.capacity}`],
      ...(entity.kind === 'Carcass'
        ? [['Decay remaining', `${format(Math.max(0, entity.expiresAt - state.simulatedSeconds), 2)} sim s`]]
        : [['Next production', `${format(entity.nextProductionAt, 2)} sim s`]]),
      ...(entity.kind === 'Carcass' ? [
        ['Animal identity', entity.animalId ?? 'Unknown'],
        ['Species', entity.species ?? 'Unknown'],
        ['Cause of death', entity.deathCause ?? 'Unknown']
      ] : []),
      ['Energy per unit', format(entity.energyPerUnit)],
      ['Hydration per unit', format(entity.hydrationPerUnit)],
      ['Consumption duration', `${format(entity.consumptionDurationSeconds)} sim s`],
      ['Interaction range', `${format(entity.interactionRange)} m`]
    ];
  } else if (kind === 'water') {
    const usage = state.builderTotals?.waterBySource?.[entity.id];
    rows = [
      ['Position (m)', `${format(entity.x)}, ${format(entity.y)}`],
      ...(entity.settlementId == null ? [] : [['Settlement', settlementLabel(entity.settlementId)]]),
      ['Water supply', 'Unlimited'],
      ...(usage ? [
        ['Recorded drinks', usage.drinks],
        ['Recorded hydration received', format(usage.hydrationReceived)]
      ] : []),
      ['Hydration per drink', format(entity.hydrationPerDrink)],
      ['Drinking duration', `${format(entity.drinkingDurationSeconds)} sim s`],
      ['Interaction range', `${format(entity.interactionRange)} m`]
    ];
  } else if (kind === 'spawner') {
    const settings = spawnerSettings(entity);
    rows = [
      ['Status', entity.enabled ? 'Enabled' : 'Disabled'],
      ['Species', entity.species], ['Global living population', entity.livingPopulation],
      ['Minimum living population', entity.minimumPopulation],
      ['Position (m)', `${format(entity.x)}, ${format(entity.y)}`],
      ['Spawn radius', `${format(entity.spawnRadius)} m`],
      ['Spawn regions', settings?.regions?.length || 1],
      ...(settings?.predatorClearance > 0 ? [
        ['Predator clearance', `${format(settings.predatorClearance)} m`],
        ['Unsafe placement deferrals', entity.predatorDeferrals ?? 0]
      ] : []),
      ['Decision interval', `${format(entity.decisionIntervalSeconds)} sim s`],
      ['Next decision', entity.enabled ? `${format(entity.nextDecisionAt, 2)} sim s` : '—'],
      ['Decision pending', entity.decisionPending ? 'Yes' : 'No'],
      ['Activity', entity.activity ?? 'Idle'],
      ['Successful spawns', entity.totalSpawned],
      ['Spawn cooldown', `${format(entity.cooldownSeconds)} sim s`],
      ['Cooldown remaining', duration(Math.max(0, entity.nextSpawnAt - state.simulatedSeconds))],
      ['Restricted attempts', entity.cooldownRestrictions]
    ];
  } else {
    const activity = entity.currentActivity;
    const hydration = entity.hydrationSettings ?? state.config.species.find(item => item.name === entity.species)?.hydration;
    const species = state.config.species.find(item => item.name === entity.species);
    const reproduction = !entity.isAlive ? 'Dead' : !species.reproductionEnabled ? 'Disabled' : entity.reproductionEligible ? 'Eligible' : entity.reproductionCooldownRemaining > 0 ? `${format(entity.reproductionCooldownRemaining)} sim s until age / cooldown requirement` : 'Satiety requirement unmet';
    rows = [
      ...(entity.displayName ? [['Name', entity.displayName]] : []),
      ['Entity ID', entity.id],
      ['Species', entity.species], ['Status', entity.isAlive ? 'Alive' : 'Dead'],
      ...(entity.origin ? [['Origin', { Initial: 'Initial population', NaturalBirth: 'Natural birth', Spawned: 'Spawned' }[entity.origin] ?? entity.origin]] : []),
      ['Cause of death', entity.deathCause === 'OldAge' ? 'Old age' : entity.deathCause || '—'],
      ['Age / maximum lifespan', `${format(entity.ageSeconds)} / ${format(entity.maximumLifespanSeconds)} sim s`],
      ['Satiety', `${format(entity.satiety)} / ${format(entity.maxSatiety)}`],
      ['Hunger threshold', format(entity.hungerThreshold)],
      ['Hydration', `${format(entity.hydration)} / ${format(hydration?.maxHydration)}`],
      ['Thirst threshold', format(hydration?.thirstThreshold)],
      ['Basal water consumption', `${format(hydration?.basalWaterPerSecond, 3)} water/s`],
      ['Base movement water consumption', `${format(hydration?.waterPerMeter, 3)} water/m`],
      ['Water detection', `${format(hydration?.detectionRange)} m`],
      ['Detected water sources', entity.detectedEntities?.filter(detected => detected.kind === 'WaterSource').map(detected => detected.id).join(', ') || 'None'],
      ['Water intention', ['SeekWater', 'SearchForWater'].includes(entity.behavior)
        ? activity?.name === 'Drink' && activity.status === 'Running' ? 'Drinking' : entity.behavior === 'SeekWater' ? `Seek water ${entity.behaviorTargetId ?? ''}`.trim() : 'Search for water'
        : 'None'],
      ['Position (m)', `${format(entity.x)}, ${format(entity.y)}`],
      ...(entity.maxEndurance > 0 ? [
        ['Endurance', `${format(entity.endurance)} / ${format(entity.maxEndurance)}`],
        ['Sprint availability', entity.exhausted ? 'Exhausted · limited to ordinary speed' : 'Available']
      ] : []),
      ...(entity.burrowId == null ? [] : [['Burrow occupancy', `Inside burrow ${entity.burrowId}`]]),
      ['Individual base speed', `${format(entity.speed, 3)} m/s`],
      ['Individual basal consumption', `${format(entity.basalEnergyPerSecond, 3)} energy/s`],
      ['Base movement consumption', `${format(entity.movementEnergyPerMeter, 3)} energy/m`],
      ['Compatible food', entity.compatibleFoodTypes.join(', ') || 'None'],
      ['Reproduction', reproduction],
      ['Minimum reproductive age', `${format(species.minimumReproductiveAgeSeconds)} sim s`],
      ['Reproduction cost', format(species.reproductionEnergyCost)],
      ['Reproduction satiety threshold', format(species.reproductionSatietyThreshold)],
      ...(entity.inventory ? [
        ['Personal inventory', inventoryContents(entity.inventory)],
        ['Tool possession', entity.inventory.quantities.StoneAxe ? `Stone axe ${entity.inventory.quantities.StoneAxe}` : 'None'],
        ['Inventory occupied / capacity', `${entity.inventory.occupied} / ${entity.inventory.capacity}`],
        ['Inventory available capacity', entity.inventory.available],
        ['Desired personal food reserve', entity.human?.desiredFoodReserve ?? species.human?.desiredFoodReserve ?? 'Unknown'],
        ['Designated storage', entity.designatedStorageId ?? 'None'],
        ['Designated storage location', entity.designatedStoragePosition ? `${format(entity.designatedStoragePosition.x)}, ${format(entity.designatedStoragePosition.y)} m` : 'None']
      ] : []),
      ...(entity.human ? [
        ['Shelter occupancy', entity.shelterId == null ? 'Outside' : `Inside shelter ${entity.shelterId}`],
        ['Home settlement', entity.homeSettlement ? `${entity.homeSettlement.name} (${entity.homeSettlementId})` : entity.homeSettlementId == null ? 'None' : `Unavailable (${entity.homeSettlementId})`],
        ['Distance from home', entity.distanceFromHome == null ? 'Unknown' : `${format(entity.distanceFromHome)} m`],
        ['Time away from home', entity.secondsAwayFromHome == null ? 'Unknown' : `${format(entity.secondsAwayFromHome)} sim s`],
        ['At home', entity.homeSettlement ? (entity.isAtHome ? 'Yes' : 'No') : 'Unknown'],
        ['Return home intention', entity.behavior === 'ReturnHome' && entity.behaviorDestination
          ? `ReturnHome to ${format(entity.behaviorDestination.x)}, ${format(entity.behaviorDestination.y)} m` : 'None']
      ] : []),
      ['Behavior', entity.behavior ?? 'None'],
      ['Behavior time remaining', entity.behaviorRemainingSeconds == null ? '—' : `${format(entity.behaviorRemainingSeconds, 2)} sim s`],
      ['Behavior destination', entity.behaviorDestination ? `${format(entity.behaviorDestination.x)}, ${format(entity.behaviorDestination.y)} m` : 'None'],
      ['Prey target', entity.behavior === 'Hunt' ? entity.behaviorTargetId ?? activity?.targetId ?? 'None' : 'None'],
      ...perceptionFields.map(([key, label]) => [`${label} detection`, `${format(entity.perception?.[key] ?? species.perception?.[key])} m`]),
      ['Detected entities', entity.detectedEntities?.map(detected => `${detected.kind} ${detected.id}`).join(', ') || 'None'],
      ['Social neighbors', entity.socialNeighbors?.join(', ') || 'None'],
      ['Social center', entity.socialCenter ? `${format(entity.socialCenter.x)}, ${format(entity.socialCenter.y)} m` : 'None'],
      ['Activity', activity?.name || 'None'], ['Activity status', activity?.status || 'None'],
      ...(activity?.name === 'Craft' ? [['Recipe', 'Stone axe - 2 wood, 2 stone, 120 sim s']] : []),
      ...(activity?.movementMode == null ? [] : [
        ['Movement mode', activity.movementMode],
        ['Movement water multiplier', format(species.movementModes?.[activity.movementMode.toLowerCase()]?.waterCostPerMeterMultiplier ?? 1, 2)],
        ['Effective movement speed', `${format(activity.effectiveMovementSpeed, 3)} m/s`]
      ]),
      ...(activity?.reason ? [['Activity reason', activity.reason]] : []),
      ['Elapsed', activity ? `${format(activity.elapsedSeconds, 2)} sim s` : '—'],
      ['Duration', activity?.durationSeconds == null ? (activity ? 'Until condition' : '—') : `${format(activity.durationSeconds, 2)} sim s`],
      ['Progress', activity?.progress == null ? '—' : `${format(activity.progress * 100)}%`],
      ['Activity target', activity?.targetId ?? 'None'],
      ['Destination', activity?.destination ? `${format(activity.destination.x)}, ${format(activity.destination.y)}` : 'None'],
      ['Plan status', entity.planStatus], ['Remaining plan', entity.remainingPlan.join(' → ') || 'None'],
      ['Decision policy', entity.decisionPolicy],
      ['Decision status', entity.decisionPending ? (entity.decisionReady ? 'Ready, awaiting boundary' : 'Computing') : 'No pending decision'],
      ['Request ID', entity.decisionRequestId ?? '—'],
      ['Requested at', entity.decisionRequestedAt == null ? '—' : `${format(entity.decisionRequestedAt, 2)} sim s`],
      ['Application boundary', entity.decisionRequestId == null ? '—' : entity.decisionApplyAt == null ? 'Next boundary when ready' : `${format(entity.decisionApplyAt, 2)} sim s`],
      ['Last applied', entity.lastDecisionAppliedAt == null ? '—' : `${format(entity.lastDecisionAppliedAt, 2)} sim s`],
      ['Computation time', entity.computationMilliseconds == null ? '—' : `${format(entity.computationMilliseconds)} wall ms`],
      ['Requests / applied', `${entity.decisionRequests} / ${entity.decisionsApplied}`],
      ...(entity.decisionError ? [['Decision error', entity.decisionError]] : [])
    ];
  }
  const details = document.createElement('div');
  details.className = 'details';
  for (const [label, value] of rows) {
    const labelElement = document.createElement('span');
    const valueElement = document.createElement('strong');
    labelElement.textContent = label;
    valueElement.textContent = value;
    details.append(labelElement, valueElement);
  }
  panel.append(details);
}
function clearIndividualHistory() {
  biographyRequest++;
  registryRequest++;
  registryBefore = null;
  $('individualSearchResults').replaceChildren();
  $('individualSearchStatus').textContent = '';
  $('individualBiography').replaceChildren();
  const note = document.createElement('p');
  note.className = 'hint';
  note.textContent = "Open a living individual's history from the entity inspector, or search the historical registry.";
  $('individualBiography').append(note);
}
function individualLink(id) {
  const button = document.createElement('button');
  button.type = 'button';
  button.className = 'individual-link';
  button.textContent = String(id);
  button.setAttribute('aria-label', `Open history of individual ${id}`);
  button.onclick = () => openIndividual(id);
  return button;
}
function historyDetails(container, rows) {
  const details = document.createElement('div');
  details.className = 'details';
  for (const [label, value] of rows) {
    const name = document.createElement('span');
    name.textContent = label;
    const content = document.createElement('strong');
    if (value instanceof Node) content.append(value);
    else content.textContent = value == null ? 'Unavailable' : String(value);
    details.append(name, content);
  }
  container.append(details);
}
function individualReferences(ids, emptyText) {
  const references = document.createElement('span');
  references.className = 'individual-references';
  for (const id of ids ?? []) references.append(individualLink(id));
  if (!references.childNodes.length) references.textContent = emptyText;
  return references;
}
function historySection(container, title, open = false) {
  const details = document.createElement('details');
  details.open = open;
  const summary = document.createElement('summary');
  summary.textContent = title;
  details.append(summary);
  container.append(details);
  return details;
}
function duration(value) {
  if (value == null) return 'Unavailable';
  if (value < 60) return `${format(value)} s`;
  if (value < 3600) return `${format(value / 60)} min`;
  if (value < 86400) return `${format(value / 3600)} h`;
  return `${format(value / 86400, 2)} d`;
}
function distribution(container, title, values, observedSeconds) {
  const section = historySection(container, title);
  const list = document.createElement('div');
  list.className = 'individual-distribution';
  for (const [name, seconds] of Object.entries(values ?? {}).sort((left, right) => right[1] - left[1])) {
    const row = document.createElement('div');
    const label = document.createElement('span');
    label.textContent = name;
    const value = document.createElement('strong');
    value.textContent = `${duration(seconds)} · ${format(observedSeconds > 0 ? seconds / observedSeconds * 100 : 0)}%`;
    const bar = document.createElement('progress');
    bar.max = Math.max(1, observedSeconds);
    bar.value = seconds;
    bar.setAttribute('aria-label', `${name}, ${duration(seconds)}`);
    row.append(label, value, bar);
    list.append(row);
  }
  if (!list.childNodes.length) list.textContent = 'No elapsed time recorded.';
  section.append(list);
}
function resourceTotals(values) {
  return Object.entries(values ?? {}).map(([type, count]) => `${type} ${format(count, 0)}`).join(', ') || '0 units';
}
function renderBiography(individual) {
  const panel = $('individualBiography');
  panel.replaceChildren();
  const heading = document.createElement('div');
  heading.className = 'biography-actions';
  const title = document.createElement('h3');
  title.textContent = individualLabel(individual);
  const refresh = document.createElement('button');
  refresh.type = 'button';
  refresh.textContent = 'Refresh';
  refresh.onclick = () => openIndividual(individual.id);
  heading.append(title, refresh);
  panel.append(heading);
  const death = individual.death;
  const lifetime = individual.lifetime;
  const age = death?.ageSeconds ?? individual.ageSeconds;
  const birthPosition = individual.birthPosition;
  historyDetails(panel, [
    ['Status', death ? 'Deceased' : 'Living'],
    ['Birth origin', { Initial: 'Initial population', NaturalBirth: 'Natural birth', Spawned: 'Artificial spawn' }[individual.origin] ?? individual.origin ?? 'Unavailable'],
    ['Born / spawned at', individual.birthSimulatedSeconds == null ? null : `${format(individual.birthSimulatedSeconds)} sim s`],
    ...(birthPosition ? [['Birth position', `${format(birthPosition.x)}, ${format(birthPosition.y)} m`]] : []),
    [death ? 'Lifespan' : 'Age', duration(age)],
    ['Parents', individualReferences(individual.parentIds, lifetime?.fullLifetime ? 'None recorded' : 'Unavailable before instrumentation')],
    ...(individual.spawnerId == null ? [] : [['Spawner ID', individual.spawnerId]]),
    ['Natural offspring', individualReferences(lifetime?.offspringIds, lifetime?.fullLifetime ? 'None' : 'None recorded since instrumentation')],
    ['Home settlement', death?.homeSettlementId ?? individual.homeSettlementId ?? 'None recorded']
  ]);
  const coverage = document.createElement('p');
  coverage.className = 'hint';
  coverage.textContent = lifetime
    ? `${lifetime.fullLifetime ? 'Full lifetime measurements' : 'Measurements since instrumentation'} from ${format(lifetime.instrumentedSinceSeconds)} sim s. Observed ${duration(lifetime.observedSeconds)}. ${lifetime.fullLifetime ? '' : 'Earlier quantities and family references may be unavailable.'} Intention and activity durations can overlap.`
    : 'Lifetime measurements unavailable.';
  panel.append(coverage);
  if (lifetime) {
    historyDetails(panel, [
      ['Distance traveled', `${format(lifetime.distanceTraveled)} m`],
      ['Time hungry', duration(lifetime.hungrySeconds)],
      ['Time thirsty', duration(lifetime.thirstySeconds)],
      ['Critical satiety', duration(lifetime.criticalSatietySeconds)],
      ['Critical hydration', duration(lifetime.criticalHydrationSeconds)],
      ['Food consumed', resourceTotals(lifetime.foodConsumed)],
      ['Completed drinks', lifetime.completedDrinks],
      ['Hydration received', format(lifetime.hydrationReceived)],
      ...Object.entries(lifetime.waterBySource ?? {}).map(([sourceId, usage]) => {
        const source = state?.waterSources?.find(item => String(item.id) === sourceId);
        return [`${source?.settlementId == null ? 'Water source' : 'Well'} ${sourceId}`,
          `${usage.drinks} drinks · ${format(usage.hydrationReceived)} hydration received`];
      }),
      ...(death?.homeSettlementId != null || individual.homeSettlementId != null
        ? [['At home / away', `${duration(lifetime.homeSeconds)} / ${duration(lifetime.awaySeconds)}`]] : [])
    ]);
    if (lifetime.endurance?.observedSeconds > 0) {
      const endurance = lifetime.endurance;
      historyDetails(historySection(panel, 'Endurance since instrumentation'), [
        ['Time observed', duration(endurance.observedSeconds)],
        ['Mean endurance reserve', format(endurance.reserveUnitSeconds / endurance.observedSeconds)],
        ['Time sprinting', duration(endurance.sprintSeconds)],
        ['Time exhausted', duration(endurance.exhaustedSeconds)],
        ['Time recovering', duration(endurance.recoverySeconds)]
      ]);
    }
    if (lifetime.burrows?.attempts || lifetime.burrows?.entries || lifetime.burrows?.exits) {
      const burrows = lifetime.burrows;
      historyDetails(historySection(panel, 'Burrow use'), [
        ['Escape attempts', burrows.attempts],
        ['Entries', burrows.entries], ['Exits', burrows.exits],
        ['Time inside', duration(burrows.occupiedSeconds)]
      ]);
    }
    if (lifetime.survival) {
      const survival = lifetime.survival;
      const section = historySection(panel, 'Survival since instrumentation');
      historyDetails(section, [
        ['Threat detected', duration(survival.awareSeconds)],
        ['In avoidance band', duration(survival.avoidanceSeconds)],
        ['Critical during detection', duration(survival.criticalSeconds)],
        ['Critical while fleeing', duration(survival.criticalFleeSeconds)],
        ['Food / water interruptions', `${survival.foodInterruptions} / ${survival.waterInterruptions}`],
        ['Recovered from drops', resourceTotals(survival.recovered)],
        ['Memory destinations', survival.memoryDestinations],
        ['Located / unavailable', `${survival.memorySuccesses} / ${survival.memoryMisses}`]
      ]);
    }
    distribution(panel, 'Intention durations', lifetime.intentionSeconds, lifetime.observedSeconds);
    distribution(panel, 'Activity durations', lifetime.activitySeconds, lifetime.observedSeconds);
    const handling = historySection(panel, 'Resource handling and hunting');
    historyDetails(handling, [
      ['Gathered', resourceTotals(lifetime.gathered)],
      ['Deposited', resourceTotals(lifetime.deposited)],
      ['Withdrawn', resourceTotals(lifetime.withdrawn)],
      ['Tools crafted', lifetime.toolsCrafted ?? 0],
      ['Construction work contributed', duration(lifetime.constructionWorkSeconds ?? 0)],
      ['Buildings completed', lifetime.buildingsCompleted ?? 0],
      ...(lifetime.wellsInitiated || lifetime.wellsCompleted ? [
        ['Wells initiated', lifetime.wellsInitiated ?? 0],
        ['Wells completed', lifetime.wellsCompleted ?? 0]
      ] : []),
      ['Shelter occupancy time', duration(lifetime.shelterOccupiedSeconds ?? 0)],
      ['Resting inside shelter', duration(lifetime.shelterRestingSeconds ?? 0)],
      ...Object.entries(lifetime.huntingOutcomes ?? {}).map(([outcome, count]) => [`Hunt · ${outcome}`, count])
    ]);
    if (lifetime.agriculture) {
      const farming = historySection(panel, 'Agriculture');
      const totals = lifetime.agriculture;
      historyDetails(farming, [
        ['Wild seeds gathered', totals.seedsGathered],
        ['Farm plots established', totals.plotsEstablished],
        ['Crops sown', totals.cropsSown],
        ['Crops matured', totals.cropsMatured],
        ['Food harvested', totals.foodHarvested],
        ['Seeds harvested', totals.seedsHarvested],
        ['Agricultural work', duration(totals.workSeconds ?? 0)],
        ['Cultivated food produced', totals.foodProduced],
        ['Root vegetables consumed', totals.rootVegetablesConsumed],
        ['Agricultural resources deposited', totals.deposited],
        ['Agricultural resources withdrawn', totals.withdrawn]
      ]);
    }
  }
  if (death) {
    const section = historySection(panel, 'Death record', true);
    historyDetails(section, [
      ['Died at', `${format(death.simulatedSeconds)} sim s`],
      ['Cause', death.cause],
      ['Position', death.position ? `${format(death.position.x)}, ${format(death.position.y)} m` : null],
      ['Final satiety', `${format(death.satiety)}${death.maxSatiety == null ? '' : ` of ${format(death.maxSatiety)}`}`],
      ['Final hydration', `${format(death.hydration)}${death.maxHydration == null ? '' : ` of ${format(death.maxHydration)}`}`],
      ...[['Nearest threat', death.threatDistance], ['Visible or carried food', death.foodDistance],
        ['Visible water', death.waterDistance], ['Remembered food', death.rememberedFoodDistance],
        ['Remembered water', death.rememberedWaterDistance]]
        .filter(([, distance]) => distance != null).map(([label, distance]) => [label, `${format(distance)} m`]),
      ['Final intention', death.intention ?? 'None'],
      ['Final activity', [death.activity, death.activityStatus, death.activityReason].filter(Boolean).join(' · ') || 'None'],
      ...(death.attackerId == null ? [] : [['Attacker', individualReferences([death.attackerId], '')]]),
      ...(death.carcassId == null ? [] : [['Carcass ID', death.carcassId]])
    ]);
  }
  const diagnostics = individual.diagnostics ?? [];
  const section = historySection(panel, `Recent diagnostic history (${diagnostics.length})`);
  const note = document.createElement('p');
  note.className = 'hint';
  note.textContent = diagnostics.length ? 'Simulated times, newest first. Samples and transitions cover the retained diagnostic window.' : 'No diagnostic history available.';
  section.append(note);
  const list = document.createElement('ol');
  list.className = 'events individual-diagnostics';
  for (const entry of [...diagnostics].reverse()) {
    const item = document.createElement('li');
    const time = document.createElement('time');
    time.textContent = `${format(entry.simulatedSeconds)} s`;
    const description = document.createElement('span');
    const position = entry.position ? `(${format(entry.position.x)}, ${format(entry.position.y)})` : '';
    const hunger = entry.criticalSatiety ? ' · critical satiety' : entry.hungry ? ' · hungry' : '';
    const thirst = entry.criticalHydration ? ' · critical hydration' : entry.thirsty ? ' · thirsty' : '';
    const endurance = entry.endurance == null ? '' : `, endurance ${format(entry.endurance)}${entry.exhausted ? ' (exhausted)' : ''}`;
    description.textContent = `${entry.kind ?? 'Sample'} ${position} · satiety ${format(entry.satiety)}, hydration ${format(entry.hydration)}${endurance} · ${entry.intention ?? 'None'} / ${entry.activity ?? 'None'}${hunger}${thirst}${entry.reason ? ` · ${entry.reason}` : ''}`;
    if (entry.destinationId != null) description.textContent += ` / target #${entry.destinationId}`;
    if (entry.threatDistance != null) description.textContent += ` / nearest threat ${format(entry.threatDistance)} m`;
    item.append(time, description);
    if (entry.threatIds?.length) {
      const threats = document.createElement('div');
      threats.append(document.createTextNode('Perceived threats '), individualReferences(entry.threatIds, ''));
      item.append(threats);
    }
    list.append(item);
  }
  section.append(list);
}
async function openIndividual(id, scroll = false) {
  const requestId = ++biographyRequest;
  const panel = $('individualBiography');
  panel.textContent = `Loading individual ${id}…`;
  if (scroll) $('individualHistory').scrollIntoView({ behavior: 'smooth', block: 'nearest' });
  try {
    const individual = await request(`/api/individuals/${encodeURIComponent(id)}`);
    if (requestId === biographyRequest) renderBiography(individual);
  } catch (error) {
    if (requestId === biographyRequest) panel.textContent = `Individual ${id} · ${error.message}`;
  }
}
async function searchIndividuals(append = false) {
  const requestId = ++registryRequest;
  const status = $('individualSearchStatus');
  status.textContent = 'Searching historical registry…';
  const query = new URLSearchParams({ search: $('individualSearch').value.trim(), limit: '30' });
  if (append && registryBefore != null) query.set('before', registryBefore);
  try {
    const result = await request(`/api/individuals?${query}`);
    if (requestId !== registryRequest) return;
    const list = $('individualSearchResults');
    list.querySelector('[data-more]')?.remove();
    if (!append) list.replaceChildren();
    for (const individual of result.individuals) {
      const item = document.createElement('li');
      const button = document.createElement('button');
      button.type = 'button';
      button.textContent = `${individualLabel(individual)} - ${individual.cause ?? 'Deceased'} - ${format(individual.simulatedSeconds)} sim s`;
      button.onclick = () => openIndividual(individual.id);
      item.append(button);
      list.append(item);
    }
    registryBefore = result.nextBefore;
    if (registryBefore != null) {
      const item = document.createElement('li');
      item.dataset.more = 'true';
      const more = document.createElement('button');
      more.type = 'button';
      more.textContent = 'Load more';
      more.onclick = () => searchIndividuals(true);
      item.append(more);
      list.append(item);
    }
    const count = list.querySelectorAll('li:not([data-more])').length;
    status.textContent = count ? `${count} recorded individuals shown${registryBefore != null ? ' · more available' : ''}.` : 'No matching historical records. Earlier unrecorded lives are unavailable.';
  } catch (error) {
    if (requestId === registryRequest) status.textContent = error.message;
  }
}
$('individualSearchForm').onsubmit = event => {
  event.preventDefault();
  searchIndividuals();
};
function surface(canvas) {
  const rect = canvas.getBoundingClientRect();
  const ratio = window.devicePixelRatio || 1;
  const width = Math.max(1, rect.width);
  const height = Math.max(1, rect.height);
  if (canvas.width !== Math.round(width * ratio) || canvas.height !== Math.round(height * ratio)) {
    canvas.width = Math.round(width * ratio);
    canvas.height = Math.round(height * ratio);
  }
  const ctx = canvas.getContext('2d');
  ctx.setTransform(ratio, 0, 0, ratio, 0, 0);
  ctx.clearRect(0, 0, width, height);
  return { ctx, width, height };
}
function spawnerSettings(spawner) {
  return state.config.spawners?.find(item => item.species === spawner.species &&
    item.position.x === spawner.x && item.position.y === spawner.y);
}

function drawWorldOverlays(ctx, map, layer) {
  const { scale, ox, oy } = map;
  if (layer === 'over') {
    const [kind, id] = selected.split(':');
    const collections = { ...builderCollections(), settlement: state.settlements, container: state.containers, source: state.sources, water: state.waterSources, animal: state.animals.filter(animal => animal.isAlive), spawner: state.spawners };
    const entity = collections[kind]?.find(item => String(item.id) === id);
    if (entity) {
      const pos = map.point(entity, kind === 'animal');
      ctx.strokeStyle = '#175b9b';
      ctx.lineWidth = 2;
      ctx.beginPath();
      ctx.arc(pos.x, pos.y, kind === 'settlement' ? entity.radius * scale : kind === 'source' ? 19 : 15, 0, Math.PI * 2);
      ctx.stroke();
    }
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.font = '10px system-ui';
    for (const animal of state.animals.filter(animal => animal.isAlive)) {
      const isSelected = selected === `animal:${animal.id}`;
      if (!isSelected && !(animal.isAlive && state.config.experiment === 'AppleWorld')) continue;
      const pos = map.point(animal, true);
      ctx.fillStyle = '#624b36';
      ctx.fillText(animal.displayName ? `${animal.displayName} ? ${animal.id}` : String(animal.id), pos.x, pos.y - 17);
      if (animal.isAlive) {
        const ratio = Math.max(0, Math.min(1, animal.satiety / animal.maxSatiety));
        ctx.fillStyle = '#e9e7d0';
        ctx.fillRect(pos.x - 9, pos.y + 13, 18, 3);
        ctx.fillStyle = ratio > .3 ? '#5e8d55' : '#c66a3c';
        ctx.fillRect(pos.x - 9, pos.y + 13, 18 * ratio, 3);
      }
    }
    return;
  }
  const source = state.agriculture?.plots?.find(item => selected === `plot:${item.id}`) ?? state.builders?.sources?.find(item => selected === `material:${item.id}`) ?? state.sources.find(item => selected === `source:${item.id}`) ?? state.waterSources?.find(item => selected === `water:${item.id}`) ?? state.containers?.find(item => selected === `container:${item.id}`);
  if (source) {
    const pos = map.point(source);
    ctx.strokeStyle = '#175b9b77';
    ctx.lineWidth = 1.5;
    ctx.beginPath();
    ctx.arc(pos.x, pos.y, source.interactionRange * scale, 0, Math.PI * 2);
    ctx.stroke();
  }
  const scaleMeters = 10 ** Math.floor(Math.log10(state.config.width / 4));
  const scaleY = oy + state.config.height * scale + 12;
  const scaleEnd = ox + scaleMeters * scale;
  ctx.strokeStyle = '#617064';
  ctx.lineWidth = 1;
  ctx.beginPath();
  ctx.moveTo(ox, scaleY - 3);
  ctx.lineTo(ox, scaleY + 3);
  ctx.moveTo(ox, scaleY);
  ctx.lineTo(scaleEnd, scaleY);
  ctx.lineTo(scaleEnd, scaleY + 3);
  ctx.moveTo(scaleEnd, scaleY - 3);
  ctx.lineTo(scaleEnd, scaleY);
  ctx.stroke();
  ctx.fillStyle = '#53624f';
  ctx.font = '10px system-ui';
  ctx.textAlign = 'left';
  ctx.textBaseline = 'middle';
  ctx.fillText(`${scaleMeters} m`, scaleEnd + 5, scaleY);
  const point = (...args) => map.point(...args);
  const spawners = state.spawners ?? [];
  const selectedSpawner = spawners.find(spawner => selected === `spawner:${spawner.id}`);
  if (selectedSpawner?.spawnRadius > 0) {
    const regions = spawnerSettings(selectedSpawner)?.regions;
    ctx.save();
    ctx.beginPath();
    ctx.rect(ox, oy, state.config.width * scale, state.config.height * scale);
    ctx.clip();
    ctx.strokeStyle = spawnerColor;
    ctx.fillStyle = '#185d641a';
    ctx.setLineDash([5, 4]);
    for (const region of regions?.length ? regions : [selectedSpawner]) {
      const pos = point(region);
      ctx.beginPath();
      ctx.arc(pos.x, pos.y, selectedSpawner.spawnRadius * scale, 0, Math.PI * 2);
      ctx.fill();
      ctx.stroke();
    }
    ctx.restore();
  }
  const selectedAnimal = state.animals.find(animal => selected === `animal:${animal.id}`);
  if (selectedAnimal?.isAlive && selectedAnimal.behavior === 'Socialize' && selectedAnimal.socialCenter) {
    const center = point(selectedAnimal.socialCenter);
    const behavior = state.config.species.find(species => species.name === selectedAnimal.species)?.behavior;
    ctx.save();
    ctx.beginPath();
    ctx.rect(ox, oy, state.config.width * scale, state.config.height * scale);
    ctx.clip();
    ctx.strokeStyle = '#175b9b88';
    ctx.fillStyle = '#175b9b0d';
    ctx.lineWidth = 1;
    ctx.setLineDash([4, 4]);
    ctx.beginPath();
    ctx.arc(center.x, center.y, (behavior?.desiredSocialProximity ?? 0) * scale, 0, Math.PI * 2);
    ctx.fill();
    ctx.stroke();
    for (const neighborId of selectedAnimal.socialNeighbors ?? []) {
      const neighbor = state.animals.find(animal => animal.id === neighborId && animal.isAlive);
      if (!neighbor) continue;
      const neighborPoint = point(neighbor, true);
      ctx.beginPath();
      ctx.moveTo(center.x, center.y);
      ctx.lineTo(neighborPoint.x, neighborPoint.y);
      ctx.stroke();
      ctx.beginPath();
      ctx.arc(neighborPoint.x, neighborPoint.y, 11, 0, Math.PI * 2);
      ctx.stroke();
    }
    ctx.setLineDash([]);
    ctx.beginPath();
    ctx.moveTo(center.x - 4, center.y);
    ctx.lineTo(center.x + 4, center.y);
    ctx.moveTo(center.x, center.y - 4);
    ctx.lineTo(center.x, center.y + 4);
    ctx.stroke();
    ctx.restore();
  }
  if (selectedAnimal?.isAlive && selectedAnimal.hasPlan && selectedAnimal.currentActivity?.status === 'Running') {
    const targetId = selectedAnimal.currentActivity?.targetId;
    const prey = selectedAnimal.behavior === 'Hunt'
      ? state.animals.find(animal => animal.id === targetId && selectedAnimal.detectedEntities?.some(detected => detected.id === targetId)) : null;
    const target = prey ?? selectedAnimal.currentActivity?.destination ?? state.sources.find(source => source.id === selectedAnimal.targetSourceId) ?? state.waterSources?.find(source => source.id === selectedAnimal.currentActivity?.targetId) ?? state.containers?.find(container => container.id === selectedAnimal.currentActivity?.targetId) ?? state.agriculture?.plots?.find(plot => plot.id === targetId) ?? state.builders?.sources?.find(source => source.id === targetId) ?? state.builders?.projects?.find(project => project.id === targetId) ?? state.burrows?.find(burrow => burrow.id === targetId);
    if (target) {
      const animalPoint = point(selectedAnimal, true);
      const targetPoint = point(target, Boolean(prey));
      ctx.strokeStyle = speciesColor(selectedAnimal.species);
      ctx.setLineDash([5, 4]);
      ctx.beginPath();
      ctx.moveTo(animalPoint.x, animalPoint.y);
      ctx.lineTo(targetPoint.x, targetPoint.y);
      ctx.stroke();
      ctx.setLineDash([]);
    }
  }
}
$('worldCanvas').onclick = event => {
  if (!worldMap.scale || !state) return;
  const rect = $('worldCanvas').getBoundingClientRect();
  const x = event.clientX - rect.left;
  const y = event.clientY - rect.top;
  let nearest = '';
  let distance = 23;
  for (const [kind, entities] of [['plot', state.agriculture?.plots ?? []], ['material', state.builders?.sources ?? []], ['project', state.builders?.projects ?? []], ['shelter', state.builders?.shelters ?? []], ['burrow', state.burrows ?? []], ['container', state.containers ?? []], ['spawner', state.spawners ?? []], ['source', state.sources], ['water', state.waterSources ?? []], ['animal', state.animals.filter(animal => animal.isAlive)]]) {
    for (const entity of entities) {
      const pos = worldMap.point(entity, kind === 'animal');
      const current = Math.hypot(pos.x - x, pos.y - y);
      if (current < distance) {
        nearest = `${kind}:${entity.id}`;
        distance = current;
      }
    }
  }
  if (!nearest) {
    const settlement = (state.settlements ?? []).find(item => {
      const pos = worldMap.point(item);
      const labelY = Math.max(worldMap.oy + 9, pos.y - item.radius * worldMap.scale - 9);
      return Math.hypot(pos.x - x, pos.y - y) <= item.radius * worldMap.scale ||
        Math.abs(y - labelY) < 12 && Math.abs(x - pos.x) < item.name.length * 3.8;
    });
    if (settlement) nearest = `settlement:${settlement.id}`;
  }
  selected = nearest;
  $('entitySelect').value = selected;
  renderInspector();
  worldMap.invalidate();
};
const chartData = new Map();
function chart(id, legendId, series) {
  const canvas = $(id);
  const { ctx, width, height } = surface(canvas);
  const left = 34, top = 10, right = 9, bottom = 23;
  const plotWidth = Math.max(1, width - left - right);
  const plotHeight = Math.max(1, height - top - bottom);
  const history = state.history;
  let ceiling = 1;
  for (const line of series) {
    for (const value of line.values) if (Number.isFinite(value)) ceiling = Math.max(ceiling, value);
  }
  ctx.font = '10px system-ui';
  ctx.textAlign = 'right';
  ctx.fillStyle = '#74816e';
  ctx.lineWidth = 1;
  for (let index = 0; index < 3; index++) {
    const y = top + plotHeight * index / 2;
    ctx.strokeStyle = '#e7ede2';
    ctx.beginPath();
    ctx.moveTo(left, y);
    ctx.lineTo(width - right, y);
    ctx.stroke();
    ctx.fillText(format(ceiling * (1 - index / 2), ceiling < 10 ? 1 : 0), left - 5, y + 3);
  }
  const first = history[0]?.simulatedSeconds || 0;
  const last = history.at(-1)?.simulatedSeconds || 0;
  const span = Math.max(.001, last - first);
  ctx.textAlign = 'left';
  ctx.fillText(`${format(first, 0)} s`, left, height - 4);
  ctx.textAlign = 'right';
  ctx.fillText(`${format(last, 0)} s`, width - right, height - 4);
  for (const line of series) {
    ctx.strokeStyle = line.color;
    ctx.lineWidth = 2;
    ctx.beginPath();
    let drawing = false;
    line.values.forEach((value, index) => {
      if (!Number.isFinite(value)) { drawing = false; return; }
      const x = left + (history[index].simulatedSeconds - first) / span * plotWidth;
      const y = top + plotHeight * (1 - value / ceiling);
      if (drawing) ctx.lineTo(x, y);
      else ctx.moveTo(x, y);
      drawing = true;
    });
    ctx.stroke();
    if (line.values.length === 1 && Number.isFinite(line.values[0])) {
      ctx.fillStyle = line.color;
      ctx.beginPath();
      ctx.arc(left, top + plotHeight * (1 - line.values[0] / ceiling), 2.5, 0, Math.PI * 2);
      ctx.fill();
    }
  }
  legend(legendId, series.map(line => ({ color: line.color, label: `${line.label} ${format(line.values.at(-1), line.decimals ?? 0)}` })));
  chartData.set(id, { series, left, plotWidth, first, span });
}
function drawCharts() {
  if (!state) return;
  const history = state.history;
  const speciesLines = key => state.config.species.map(species => ({
    label: species.name, color: speciesColor(species.name), decimals: key === 'averageSatiety' ? 1 : 0,
    values: history.map(sample => {
      const statistics = sample.species.find(item => item.name === species.name);
      return statistics && (key !== 'averageSatiety' || statistics.living > 0) ? statistics[key] : NaN;
    })
  }));
  chart('populationChart', 'populationLegend', speciesLines('living'));
  const showSpawns = state.mode === 'ForeverWorld' || state.spawners?.length > 0;
  $('birthsDeathsTitle').textContent = showSpawns ? 'Births, spawns and deaths' : 'Births and deaths';
  chart('birthsDeathsChart', 'birthsDeathsLegend', [
    { label: showSpawns ? 'Natural births' : 'Births', color: '#427c64', values: history.map(sample => sample.births) },
    ...(showSpawns ? [{ label: 'Spawned', color: spawnerColor, values: history.map(sample => sample.spawned ?? 0) }] : []),
    { label: 'Deaths', color: '#bb6657', values: history.map(sample => sample.deaths) }
  ]);
  chart('causesChart', 'causesLegend', [
    { label: 'Dehydration', color: '#4b98b1', values: history.map(sample => sample.dehydrationDeaths ?? 0) },
    { label: 'Starvation', color: '#bf7838', values: history.map(sample => sample.starvationDeaths) },
    { label: 'Old age', color: '#7d6a9c', values: history.map(sample => sample.oldAgeDeaths) },
    { label: 'Predation', color: '#a44f47', values: history.map(sample => sample.predationDeaths ?? 0) }
  ]);
  chart('foodChart', 'foodLegend', ['Apple', 'Berry', 'Meat', ...(state.agriculture ? ['RootVegetable'] : [])].map(type => ({
    label: foodNames[type], color: foodColors[type],
    values: history.map(sample => sample.food.find(item => item.foodType === type)?.available ?? 0)
  })));
  chart('satietyChart', 'satietyLegend', speciesLines('averageSatiety'));
  $('historyNote').textContent = `Graphs use sampled simulated time. Sampling interval ${format(state.config.historyIntervalSeconds, 3)} s, keeping up to ${state.config.historyCapacity} samples. Hover over a graph to inspect a sample. Birth and death counts are cumulative.${showSpawns ? ' Spawn counts are cumulative.' : ''}`;
}
for (const id of ['populationChart', 'birthsDeathsChart', 'causesChart', 'foodChart', 'satietyChart']) {
  $(id).onmousemove = event => {
    const data = chartData.get(id);
    if (!data || !state.history.length) return;
    const rect = $(id).getBoundingClientRect();
    const time = data.first + Math.max(0, Math.min(1, (event.clientX - rect.left - data.left) / data.plotWidth)) * data.span;
    let nearest = 0;
    for (let index = 1; index < state.history.length; index++) {
      if (Math.abs(state.history[index].simulatedSeconds - time) < Math.abs(state.history[nearest].simulatedSeconds - time)) nearest = index;
    }
    $(id).title = `${format(state.history[nearest].simulatedSeconds)} simulated seconds\n` + data.series.map(line => `${line.label} ${format(line.values[nearest], line.decimals ?? 0)}`).join('\n');
  };
}
function renderEvents() {
  const list = $('eventList');
  list.replaceChildren();
  for (const event of [...state.events].slice(-30).reverse()) {
    const item = document.createElement('li');
    const time = document.createElement('time');
    time.textContent = `T${event.tick}`;
    item.append(time, document.createTextNode(event.message));
    list.append(item);
  }
  if (!list.children.length) {
    const item = document.createElement('li');
    item.textContent = 'No events yet.';
    list.append(item);
  }
}
new ResizeObserver(drawCharts).observe($('worldCanvas').parentElement);
window.addEventListener('resize', drawCharts);
async function poll() {
  try {
    if (!busy) {
      await refresh();
      if (networkFailed) { showError(null); networkFailed = false; }
    }
  } catch (error) {
    networkFailed = true;
    worldMap.disconnect();
    showError(error);
    $('statusBadge').textContent = 'Connection interrupted';
  } finally {
    setTimeout(poll, 300);
  }
}
setControls();
poll();
