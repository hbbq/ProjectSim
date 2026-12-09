'use strict';

const $ = id => document.getElementById(id);
const speciesColors = ['#d1813c', '#487eb0', '#9d639c', '#6f8b3c'];
const foodColors = { Apple: '#4d814b', Berry: '#8c5c9e' };
const form = $('configForm');
let state = null;
let presets = [];
let selected = '';
let busy = false;
let view = null;
let draft = null;
let networkFailed = false;

const worldFields = [
  ['seed', 'Seed', -2147483648, 2147483647, true],
  ['width', 'Width (m)', 1, 10000],
  ['height', 'Height (m)', 1, 10000],
  ['tickSeconds', 'Seconds per tick', .001, 60],
  ['populationLimit', 'Living population safety limit', 1, 10000, true],
  ['individualVariation', 'Individual variation (0 disables)', 0, .5],
  ['historyIntervalSeconds', 'History sampling (sim s)', .001, 1000000],
  ['historyCapacity', 'History sample limit', 2, 10000, true],
  ['restDurationSeconds', 'Rest duration (sim s)', .001, 1000000],
  ['waitDurationSeconds', 'Wait duration (sim s)', .001, 1000000],
  ['decisionLatencySeconds', 'Scheduled latency (sim s)', 0, 1000000],
  ['demoDecisionDelaySeconds', 'Demo computation delay (wall s)', 0, 120],
  ['decisionTimeoutWallSeconds', 'Decision timeout (wall s)', .001, 300]
];
const speciesFields = [
  ['initialPopulation', 'Initial population', 0, 10000, true],
  ['movementSpeed', 'Movement speed (m/s)', 0, 10000],
  ['basalEnergyPerSecond', 'Basal energy per second', 0, 1000000],
  ['movementEnergyPerMeter', 'Movement energy per meter', 0, 1000000],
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
const sourceFields = [
  ['initialFood', 'Initial food units', 0, 100000, true],
  ['capacity', 'Maximum food units', 1, 100000, true],
  ['productionIntervalSeconds', 'Production interval (sim s)', .001, 1000000],
  ['productionVariationSeconds', 'Production variation (sim s)', 0, 1000000],
  ['energyPerUnit', 'Energy per food unit', 0, 1000000],
  ['consumptionDurationSeconds', 'Consumption duration (sim s)', 0, 1000000],
  ['interactionRange', 'Interaction range (m)', 0, 10000]
];

function clone(value) {
  return structuredClone(value);
}
function format(value, digits = 1) {
  return value == null || !Number.isFinite(Number(value)) ? '—' : Number(value).toFixed(digits);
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
  const result = await response.json();
  if (!response.ok) throw Error(result.error || `Request failed (${response.status})`);
  return result;
}
async function refresh() {
  state = await request('/api/state');
  if (form.dataset.generation !== String(state.generation)) {
    selected = '';
    draft = clone(state.config);
    $('experimentSelect').value = draft.experiment;
    populatePresets();
    renderConfig();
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
  for (const id of ['runButton', 'stepButton', 'resetButton', 'speedInput', 'experimentSelect', 'presetSelect', 'applyButton']) {
    const control = $(id);
    if (control) control.disabled = busy || !state;
  }
}
$('runButton').onclick = () => action('/api/control', { command: state.isRunning || state.stepPending ? 'pause' : 'start' });
$('stepButton').onclick = () => action('/api/control', { command: 'step' });
$('resetButton').onclick = () => action('/api/reset', state.config);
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
function numberField(container, object, prefix, [key, label, min, max, integer]) {
  const wrap = document.createElement('label');
  wrap.textContent = label;
  const input = document.createElement('input');
  input.type = 'number';
  input.name = prefix + key;
  input.min = min;
  input.max = max;
  input.step = integer ? '1' : 'any';
  input.required = true;
  input.value = object[key];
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
    const reproduction = document.createElement('label');
    reproduction.className = 'checkbox-label full';
    const enabled = document.createElement('input');
    enabled.type = 'checkbox';
    enabled.name = prefix + 'reproductionEnabled';
    enabled.checked = species.reproductionEnabled;
    enabled.onchange = () => { species.reproductionEnabled = enabled.checked; };
    reproduction.append(enabled, document.createTextNode('Reproduction enabled'));
    section.grid.append(reproduction);
    for (const type of ['Apple', 'Berry']) {
      const label = document.createElement('label');
      label.className = 'checkbox-label';
      const compatible = document.createElement('input');
      compatible.type = 'checkbox';
      compatible.name = prefix + 'compatibleFoodTypes.' + type;
      compatible.checked = species.compatibleFoodTypes.includes(type);
      compatible.onchange = () => {
        species.compatibleFoodTypes = ['Apple', 'Berry'].filter(value => value === type ? compatible.checked : species.compatibleFoodTypes.includes(value));
      };
      label.append(compatible, document.createTextNode(type === 'Apple' ? 'Can eat apples' : 'Can eat berries'));
      section.grid.append(label);
    }
    form.append(section.details);
  }
  const resources = group(`Food sources (${draft.sources.length})`, false, 'sources');
  resources.grid.className = '';
  for (const [index, source] of draft.sources.entries()) {
    const sourceSection = group(`${index + 1} · ${source.kind === 'BerryBush' ? 'Berry bush' : 'Apple tree'} at ${format(source.position.x)}, ${format(source.position.y)}`, false, `source-${index}`);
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
        energyPerUnit: 24, consumptionDurationSeconds: 1, interactionRange: 1
      });
      renderConfig();
      $('presetSelect').value = '';
    };
    sourceActions.append(add);
  }
  resources.grid.append(sourceActions);
  form.append(resources.details);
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
  drawWorld();
};
function legend(containerId, entries) {
  const container = $(containerId);
  container.replaceChildren();
  for (const entry of entries) {
    const span = document.createElement('span');
    const swatch = document.createElement('i');
    swatch.style.background = entry.color;
    span.append(swatch, document.createTextNode(entry.label));
    container.append(span);
  }
}
function render() {
  $('experimentTitle').textContent = experimentName(state.config.experiment);
  $('experimentSubtitle').textContent = state.config.experiment === 'AppleWorld' ? 'ProjectSim · Experiment 001' : 'ProjectSim · Experiment 002';
  document.title = experimentName(state.config.experiment) + ' · ProjectSim';
  $('timeValue').textContent = `${format(state.simulatedSeconds)} s`;
  $('tickValue').textContent = `Tick ${state.tick}`;
  $('livingValue').textContent = state.livingAnimals;
  $('speciesValue').textContent = state.config.species.map(species => `${species.name} ${state.animals.filter(animal => animal.isAlive && animal.species === species.name).length}`).join(' · ');
  const deaths = state.deadAnimals;
  $('vitalValue').textContent = `${state.births ?? 0} / ${deaths}`;
  $('deadValue').textContent = `${state.starvationDeaths ?? 0} starvation · ${state.oldAgeDeaths ?? 0} old age`;
  $('foodValue').textContent = state.sources.reduce((total, source) => total + source.food, 0);
  $('foodTypesValue').textContent = ['Apple', 'Berry'].map(type => `${state.sources.filter(source => source.foodType === type).reduce((total, source) => total + source.food, 0)} ${type === 'Apple' ? 'apples' : 'berries'}`).join(' · ');
  $('statusBadge').textContent = state.executionState === 'WaitingForDecisions' ? 'Waiting for decisions' : state.executionState;
  $('runButton').textContent = state.isRunning || state.stepPending ? 'Pause' : 'Start';
  $('executionNote').textContent = state.isWaitingForDecisions
    ? `Waiting at ${format(state.simulatedSeconds, 2)} simulated seconds for required decision results. Pause and reset remain available.`
    : `Playback ${format(state.speed)}× real time. One tick advances ${format(state.config.tickSeconds, 3)} simulated seconds.${state.stepPending ? ' Single step pending.' : ''}`;
  const reached = state.populationLimitReached;
  $('limitMessage').hidden = !reached;
  $('limitMessage').textContent = `The artificial population safety limit of ${state.config.populationLimit} living animals has been reached. Reproduction is blocked while the limit is full.`;
  if (document.activeElement !== $('speedInput')) $('speedInput').value = state.speed;
  const selector = $('entitySelect');
  const signature = `${state.generation}|${state.sources.map(source => source.id).join(',')}|${state.animals.map(animal => animal.id).join(',')}`;
  if (selector.dataset.entities !== signature) {
    selector.replaceChildren(new Option('Select a food source or animal', ''));
    for (const source of state.sources) selector.add(new Option(`${source.kind === 'BerryBush' ? 'Berry bush' : 'Apple tree'} ${source.id}`, `source:${source.id}`));
    for (const animal of state.animals) selector.add(new Option(`${animal.species} · Animal ${animal.id}`, `animal:${animal.id}`));
    selector.dataset.entities = signature;
  }
  const animalsById = new Map(state.animals.map(animal => [String(animal.id), animal]));
  for (const option of selector.options) {
    if (!option.value.startsWith('animal:')) continue;
    const animal = animalsById.get(option.value.slice(7));
    if (animal) option.textContent = `${animal.species} · Animal ${animal.id}${animal.isAlive ? '' : ' · dead'}`;
  }
  selector.value = selected;
  if (selector.value !== selected) selected = '';
  const living = state.animals.filter(animal => animal.isAlive);
  const counts = new Map();
  for (const animal of living) counts.set(animal.activity, (counts.get(animal.activity) || 0) + 1);
  $('animalStatus').textContent = [...counts].map(([activity, count]) => `${count} ${activity}`).join(' · ');
  legend('worldLegend', [
    { label: 'Apple tree', color: foodColors.Apple }, { label: 'Berry bush', color: foodColors.Berry },
    ...state.config.species.map(species => ({ label: species.name, color: speciesColor(species.name) })),
    { label: 'Dead animal', color: '#969c92' }
  ]);
  renderInspector();
  drawWorld();
  drawCharts();
  renderEvents();
  setControls();
}
function renderInspector() {
  const [kind, id] = selected.split(':');
  const entity = state && (kind === 'source' ? state.sources : state.animals).find(item => String(item.id) === id);
  const panel = $('inspector');
  panel.replaceChildren();
  if (!entity) {
    panel.textContent = 'Click an entity on the map or choose one above.';
    return;
  }
  const title = document.createElement('h2');
  title.textContent = kind === 'source'
    ? `${entity.kind === 'BerryBush' ? 'Berry bush' : 'Apple tree'} ${entity.id}`
    : `Animal ${entity.id} · ${entity.species}`;
  panel.append(title);
  let rows;
  if (kind === 'source') {
    rows = [
      ['Position (m)', `${format(entity.x)}, ${format(entity.y)}`],
      ['Food type', entity.foodType], ['Available food', `${entity.food} / ${entity.capacity}`],
      ['Next production', `${format(entity.nextProductionAt, 2)} sim s`],
      ['Energy per unit', format(entity.energyPerUnit)],
      ['Consumption duration', `${format(entity.consumptionDurationSeconds)} sim s`],
      ['Interaction range', `${format(entity.interactionRange)} m`]
    ];
  } else {
    const activity = entity.currentActivity;
    const species = state.config.species.find(item => item.name === entity.species);
    const reproduction = !entity.isAlive ? 'Dead' : !species.reproductionEnabled ? 'Disabled' : entity.reproductionEligible ? 'Eligible' : entity.reproductionCooldownRemaining > 0 ? `${format(entity.reproductionCooldownRemaining)} sim s until age / cooldown requirement` : 'Satiety requirement unmet';
    rows = [
      ['Species', entity.species], ['Status', entity.isAlive ? 'Alive' : 'Dead'],
      ['Cause of death', entity.deathCause === 'OldAge' ? 'Old age' : entity.deathCause || '—'],
      ['Age / maximum lifespan', `${format(entity.ageSeconds)} / ${format(entity.maximumLifespanSeconds)} sim s`],
      ['Satiety', `${format(entity.satiety)} / ${format(entity.maxSatiety)}`],
      ['Hunger threshold', format(entity.hungerThreshold)],
      ['Position (m)', `${format(entity.x)}, ${format(entity.y)}`],
      ['Individual speed', `${format(entity.speed, 3)} m/s`],
      ['Individual basal consumption', `${format(entity.basalEnergyPerSecond, 3)} energy/s`],
      ['Movement consumption', `${format(entity.movementEnergyPerMeter, 3)} energy/m`],
      ['Compatible food', entity.compatibleFoodTypes.join(', ') || 'None'],
      ['Reproduction', reproduction],
      ['Minimum reproductive age', `${format(species.minimumReproductiveAgeSeconds)} sim s`],
      ['Reproduction cost', format(species.reproductionEnergyCost)],
      ['Reproduction satiety threshold', format(species.reproductionSatietyThreshold)],
      ['Activity', activity?.name || 'None'], ['Activity status', activity?.status || 'None'],
      ...(activity?.reason ? [['Activity reason', activity.reason]] : []),
      ['Elapsed', activity ? `${format(activity.elapsedSeconds, 2)} sim s` : '—'],
      ['Duration', activity?.durationSeconds == null ? (activity ? 'Until condition' : '—') : `${format(activity.durationSeconds, 2)} sim s`],
      ['Progress', activity?.progress == null ? '—' : `${format(activity.progress * 100)}%`],
      ['Target source', activity?.targetId ?? 'None'],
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
function drawWorld() {
  if (!state) return;
  const { ctx, width, height } = surface($('worldCanvas'));
  const pad = 25;
  const scale = Math.max(.001, Math.min((width - 2 * pad) / state.config.width, (height - 2 * pad) / state.config.height));
  const ox = (width - state.config.width * scale) / 2;
  const oy = (height - state.config.height * scale) / 2;
  view = { scale, ox, oy };
  ctx.fillStyle = '#edf3e6';
  ctx.fillRect(ox, oy, state.config.width * scale, state.config.height * scale);
  ctx.strokeStyle = '#d5dfcd';
  ctx.lineWidth = 1;
  ctx.strokeRect(ox, oy, state.config.width * scale, state.config.height * scale);
  const point = entity => ({ x: ox + entity.x * scale, y: oy + entity.y * scale });
  const selectedAnimal = state.animals.find(animal => selected === `animal:${animal.id}`);
  const mapAnimals = selectedAnimal
    ? [...state.animals.filter(animal => animal !== selectedAnimal), selectedAnimal]
    : state.animals;
  if (selectedAnimal?.isAlive && selectedAnimal.hasPlan && selectedAnimal.currentActivity?.status === 'Running') {
    const target = state.sources.find(source => source.id === selectedAnimal.targetSourceId);
    if (target) {
      const animalPoint = point(selectedAnimal);
      const targetPoint = point(target);
      ctx.strokeStyle = speciesColor(selectedAnimal.species);
      ctx.setLineDash([5, 4]);
      ctx.beginPath();
      ctx.moveTo(animalPoint.x, animalPoint.y);
      ctx.lineTo(targetPoint.x, targetPoint.y);
      ctx.stroke();
      ctx.setLineDash([]);
    }
  }
  ctx.textAlign = 'center';
  ctx.textBaseline = 'middle';
  ctx.font = '10px system-ui';
  for (const source of state.sources) {
    const pos = point(source);
    if (selected === `source:${source.id}`) {
      ctx.strokeStyle = '#175b9b';
      ctx.lineWidth = 2;
      ctx.beginPath();
      ctx.arc(pos.x, pos.y, 18, 0, Math.PI * 2);
      ctx.stroke();
      ctx.strokeStyle = '#175b9b55';
      ctx.beginPath();
      ctx.arc(pos.x, pos.y, source.interactionRange * scale, 0, Math.PI * 2);
      ctx.stroke();
    }
    ctx.fillStyle = source.kind === 'BerryBush' ? foodColors.Berry : foodColors.Apple;
    ctx.beginPath();
    if (source.kind === 'BerryBush') ctx.roundRect(pos.x - 12, pos.y - 9, 24, 18, 5);
    else ctx.arc(pos.x, pos.y, 12, 0, Math.PI * 2);
    ctx.fill();
    ctx.fillStyle = '#fff';
    ctx.fillText(String(source.food), pos.x, pos.y);
    if (state.sources.length < 60 || selected === `source:${source.id}`) {
      ctx.fillStyle = '#53624f';
      ctx.fillText(`${source.kind === 'BerryBush' ? 'B' : 'T'}${source.id}`, pos.x, pos.y + 21);
    }
  }
  for (const animal of mapAnimals) {
    const pos = point(animal);
    const index = state.config.species.findIndex(species => species.name === animal.species);
    const isSelected = selected === `animal:${animal.id}`;
    if (isSelected) {
      ctx.strokeStyle = '#175b9b';
      ctx.lineWidth = 2;
      ctx.beginPath();
      ctx.arc(pos.x, pos.y, 13, 0, Math.PI * 2);
      ctx.stroke();
    }
    ctx.globalAlpha = animal.isAlive ? 1 : .45;
    ctx.fillStyle = animal.isAlive ? speciesColor(animal.species) : '#969c92';
    ctx.beginPath();
    if (index % 2 === 1) {
      ctx.moveTo(pos.x, pos.y - 8);
      ctx.lineTo(pos.x + 8, pos.y + 6);
      ctx.lineTo(pos.x - 8, pos.y + 6);
      ctx.closePath();
    } else ctx.arc(pos.x, pos.y, 7, 0, Math.PI * 2);
    ctx.fill();
    if (!animal.isAlive) {
      ctx.strokeStyle = '#fff';
      ctx.lineWidth = 1.5;
      ctx.beginPath();
      ctx.moveTo(pos.x - 3, pos.y - 3);
      ctx.lineTo(pos.x + 3, pos.y + 3);
      ctx.moveTo(pos.x + 3, pos.y - 3);
      ctx.lineTo(pos.x - 3, pos.y + 3);
      ctx.stroke();
    }
    ctx.globalAlpha = 1;
    if (isSelected || (animal.isAlive && state.config.experiment === 'AppleWorld')) {
      ctx.fillStyle = '#624b36';
      ctx.fillText(String(animal.id), pos.x, pos.y - 14);
    }
    if (animal.isAlive && (isSelected || state.config.experiment === 'AppleWorld')) {
      const ratio = Math.max(0, Math.min(1, animal.satiety / animal.maxSatiety));
      ctx.fillStyle = '#cbd3c4';
      ctx.fillRect(pos.x - 9, pos.y + 10, 18, 3);
      ctx.fillStyle = ratio > .3 ? '#5e8d55' : '#c66a3c';
      ctx.fillRect(pos.x - 9, pos.y + 10, 18 * ratio, 3);
    }
  }
}
$('worldCanvas').onclick = event => {
  if (!view || !state) return;
  const rect = $('worldCanvas').getBoundingClientRect();
  const x = event.clientX - rect.left;
  const y = event.clientY - rect.top;
  let nearest = '';
  let distance = 23;
  for (const [kind, entities] of [['source', state.sources], ['animal', state.animals]]) {
    for (const entity of entities) {
      const current = Math.hypot(view.ox + entity.x * view.scale - x, view.oy + entity.y * view.scale - y);
      if (current < distance) {
        nearest = `${kind}:${entity.id}`;
        distance = current;
      }
    }
  }
  selected = nearest;
  $('entitySelect').value = selected;
  renderInspector();
  drawWorld();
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
  chart('birthsDeathsChart', 'birthsDeathsLegend', [
    { label: 'Births', color: '#427c64', values: history.map(sample => sample.births) },
    { label: 'Deaths', color: '#bb6657', values: history.map(sample => sample.deaths) }
  ]);
  chart('causesChart', 'causesLegend', [
    { label: 'Starvation', color: '#bf7838', values: history.map(sample => sample.starvationDeaths) },
    { label: 'Old age', color: '#7d6a9c', values: history.map(sample => sample.oldAgeDeaths) }
  ]);
  chart('foodChart', 'foodLegend', ['Apple', 'Berry'].map(type => ({
    label: type === 'Apple' ? 'Apples' : 'Berries', color: foodColors[type],
    values: history.map(sample => sample.food.find(item => item.foodType === type)?.available ?? 0)
  })));
  chart('satietyChart', 'satietyLegend', speciesLines('averageSatiety'));
  $('historyNote').textContent = `Graphs use sampled simulated time. Sampling interval ${format(state.config.historyIntervalSeconds, 3)} s, keeping up to ${state.config.historyCapacity} samples. Hover over a graph to inspect a sample. Birth and death counts are cumulative.`;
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
new ResizeObserver(() => { drawWorld(); drawCharts(); }).observe($('worldCanvas').parentElement);
window.addEventListener('resize', () => { drawWorld(); drawCharts(); });
async function poll() {
  try {
    if (!busy) {
      await refresh();
      if (networkFailed) { showError(null); networkFailed = false; }
    }
  } catch (error) {
    networkFailed = true;
    showError(error);
    $('statusBadge').textContent = 'Connection interrupted';
  } finally {
    setTimeout(poll, 300);
  }
}
async function init() {
  setControls();
  try {
    presets = await request('/api/presets');
  } catch (error) {
    showError(error);
  }
  poll();
}
init();
