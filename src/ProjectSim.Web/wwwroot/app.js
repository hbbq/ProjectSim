'use strict';
const $ = id => document.getElementById(id);
let state = null, presets = [], selected = '', busy = false, initialized = false, view = null, networkFailed = false;
const fields = [
 ['seed','Seed',-2147483648,2147483647],['width','Width (m)',1,10000],['height','Height (m)',1,10000],
 ['tickSeconds','Seconds / tick',0.001,3600],['treeCount','Trees',0,500],['animalCount','Animals',0,100],
 ['initialApples','Initial apples / tree',0,100000],['appleCapacity','Apple capacity / tree',1,100000],
 ['productionIntervalTicks','Production interval (ticks)',1,1000000],['productionVariationTicks','Production variation (ticks)',0,999999],
 ['appleEnergy','Energy / apple',0,1000000],['animalSpeed','Animal speed (m/s)',0,10000],
 ['interactionRange','Interaction range (m)',0,1],['initialSatiety','Initial satiety',0,1000000],['maxSatiety','Maximum satiety',0.001,1000000],
 ['hungerThreshold','Hunger threshold',0,1000000],['basalEnergyPerSecond','Energy / second',0,1000000],['movementEnergyPerMeter','Energy / meter',0,1000000]
];
const integerFields = new Set(['seed','treeCount','animalCount','initialApples','appleCapacity','productionIntervalTicks','productionVariationTicks']);
const form = $('configForm');
for (const [key,label,min,max] of fields) {
 const wrap=document.createElement('label'); wrap.textContent=label;
 const input=document.createElement('input'); input.name=key; input.type='number'; input.min=min; input.max=max; input.step=integerFields.has(key)?'1':'any'; input.required=true; wrap.append(input); form.append(wrap);
}
const distributionLabel=document.createElement('label'); distributionLabel.className='full'; distributionLabel.textContent='Tree distribution';
const distribution=document.createElement('select'); distribution.name='treeDistribution';
for (const value of ['Uniform','Clustered','Ring']) distribution.add(new Option(value,value));
distributionLabel.append(distribution); form.append(distributionLabel);
const apply=document.createElement('button'); apply.id='applyButton'; apply.className='primary full'; apply.type='submit'; apply.textContent='Apply configuration & reset'; form.append(apply);
function configToForm(config) { for(const [key,value] of Object.entries(config)) { const el=form.elements.namedItem(key); if(el) el.value=value; } }
function readConfig() { const config={...state.config}; for(const [key] of fields) config[key]=Number(form.elements.namedItem(key).value); config.treeDistribution=distribution.value; return config; }
function showError(error) { $('errorMessage').textContent=error?String(error.message||error):''; }
async function request(path,body) {
 const response=await fetch(path,{method:body===undefined?'GET':'POST',headers:body===undefined?{}:{'Content-Type':'application/json'},body:body===undefined?undefined:JSON.stringify(body)});
 const result=await response.json(); if(!response.ok) throw Error(result.error||`Request failed (${response.status})`); return result;
}
async function refresh() { state=await request('/api/state'); if(!initialized) { configToForm(state.config); initialized=true; } render(); }
async function action(path,body) {
 if(busy) return; busy=true; setControls();
 try { await request(path,body); await refresh(); showError(null); } catch(error) { showError(error); }
 finally { busy=false; setControls(); }
}
function setControls() { for(const id of ['runButton','stepButton','resetButton','applyButton','speedInput']) $(id).disabled=busy||!state; }
$('runButton').onclick=()=>action('/api/control',{command:state.isRunning?'pause':'start'});
$('stepButton').onclick=()=>action('/api/control',{command:'step'});
$('resetButton').onclick=()=>{ if(state) action('/api/reset',state.config); };
$('speedInput').onchange=()=>{ const speed=Number($('speedInput').value); if(!Number.isFinite(speed)||speed<0.1||speed>100) { showError('Speed must be between 0.1 and 100 ticks per second.'); return; } action('/api/control',{command:'speed',speed}); };
form.onsubmit=event=>{ event.preventDefault(); if(state&&form.reportValidity()) action('/api/reset',readConfig()); };
$('presetSelect').onchange=()=>{ const value=$('presetSelect').value; if(value==='') return; const preset=presets[Number(value)]; if(preset) configToForm(preset.config); };
form.oninput=()=>{ $('presetSelect').value=''; showError(null); };
$('entitySelect').onchange=()=>{ selected=$('entitySelect').value; renderInspector(); drawWorld(); drawCharts(); };
function format(number,digits=1) { return Number.isFinite(Number(number))?Number(number).toFixed(digits):'—'; }
function render() {
 $('tickValue').textContent=state.tick; $('livingValue').textContent=state.livingAnimals; $('deadValue').textContent=state.deadAnimals; $('applesValue').textContent=state.totalApples;
 $('timeLabel').textContent=`${format(state.simulatedSeconds)} simulated seconds`;
 $('statusBadge').textContent=state.isRunning?'Running':'Paused'; $('runButton').textContent=state.isRunning?'Pause':'Start';
 if(document.activeElement!==$('speedInput')) $('speedInput').value=state.speed;
 const select=$('entitySelect'); const expected=1+state.trees.length+state.animals.length;
 if(select.options.length!==expected||select.dataset.seed!==String(state.config.seed)) {
  select.replaceChildren(new Option('Select a tree or animal',''));
  for(const tree of state.trees) select.add(new Option(`Tree ${tree.id}`,`tree:${tree.id}`));
  for(const animal of state.animals) select.add(new Option(`Animal ${animal.id}`,`animal:${animal.id}`));
  select.dataset.seed=state.config.seed;
 }
 select.value=selected; if(select.value!==selected) selected='';
 for(const option of select.options) if(option.value.startsWith('animal:')) { const a=state.animals.find(a=>String(a.id)===option.value.slice(7)); if(a) option.textContent=`Animal ${a.id}${a.isAlive?'':' · dead'}`; }
 const activity=$('animalStatus'); activity.replaceChildren();
 for(const [index,a] of state.animals.entries()) { const item=document.createElement('div'); item.style.borderLeft=`4px solid hsl(${(index*137.5)%360} 45% 45%)`; item.textContent=`Animal ${a.id}: ${a.activity} · energy ${format(a.satiety)}${a.targetTreeId==null?'':` · target T${a.targetTreeId}`}`; activity.append(item); }
 renderInspector(); drawWorld(); drawCharts(); renderEvents(); setControls();
}
function renderInspector() {
 const [kind,id]=selected.split(':'); const entity=state&&(kind==='tree'?state.trees:state.animals).find(e=>String(e.id)===id);
 const panel=$('inspector'); panel.replaceChildren();
 if(!entity) { panel.textContent='Click an entity on the map or choose one above to inspect its state.'; return; }
 const title=document.createElement('h2'); title.textContent=`${kind==='tree'?'Tree':'Animal'} ${entity.id}`; panel.append(title);
 const rows=kind==='tree'?[['Position (m)',`${format(entity.x)}, ${format(entity.y)}`],['Apples',`${entity.apples} / ${entity.capacity}`],['Next production',`Tick ${entity.nextProductionTick}`]]:[['Status',entity.isAlive?'Alive':'Dead'],['Satiety',`${format(entity.satiety)} / ${format(entity.maxSatiety)}`],['Activity',entity.activity],['Target tree',entity.targetTreeId==null?'None':String(entity.targetTreeId)],['Position (m)',`${format(entity.x)}, ${format(entity.y)}`]];
 const details=document.createElement('div'); details.className='details';
 for(const [label,value] of rows) { const a=document.createElement('span'),b=document.createElement('strong'); a.textContent=label; b.textContent=value; details.append(a,b); } panel.append(details);
}
function surface(canvas) {
 const rect=canvas.getBoundingClientRect(), dpr=window.devicePixelRatio||1;
 const width=Math.max(1,rect.width),height=Math.max(1,rect.height);
 if(canvas.width!==Math.round(width*dpr)||canvas.height!==Math.round(height*dpr)) { canvas.width=Math.round(width*dpr); canvas.height=Math.round(height*dpr); }
 const ctx=canvas.getContext('2d'); ctx.setTransform(dpr,0,0,dpr,0,0); ctx.clearRect(0,0,width,height); return {ctx,width,height};
}
function drawWorld() {
 if(!state) return; const {ctx,width,height}=surface($('worldCanvas'));
 const pad=27,scale=Math.max(.001,Math.min((width-2*pad)/state.config.width,(height-2*pad)/state.config.height));
 const ox=(width-state.config.width*scale)/2,oy=(height-state.config.height*scale)/2;
 view={scale,ox,oy}; ctx.fillStyle='#edf3e6'; ctx.fillRect(ox,oy,state.config.width*scale,state.config.height*scale);
 ctx.strokeStyle='#d5dfcd'; ctx.lineWidth=1; ctx.strokeRect(ox,oy,state.config.width*scale,state.config.height*scale);
 const p=e=>({x:ox+e.x*scale,y:oy+e.y*scale});
 for(const animal of state.animals) {
  const target=state.trees.find(t=>t.id===animal.targetTreeId); if(!animal.isAlive||!target) continue;
  const a=p(animal),t=p(target); ctx.strokeStyle=selected===`animal:${animal.id}`?'#b17631':'#c7b08d'; ctx.setLineDash([5,4]); ctx.beginPath(); ctx.moveTo(a.x,a.y); ctx.lineTo(t.x,t.y); ctx.stroke(); ctx.setLineDash([]);
 }
 ctx.textAlign='center'; ctx.textBaseline='middle'; ctx.font='11px system-ui';
 for(const tree of state.trees) {
  const pos=p(tree); if(selected===`tree:${tree.id}`) { ctx.strokeStyle='#175b9b'; ctx.lineWidth=2; ctx.beginPath(); ctx.arc(pos.x,pos.y,18,0,Math.PI*2); ctx.stroke(); }
  ctx.fillStyle='#447b48'; ctx.beginPath(); ctx.arc(pos.x,pos.y,12,0,Math.PI*2); ctx.fill(); ctx.fillStyle='white'; ctx.fillText(String(tree.apples),pos.x,pos.y); ctx.fillStyle='#53624f'; ctx.fillText(`T${tree.id} (${tree.apples})`,pos.x,pos.y+22);
 }
 for(const animal of state.animals) {
  const pos=p(animal); if(selected===`animal:${animal.id}`) { ctx.strokeStyle='#175b9b'; ctx.lineWidth=2; ctx.beginPath(); ctx.arc(pos.x,pos.y,13,0,Math.PI*2); ctx.stroke(); }
  ctx.fillStyle=animal.isAlive?'#d88b44':'#969c92'; ctx.beginPath(); ctx.arc(pos.x,pos.y,7,0,Math.PI*2); ctx.fill();
  if(!animal.isAlive) { ctx.strokeStyle='#fff'; ctx.beginPath(); ctx.moveTo(pos.x-3,pos.y-3); ctx.lineTo(pos.x+3,pos.y+3); ctx.moveTo(pos.x+3,pos.y-3); ctx.lineTo(pos.x-3,pos.y+3); ctx.stroke(); }
  ctx.fillStyle='#624b36'; ctx.fillText(`A${animal.id}`,pos.x,pos.y-14);
  if(animal.isAlive) { const ratio=Math.max(0,Math.min(1,animal.satiety/animal.maxSatiety)); ctx.fillStyle='#d6dccc'; ctx.fillRect(pos.x-10,pos.y+11,20,3); ctx.fillStyle=ratio>.3?'#5e8d55':'#c66a3c'; ctx.fillRect(pos.x-10,pos.y+11,20*ratio,3); }
 }
}
$('worldCanvas').onclick=event=>{
 if(!view||!state) return; const rect=$('worldCanvas').getBoundingClientRect(),x=event.clientX-rect.left,y=event.clientY-rect.top;
 let nearest=null,distance=23;
 for(const [kind,entities] of [['tree',state.trees],['animal',state.animals]]) for(const entity of entities) {
  const d=Math.hypot(view.ox+entity.x*view.scale-x,view.oy+entity.y*view.scale-y); if(d<distance) { nearest=`${kind}:${entity.id}`; distance=d; }
 }
 selected=nearest||''; $('entitySelect').value=selected; renderInspector(); drawWorld(); drawCharts();
};
function chart(id,series,maxValue) {
 const {ctx,width,height}=surface($(id)),left=30,top=10,right=8,bottom=22,plotW=Math.max(1,width-left-right),plotH=Math.max(1,height-top-bottom),history=state.history||[];
 let ceiling=Math.max(1,maxValue||0); for(const line of series) for(const value of line.values) if(Number.isFinite(value)) ceiling=Math.max(ceiling,value);
 ctx.font='10px system-ui'; ctx.textAlign='right'; ctx.fillStyle='#74816e';
 for(let i=0;i<3;i++) { const y=top+plotH*i/2; ctx.strokeStyle='#e7ede2'; ctx.beginPath(); ctx.moveTo(left,y); ctx.lineTo(width-right,y); ctx.stroke(); ctx.fillText(format(ceiling*(1-i/2),ceiling<10?1:0),left-5,y+3); }
 ctx.textAlign='left'; ctx.fillText(history.length?`t ${history[0].tick}`:'t 0',left,height-4); ctx.textAlign='right'; ctx.fillText(history.length?`t ${history.at(-1).tick}`:'t 0',width-right,height-4);
 const first=history[0]?.tick||0,last=history.at(-1)?.tick||1,span=Math.max(1,last-first);
 for(const line of series) {
  ctx.strokeStyle=line.color; ctx.globalAlpha=line.alpha??1; ctx.lineWidth=line.width||1.7; ctx.beginPath(); let drawing=false;
  line.values.forEach((value,i)=>{ if(!Number.isFinite(value)) { drawing=false; return; } const x=left+((history[i].tick-first)/span)*plotW,y=top+plotH*(1-value/ceiling); if(drawing) ctx.lineTo(x,y); else ctx.moveTo(x,y); drawing=true; }); ctx.stroke();
  if(line.values.length===1&&Number.isFinite(line.values[0])) { ctx.beginPath(); ctx.arc(left,top+plotH*(1-line.values[0]/ceiling),2,0,Math.PI*2); ctx.fillStyle=line.color; ctx.fill(); }
 } ctx.globalAlpha=1;
}
function drawCharts() {
 if(!state) return; const history=state.history||[];
 chart('populationChart',[{values:history.map(h=>h.livingAnimals),color:'#377451'}],state.config.animalCount);
 chart('applesChart',[{values:history.map(h=>h.totalApples),color:'#ce8741'}]);
 const selectedAnimal=selected.startsWith('animal:')?selected.slice(7):null;
 const lines=state.animals.map((animal,index)=>({values:history.map(h=>h.satiety?.find(s=>s.id===animal.id)?.value??NaN),color:`hsl(${(index*137.5)%360} 45% 45%)`,width:selectedAnimal===String(animal.id)?3:1.3,alpha:selectedAnimal&&selectedAnimal!==String(animal.id)?0.22:0.8}));
 chart('satietyChart',lines,state.config.maxSatiety); $('populationSummary').textContent=`${state.livingAnimals} of ${state.config.animalCount} alive`; $('applesSummary').textContent=`${state.totalApples} apples available`;
}
function renderEvents() {
 const list=$('eventList'); list.replaceChildren();
 for(const event of [...(state.events||[])].slice(-30).reverse()) { const li=document.createElement('li'),time=document.createElement('time'); time.textContent=`T${event.tick}`; li.append(time,document.createTextNode(event.message)); list.append(li); }
 if(!list.children.length) { const li=document.createElement('li'); li.textContent='No events yet.'; list.append(li); }
}
new ResizeObserver(()=>{ drawWorld(); drawCharts(); }).observe($('worldCanvas').parentElement);
window.addEventListener('resize',()=>{ drawWorld(); drawCharts(); });
async function poll() {
 try { if(!busy) { await refresh(); if(networkFailed) { showError(null); networkFailed=false; } } }
 catch(error) { networkFailed=true; showError(error); $('statusBadge').textContent='Connection interrupted'; }
 finally { setTimeout(poll,300); }
}
async function init() {
 setControls(); try { presets=await request('/api/presets'); for(const [index,preset] of presets.entries()) $('presetSelect').add(new Option(preset.name,String(index))); } catch(error) { showError(error); }
 poll();
}
init();
