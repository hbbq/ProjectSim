const clamp = (value, min, max) => Math.min(max, Math.max(min, value));
const fullCircle = 2 * Math.PI;
const fruitSpots = [[-.16, -.07], [.13, -.15], [.06, .09], [-.08, -.22], [.22, .02], [-.23, .12]];

export function worldTimeLabel(time) {
  if (!time) return '—';
  const seconds = Math.max(0, Math.floor(time.timeOfDaySeconds));
  const hours = String(Math.floor(seconds / 3600) % 24).padStart(2, '0');
  const minutes = String(Math.floor(seconds / 60) % 60).padStart(2, '0');
  return `Day ${time.dayNumber} · ${hours}:${minutes} · ${time.phase}`;
}

export function speciesSprite(name, index) {
  if (name === 'Species A') return 'a';
  if (name === 'Species B') return 'b';
  if (name === 'Species C') return 'c';
  if (name === 'Human') return 'human';
  return index % 2 === 1 ? 'b' : 'a';
}

export function sourceSprite(kind) {
  return kind === 'Carcass' ? 'carcass' : kind === 'BerryBush' ? 'berry' : 'apple';
}

export function spriteUrl(key) {
  const extension = ['burrow', 'well'].includes(key) ? 'png' : 'svg';
  return `/sprites/${key}.${extension}`;
}

export function farmPlotSprite(plot) {
  if (plot.state === 'ReadyToHarvest') return 'farm-mature';
  if (plot.state !== 'Growing') return 'farm-prepared';
  return plot.growthProgress < .2 ? 'farm-sown' : plot.growthProgress < .65 ? 'farm-growing' : 'farm-leafy';
}

function circle(ctx, x, y, radius, color) {
  ctx.fillStyle = color;
  ctx.beginPath();
  ctx.arc(x, y, radius, 0, fullCircle);
  ctx.fill();
}

function fruit(ctx, type, x, y, radius) {
  const berry = type === 'Berry';
  circle(ctx, x, y, radius + .6, berry ? '#383459' : '#903d26');
  circle(ctx, x, y, radius, berry ? '#7269bf' : '#e56940');
  circle(ctx, x - radius * .3, y - radius * .36, radius * .29, berry ? '#c1b4ef' : '#ffba7d');
}

function thought(animal, sourceTypes) {
  if (animal.exhausted && animal.currentActivity?.status === 'Running' && animal.currentActivity.movementMode) return 'Exhausted';
  if (animal.behavior === 'Flee') return 'Flee';
  if (animal.activity === 'SowCrop') return 'Sow';
  if (animal.activity === 'HarvestCrop') return 'Harvest';
  if (animal.behavior === 'Farming') return 'Farm';
  if (animal.activity === 'Craft') return 'Craft';
  if (animal.activity === 'Build' || animal.behavior === 'Construct') return 'Build';
  if (animal.activity === 'GatherMaterial') return 'Materials';
  if (animal.activity === 'RestInShelter') return 'Rest';
  if (animal.behavior === 'Hunt') return 'Hunt';
  if (['SeekWater', 'SearchForWater'].includes(animal.behavior)) return 'Water';
  if (['Deposit', 'Withdraw'].includes(animal.activity) || ['Deposit', 'Withdraw'].includes(animal.behavior)) return 'Transport';
  if (animal.activity === 'Gather' || ['Gather', 'GatherForStorage'].includes(animal.behavior)) return 'Gather';
  if (animal.behavior === 'Rest') return 'Rest';
  if (animal.behavior === 'ReturnHome') return 'Home';
  const hungry = animal.hungry ?? animal.satiety < animal.hungerThreshold;
  const eating = animal.eating ?? (['ConsumeFood', 'ConsumeFromInventory'].includes(animal.activity) && animal.currentActivity?.status === 'Running');
  if (['Forage', 'SearchForFood', 'Scavenge'].includes(animal.behavior) && hungry && !eating) {
    return sourceTypes.get(animal.targetSourceId) ?? 'Hungry';
  }
  return null;
}

function drawThought(ctx, kind, x, y) {
  circle(ctx, x + 5, y + 9, 1.5, '#fff5db');
  circle(ctx, x, y, 8.5, '#fff5db');
  ctx.beginPath();
  ctx.arc(x, y, 8.5, 0, fullCircle);
  ctx.strokeStyle = '#6f755982';
  ctx.lineWidth = 1;
  ctx.stroke();
  if (kind === 'Exhausted') {
    ctx.fillStyle = '#a84a30';
    ctx.fillRect(x - 4.5, y - 2.5, 9, 5);
    ctx.fillRect(x + 4.5, y - 1, 1.5, 2);
    ctx.fillStyle = '#fff5db';
    ctx.fillRect(x - 2.5, y - 1, 5, 2);
  } else if (kind === 'Rest') {
    ctx.fillStyle = '#52697d';
    ctx.font = 'bold 9px system-ui, sans-serif';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillText('Zz', x, y);
  } else if (['Sow', 'Harvest', 'Farm'].includes(kind)) {
    ctx.strokeStyle = '#527549';
    ctx.lineWidth = 1.5;
    ctx.beginPath();
    ctx.moveTo(x, y + 5);
    ctx.lineTo(x, y - 2);
    ctx.stroke();
    ctx.fillStyle = '#7d9e58';
    ctx.beginPath();
    ctx.ellipse(x - 2.5, y - 2, 3.5, 1.8, .6, 0, fullCircle);
    ctx.ellipse(x + 2.5, y - 4, 3.5, 1.8, -.6, 0, fullCircle);
    ctx.fill();
    if (kind === 'Harvest') circle(ctx, x, y + 2, 3, '#d7b574');
    if (kind === 'Sow') circle(ctx, x + 4, y + 3, 1.5, '#a78348');
  } else if (['Craft', 'Build', 'Materials'].includes(kind)) {
    ctx.strokeStyle = '#795b3e';
    ctx.lineWidth = 2;
    ctx.lineCap = 'round';
    ctx.beginPath();
    ctx.moveTo(x - 3, y + 5);
    ctx.lineTo(x + 2, y - 4);
    ctx.stroke();
    ctx.fillStyle = kind === 'Materials' ? '#9a7951' : '#9aaba7';
    ctx.fillRect(x - 2, y - 5, 7, 4);
    ctx.lineCap = 'butt';
  } else if (kind === 'Home') {
    ctx.strokeStyle = '#6d7046';
    ctx.lineWidth = 1.4;
    ctx.beginPath();
    ctx.arc(x, y, 4.5, 0, fullCircle);
    ctx.moveTo(x, y - 3);
    ctx.lineTo(x, y + 3);
    ctx.moveTo(x - 3, y);
    ctx.lineTo(x + 3, y);
    ctx.stroke();
  } else if (kind === 'Flee') {
    ctx.fillStyle = '#b45239';
    ctx.font = 'bold 13px system-ui, sans-serif';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillText('!', x, y + .5);
  } else if (kind === 'Hunt') {
    ctx.strokeStyle = '#81513e';
    ctx.lineWidth = 1.3;
    ctx.beginPath();
    ctx.arc(x, y, 3.5, 0, fullCircle);
    ctx.moveTo(x - 6, y);
    ctx.lineTo(x + 6, y);
    ctx.moveTo(x, y - 6);
    ctx.lineTo(x, y + 6);
    ctx.stroke();
  } else if (kind === 'Gather' || kind === 'Transport') {
    ctx.strokeStyle = '#805c36';
    ctx.fillStyle = '#c99b62';
    ctx.lineWidth = 1.2;
    ctx.beginPath();
    ctx.roundRect(x - 4.5, y - 1, 9, 6, 1.5);
    ctx.fill();
    ctx.stroke();
    ctx.beginPath();
    ctx.arc(x, y - 1, 3, Math.PI, fullCircle);
    ctx.stroke();
    if (kind === 'Gather') fruit(ctx, 'Apple', x, y - 3, 2);
    else {
      ctx.beginPath();
      ctx.moveTo(x - 3, y - 4);
      ctx.lineTo(x + 4, y - 4);
      ctx.lineTo(x + 1, y - 6);
      ctx.moveTo(x + 4, y - 4);
      ctx.lineTo(x + 1, y - 2);
      ctx.stroke();
    }
  } else if (kind === 'Water') {
    ctx.fillStyle = '#6aaebc';
    ctx.strokeStyle = '#3e788b';
    ctx.lineWidth = 1;
    ctx.beginPath();
    ctx.moveTo(x, y - 5);
    ctx.bezierCurveTo(x - 1, y - 2, x - 4, y, x - 4, y + 2);
    ctx.bezierCurveTo(x - 4, y + 7, x + 4, y + 7, x + 4, y + 2);
    ctx.bezierCurveTo(x + 4, y, x + 1, y - 2, x, y - 5);
    ctx.fill();
    ctx.stroke();
    circle(ctx, x - 1.4, y + 1.8, 1, '#cde9e5');
  } else if (kind === 'Meat') {
    ctx.fillStyle = '#b86b5d';
    ctx.strokeStyle = '#795044';
    ctx.lineWidth = 1;
    ctx.beginPath();
    ctx.ellipse(x - 1, y, 4.5, 3.4, -.5, 0, fullCircle);
    ctx.fill();
    ctx.stroke();
    circle(ctx, x + 1, y - 1, 1.4, '#fff0d6');
  } else if (kind === 'Hungry') {
    ctx.strokeStyle = '#7b6642';
    ctx.lineWidth = 1.25;
    ctx.lineCap = 'round';
    ctx.beginPath();
    ctx.moveTo(x - 4, y - 4);
    ctx.lineTo(x - 4, y - 1);
    ctx.lineTo(x, y - 1);
    ctx.lineTo(x, y - 4);
    ctx.moveTo(x - 2, y - 4);
    ctx.lineTo(x - 2, y + 4);
    ctx.moveTo(x + 3, y + 4);
    ctx.lineTo(x + 3, y - 4);
    ctx.lineTo(x + 5, y + 1);
    ctx.lineTo(x + 3, y + 1);
    ctx.stroke();
    ctx.lineCap = 'butt';
  } else if (kind === 'Berry') {
    fruit(ctx, kind, x - 2.3, y + 1, 2.3);
    fruit(ctx, kind, x + 2.3, y + 1, 2.3);
    fruit(ctx, kind, x, y - 2, 2.3);
  } else {
    ctx.strokeStyle = '#59704a';
    ctx.lineWidth = 1.5;
    ctx.beginPath();
    ctx.moveTo(x, y);
    ctx.lineTo(x + 1, y - 5);
    ctx.lineTo(x + 3, y - 6);
    ctx.stroke();
    fruit(ctx, kind, x, y + .5, 4);
  }
}

export class WorldMap {
  constructor(canvas, { aquarium = false, drawOverlays } = {}) {
    this.canvas = canvas;
    this.ctx = canvas.getContext('2d');
    this.aquarium = aquarium;
    this.drawOverlays = drawOverlays;
    this.showThoughts = true;
    this.tracks = new Map();
    this.images = {};
    for (const key of ['a', 'b', 'c', 'human', 'storage', 'dropped', 'carcass', 'apple', 'berry', 'water', 'spawner', 'ground', 'wood', 'stone', 'materials', 'construction', 'shelter', 'burrow', 'well', 'wild-seeds', 'farm-prepared', 'farm-sown', 'farm-growing', 'farm-leafy', 'farm-mature']) {
      const img = new Image();
      img.onload = () => {
        if (key === 'ground') this.ground = this.ctx.createPattern(img, 'repeat');
        this.invalidate();
      };
      img.src = spriteUrl(key);
      this.images[key] = img;
    }
    new ResizeObserver(() => this.resize()).observe(canvas);
    document.addEventListener('visibilitychange', () => {
      if (document.hidden) this.disconnect();
      else this.resize();
    });
    this.resize();
  }

  resize() {
    const { width, height } = this.canvas.getBoundingClientRect();
    if (!width || !height) return;
    this.width = width;
    this.height = height;
    const ratio = Math.min(window.devicePixelRatio || 1, 1.5, Math.sqrt(8300000 / (width * height)));
    const pixelsWide = Math.max(1, Math.round(width * ratio));
    const pixelsHigh = Math.max(1, Math.round(height * ratio));
    if (this.canvas.width !== pixelsWide) this.canvas.width = pixelsWide;
    if (this.canvas.height !== pixelsHigh) this.canvas.height = pixelsHigh;
    this.ctx.setTransform(pixelsWide / width, 0, 0, pixelsHigh / height, 0, 0);
    this.invalidate();
  }

  update(state) {
    const now = performance.now();
    const previous = this.state;
    const sameWorld = previous && previous.id === state.id && previous?.generation === state.generation &&
      previous?.config.width === state.config.width && previous?.config.height === state.config.height &&
      state.tick >= previous.tick;
    const elapsed = now - this.received;
    const continuous = sameWorld && this.connected && previous.isRunning && state.isRunning &&
      elapsed < 1000 && !document.hidden;
    const duration = continuous && state.tick > previous.tick ? clamp(elapsed, 80, 450) : 0;
    const tracks = new Map();
    this.interpolating = false;
    for (const animal of state.animals) {
      if (animal.isAlive === false) continue;
      const old = sameWorld ? this.tracks.get(animal.id) : null;
      const dx = old ? animal.x - old.x : 0;
      const dy = old ? animal.y - old.y : 0;
      const angle = dx * dx + dy * dy > .000001 ? Math.atan2(dy, dx) : old?.angle ?? 0;
      const track = { x: animal.x, y: animal.y, angle, fromX: animal.x, fromY: animal.y, start: now, end: now };
      if (old && duration && (dx || dy)) {
        const { x, y } = this.position(old, now);
        track.fromX = x;
        track.fromY = y;
        track.end += duration;
        this.interpolating = true;
      } else if (old && continuous && old.end > now) {
        tracks.set(animal.id, old);
        this.interpolating = true;
        continue;
      }
      tracks.set(animal.id, track);
    }
    this.tracks = tracks;
    const darkness = clamp(state.worldTime?.darkness ?? 0, 0, 1);
    this.lighting = { from: sameWorld ? this.darkness(now) : darkness, to: darkness,
      start: now, end: now + (continuous ? 300 : 0) };
    this.state = state;
    this.received = now;
    this.connected = true;
    this.sourceTypes = new Map(state.sources.map(source => [source.id, source.foodType]));
    this.species = new Map(state.config.species.map(({ name }, index) => [name, speciesSprite(name, index)]));
    if (this.aquarium) this.canvas.setAttribute('aria-label', `World map, ${state.config.width} by ${state.config.height} meters`);
    this.invalidate();
  }

  darkness(now) {
    const light = this.lighting;
    if (!light) return 0;
    if (now >= light.end) return light.to;
    const fraction = clamp((now - light.start) / (light.end - light.start), 0, 1);
    return light.from + (light.to - light.from) * fraction;
  }

  disconnect() {
    this.connected = false;
    this.interpolating = false;
    if (this.lighting) this.lighting.end = this.lighting.start;
    for (const track of this.tracks.values()) track.end = track.start;
    this.invalidate();
  }

  setThoughts(show) {
    this.showThoughts = show;
    this.invalidate();
  }

  position(track, now) {
    if (now >= track.end) return track;
    const fraction = clamp((now - track.start) / (track.end - track.start), 0, 1);
    return {
      x: track.fromX + (track.x - track.fromX) * fraction,
      y: track.fromY + (track.y - track.fromY) * fraction
    };
  }

  point(entity, animal = false, now = this.lastFrame) {
    const track = animal && entity.isAlive !== false ? this.tracks.get(entity.id) : null;
    const pos = track ? this.position(track, now) : entity.position ?? entity;
    const point = { x: this.ox + pos.x * this.scale, y: this.oy + pos.y * this.scale };
    if (animal && entity.burrowId != null) {
      const burrow = this.state.burrows?.find(item => item.id === entity.burrowId);
      if (burrow) {
        const entrance = this.point(burrow);
        const index = Math.max(0, burrow.occupantIds?.indexOf(entity.id) ?? 0);
        return { x: entrance.x + (index % 3 - 1) * 12, y: entrance.y + 13 + Math.floor(index / 3) * 10 };
      }
    }
    if (animal && entity.shelterId != null) {
      const shelter = this.state.builders?.shelters?.find(item => item.id === entity.shelterId);
      const index = Math.max(0, shelter?.occupantIds?.indexOf(entity.id) ?? 0);
      point.x += (index % 2 ? 1 : -1) * 11;
      point.y += 14 + Math.floor(index / 2) * 13;
    }
    return point;
  }

  invalidate() {
    this.dirty = true;
    this.schedule();
  }

  schedule() {
    if (this.frame || !this.state || !this.width || document.hidden) return;
    this.frame = requestAnimationFrame(now => {
      this.frame = 0;
      if (this.dirty || now - this.lastFrame >= 30) {
        this.draw(now);
        this.dirty = false;
      }
      if (this.interpolating) this.schedule();
    });
  }

  sprite(key, x, y, size) {
    const img = this.images[key];
    if (img?.naturalWidth) this.ctx.drawImage(img, x - size / 2, y - size / 2, size, size);
  }

  draw(now) {
    const { ctx, state, width, height } = this;
    this.lastFrame = now;
    this.interpolating = Boolean(this.connected && this.lighting?.end > now);
    for (const track of this.tracks.values()) {
      if (track.end <= now) continue;
      this.interpolating = true;
      break;
    }
    const pad = this.aquarium ? 19 : 25;
    const worldWidth = state.config.width;
    const worldHeight = state.config.height;
    const scale = this.scale = Math.max(.001, Math.min((width - 2 * pad) / worldWidth, (height - 2 * pad) / worldHeight));
    const mapWidth = worldWidth * scale;
    const mapHeight = worldHeight * scale;
    const ox = this.ox = (width - mapWidth) / 2;
    const oy = this.oy = (height - mapHeight) / 2;
    ctx.clearRect(0, 0, width, height);
    ctx.fillStyle = this.ground ?? '#c0d09a';
    ctx.fillRect(ox, oy, mapWidth, mapHeight);
    ctx.strokeStyle = '#505d3f';
    ctx.lineWidth = 1;
    ctx.strokeRect(ox, oy, mapWidth, mapHeight);
    for (const settlement of state.settlements ?? []) {
      const pos = this.point(settlement);
      ctx.fillStyle = '#ead5a126';
      ctx.strokeStyle = '#81704799';
      ctx.lineWidth = 1.3;
      ctx.setLineDash([4, 5]);
      ctx.beginPath();
      ctx.arc(pos.x, pos.y, settlement.radius * scale, 0, fullCircle);
      ctx.fill();
      ctx.stroke();
      ctx.setLineDash([]);
    }
    this.drawOverlays?.(ctx, this, 'under');
    const animalSize = clamp(19 + scale * .88, 23, this.aquarium ? 44 : 33);
    const plantSize = clamp(22 + scale * 1.48, 29, this.aquarium ? 70 : 43);
    const sourceLabels = [];
    const bubbleCandidates = [];
    const animalPositions = [];

    for (const source of state.waterSources ?? []) {
      const pos = this.point(source);
      const well = source.settlementId != null;
      this.sprite(well ? 'well' : 'water', pos.x, pos.y, plantSize * (well ? 1.2 : 1.05));
    }
    for (const spawner of state.spawners ?? []) {
      const pos = this.point(spawner);
      ctx.globalAlpha = spawner.enabled ? .88 : .43;
      this.sprite('spawner', pos.x, pos.y, animalSize * .85);
      ctx.globalAlpha = 1;
    }
    for (const source of state.sources) {
      const pos = this.point(source);
      const sprite = sourceSprite(source.kind);
      const size = sprite === 'carcass' ? animalSize * 1.1 : sprite === 'berry' ? plantSize * .86 : plantSize;
      this.sprite(sprite, pos.x, pos.y, size);
      const indicators = sprite === 'carcass' ? 0 : Math.min(source.food, fruitSpots.length);
      for (let i = 0; i < indicators; i++) {
        const [dx, dy] = fruitSpots[i];
        fruit(ctx, source.foodType, pos.x + dx * size, pos.y + dy * size, clamp(size * .055, 1.8, 3.2));
      }
      const label = String(source.food);
      const halfWidth = Math.max(9, label.length * 3.7 + 4);
      sourceLabels.push({
        x: clamp(pos.x + size * .29, halfWidth, width - halfWidth),
        y: clamp(pos.y + size * .28, 8, height - 8),
        halfWidth, label
      });
    }
    for (const source of state.builders?.sources ?? []) {
      const pos = this.point(source);
      const size = source.resource === 'Wood' ? plantSize : plantSize * .85;
      this.sprite(source.resource === 'Wood' ? 'wood' : source.resource === 'RootVegetableSeed' ? 'wild-seeds' : 'stone', pos.x, pos.y, size);
      if (!this.aquarium) sourceLabels.push({ x: pos.x + size * .29, y: pos.y + size * .28,
        halfWidth: 10, label: String(source.available) });
    }
    for (const project of state.builders?.projects ?? []) {
      const pos = this.point(project);
      const size = plantSize * 1.2;
      const sprite = project.result === 'Well' ? 'well' : project.result === 'FarmPlot' ? 'farm-prepared' : 'construction';
      ctx.globalAlpha = project.result === 'Well' ? .55 : 1;
      this.sprite(sprite, pos.x, pos.y, size);
      ctx.globalAlpha = 1;
      const required = Object.values(project.requiredMaterials).reduce((total, count) => total + count, 0);
      const delivered = Object.values(project.deliveredMaterials).reduce((total, count) => total + count, 0);
      const materialProgress = required ? delivered / required : 1;
      const workProgress = project.requiredWorkSeconds ? project.completedWorkSeconds / project.requiredWorkSeconds : 1;
      const progress = clamp((materialProgress + workProgress) / 2, 0, 1);
      ctx.fillStyle = '#f2e4c4';
      ctx.fillRect(pos.x - 15, pos.y + size * .37, 30, 4);
      ctx.fillStyle = '#9b783e';
      ctx.fillRect(pos.x - 15, pos.y + size * .37, 30 * progress, 4);
    }
    for (const plot of state.agriculture?.plots ?? []) {
      const pos = this.point(plot);
      const size = clamp((plot.size ?? 2) * scale * 1.5, 25, this.aquarium ? 65 : 48);
      this.sprite(farmPlotSprite(plot), pos.x, pos.y, size);
      if (plot.state === 'ReadyToHarvest' && plot.remainingFood > 0) {
        sourceLabels.push({ x: pos.x + size * .29, y: pos.y + size * .28,
          halfWidth: 10, label: String(plot.remainingFood) });
      }
    }
    for (const burrow of state.burrows ?? []) {
      const pos = this.point(burrow);
      this.sprite('burrow', pos.x, pos.y, plantSize * 1.15);
      sourceLabels.push({ x: pos.x + plantSize * .38, y: pos.y - plantSize * .2,
        halfWidth: 13, label: `${burrow.occupantIds?.length ?? 0}/${burrow.capacity}` });
    }
    for (const shelter of state.builders?.shelters ?? []) {
      const pos = this.point(shelter);
      this.sprite('shelter', pos.x, pos.y, plantSize * 1.25);
      sourceLabels.push({ x: pos.x + plantSize * .4, y: pos.y - plantSize * .2,
        halfWidth: 13, label: `${shelter.occupantIds.length}/${shelter.capacity}` });
    }
    for (const container of state.containers ?? []) {
      const pos = this.point(container);
      const size = animalSize * (container.kind === 'DroppedResources' ? .9 : 1.35);
      const materialStorage = container.kind === 'MaterialStorage' || container.kind === 'Storage' && container.inventory.acceptedTypes.includes('Wood');
      this.sprite(materialStorage ? 'materials' : container.kind === 'Storage' ? 'storage' : 'dropped', pos.x, pos.y, size);
      const label = String(container.inventory.occupied);
      const halfWidth = Math.max(9, label.length * 3.7 + 4);
      sourceLabels.push({ x: clamp(pos.x + size * .29, halfWidth, width - halfWidth),
        y: clamp(pos.y + size * .28, 8, height - 8), halfWidth, label });
    }
    for (const animal of state.animals) {
      if (animal.isAlive === false) continue;
      const pos = this.point(animal, true, now);
      const hidden = animal.burrowId != null;
      const rest = animal.behavior === 'Rest' || animal.activity === 'RestInShelter';
      if (animal.shelterId != null) {
        ctx.strokeStyle = '#5c9191';
        ctx.lineWidth = 1.5;
        ctx.beginPath();
        ctx.ellipse(pos.x, pos.y + animalSize * .3, animalSize * .4, 4, 0, 0, fullCircle);
        ctx.stroke();
      }
      ctx.save();
      ctx.translate(pos.x, pos.y);
      ctx.rotate(this.tracks.get(animal.id)?.angle ?? 0);
      if (rest && !hidden) ctx.scale(.96, .77);
      ctx.globalAlpha = hidden ? .68 : rest ? .83 : 1;
      this.sprite(this.species.get(animal.species), 0, 0, hidden ? animalSize * .55 : animalSize);
      ctx.restore();
      const reserve = animal.maxEndurance > 0 ? clamp(animal.endurance / animal.maxEndurance, 0, 1) : 1;
      if (!hidden && (animal.exhausted || reserve < .99)) {
        const barWidth = animalSize * .58;
        const barX = pos.x - barWidth / 2;
        const barY = pos.y + (this.aquarium ? animalSize * .42 : Math.max(19, animalSize * .48));
        ctx.fillStyle = animal.exhausted ? '#a84a30' : '#314330';
        ctx.fillRect(barX - 1, barY - 1, barWidth + 2, 4);
        ctx.fillStyle = animal.exhausted ? '#ffe4b2' : '#d8d78e';
        ctx.fillRect(barX, barY, barWidth * reserve, 2);
      }
      if (!hidden && this.showThoughts) {
        animalPositions.push(pos);
        const kind = thought(animal, this.sourceTypes);
        if (kind) bubbleCandidates.push({ ...pos, kind });
      }
    }
    // Tint the rendered world before drawing information that must stay legible.
    ctx.fillStyle = `rgba(20, 32, 66, ${this.darkness(now) * .34})`;
    ctx.fillRect(ox, oy, mapWidth, mapHeight);
    for (const settlement of state.settlements ?? []) {
      const pos = this.point(settlement);
      const labelY = clamp(pos.y - settlement.radius * scale - 9, oy + 9, oy + mapHeight - 9);
      ctx.font = `${this.aquarium ? '500 11' : '600 12'}px system-ui, sans-serif`;
      ctx.textAlign = 'center';
      ctx.textBaseline = 'middle';
      ctx.lineWidth = 3;
      ctx.strokeStyle = '#f6f1dcdd';
      ctx.strokeText(settlement.name, pos.x, labelY);
      ctx.fillStyle = '#44513b';
      ctx.fillText(settlement.name, pos.x, labelY);
    }
    if (bubbleCandidates.length) this.drawThoughts(bubbleCandidates, animalPositions, sourceLabels, animalSize);
    this.drawOverlays?.(ctx, this, 'over');
    ctx.font = '600 11px system-ui, sans-serif';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    for (const { x, y, halfWidth, label } of sourceLabels) {
      ctx.fillStyle = '#283b2c';
      ctx.beginPath();
      ctx.roundRect(x - halfWidth, y - 7, halfWidth * 2, 14, 6);
      ctx.fill();
      ctx.fillStyle = '#fff8e6';
      ctx.fillText(label, x, y + .25);
    }
  }

  drawThoughts(candidates, animals, labels, size) {
    // At crowded locations give the animals and food counts first use of the screen space.
    const occupied = new Set();
    const columns = Math.ceil(this.width / 8) + 2;
    const cells = (x, y, halfWidth, halfHeight, mark) => {
      for (let row = Math.floor((y - halfHeight) / 8); row <= Math.floor((y + halfHeight) / 8); row++) {
        for (let col = Math.floor((x - halfWidth) / 8); col <= Math.floor((x + halfWidth) / 8); col++) {
          const key = row * columns + col;
          if (mark) occupied.add(key);
          else if (occupied.has(key)) return true;
        }
      }
      return false;
    };
    for (const { x, y } of animals) cells(x, y, size * .34, size * .34, true);
    for (const { x, y, halfWidth } of labels) cells(x, y, halfWidth, 7, true);
    for (const candidate of candidates) {
      const y = Math.max(10, candidate.y - size * .48 - 17);
      for (const dx of [0, -13, 13]) {
        const x = clamp(candidate.x + dx, 10, this.width - 10);
        if (cells(x, y, 8, 10, false)) continue;
        drawThought(this.ctx, candidate.kind, x, y);
        cells(x, y, 8, 10, true);
        break;
      }
    }
  }
}

