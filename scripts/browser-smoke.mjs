import { chromium, request } from 'playwright';
import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';
const origin=process.env.PROJECTSIM_URL||'http://127.0.0.1:5271';
const api=await request.newContext({baseURL:origin});
const presets=await(await api.get('/api/presets')).json();
const abundant=presets.find(p=>p.name==='Abundant').config;
async function state(){return(await api.get('/api/state')).json();}
async function until(predicate,label){for(let i=0;i<100;i++){if(await predicate())return;await new Promise(r=>setTimeout(r,80));}throw Error(`Timed out: ${label}`);}
async function reset(config){assert.equal((await api.post('/api/reset',{data:config,timeout:2000})).status(),200);}
let browser; const errors=[];
try {
 await reset(abundant); browser=await chromium.launch({channel:'msedge',headless:true});
 const page=await browser.newPage({viewport:{width:1440,height:1100}}); page.on('pageerror',e=>errors.push(e.message));
 await page.goto(origin); await until(async()=>await page.locator('#statusBadge').innerText()==='Paused','initial state');
 for(const id of ['worldCanvas','populationChart','applesChart','satietyChart']) assert.equal(await page.locator(`#${id}`).isVisible(),true);
 await page.locator('#entitySelect').selectOption({label:'Animal 11'});
 await until(async()=>/Decision policy/.test(await page.locator('#inspector').innerText()),'decision inspector');
 await page.locator('#stepButton').click(); await until(async()=>(await state()).tick===1,'single step');
 assert.equal((await state()).stepPending,false);
 await page.locator('#speedInput').fill('20'); await page.locator('#speedInput').dispatchEvent('change');
 await until(async()=>(await state()).speed===20,'speed multiplier');
 await page.locator('#runButton').click(); await until(async()=>(await state()).simulatedSeconds>=3,'running');
 await page.locator('#runButton').click(); await until(async()=>!(await state()).isRunning,'pause');
 const tick=(await state()).tick; await page.waitForTimeout(200); assert.equal((await state()).tick,tick);
 await mkdir('artifacts',{recursive:true}); await page.screenshot({path:'artifacts/viewer-activities.png',fullPage:true});
 console.log('PASS map, graphs, activity/plan/decision inspection, step, playback and pause');
 await page.locator('#configForm [name="seed"]').fill('123');
 await page.locator('#configForm [name="eatingDurationSeconds"]').fill('1.5');
 await page.locator('#applyButton').click(); await until(async()=>(await state()).config.seed===123,'configuration applies');
 assert.equal((await state()).config.eatingDurationSeconds,1.5);
 console.log('PASS editable seed, simulated-time parameters and reset');

 const asynchronous={...abundant,decisionPolicy:'Asynchronous',demoDecisionDelaySeconds:3};
 await reset(asynchronous); await page.reload();
 await until(async()=>await page.locator('#statusBadge').innerText()==='Paused','async reset shown');
 await page.locator('#runButton').click();
 await until(async()=>{const s=await state();return s.simulatedSeconds>=.2&&s.animals.every(a=>a.decisionPending);},'concurrent asynchronous requests');
 assert.equal((await state()).isWaitingForDecisions,false);
 const asyncGeneration=(await state()).generation;
 await page.locator('#resetButton').click(); await until(async()=>(await state()).generation!==asyncGeneration,'reset during async work');
 assert.equal((await state()).tick,0); assert.ok((await state()).animals.every(a=>!a.decisionPending));
 console.log('PASS asynchronous computation advances time; reset stays responsive with concurrent requests');

 const scheduled={...abundant,decisionPolicy:'Scheduled',decisionLatencySeconds:.5,demoDecisionDelaySeconds:3};
 await reset(scheduled); await page.reload(); await until(async()=>await page.locator('#statusBadge').innerText()==='Paused','scheduled reset shown');
 await page.locator('#runButton').click(); await until(async()=>(await state()).isWaitingForDecisions,'scheduled late-result barrier');
 const scheduledState=await state(); assert.ok(Math.abs(scheduledState.simulatedSeconds-.5)<1e-8);
 assert.ok(scheduledState.animals.every(a=>a.decisionPending&&Math.abs(a.decisionApplyAt-.5)<1e-8));
 await until(async()=>/Waiting/.test(await page.locator('#statusBadge').innerText()),'waiting badge');
 await page.locator('#entitySelect').selectOption({label:'Animal 11'});
 await until(async()=>/Computing/.test(await page.locator('#inspector').innerText()),'pending request inspection');
 await page.screenshot({path:'artifacts/viewer-decisions.png',fullPage:true});
 await page.locator('#runButton').click(); await until(async()=>(await state()).executionState==='Paused','pause while waiting');
 const pendingGeneration=(await state()).generation;
 await page.locator('#resetButton').click(); await until(async()=>(await state()).generation!==pendingGeneration,'reset while scheduled request blocked');
 console.log('PASS scheduled application boundary, late-result waiting, inspection, pause and reset');

 const synchronous={...abundant,decisionPolicy:'Synchronous',demoDecisionDelaySeconds:1};
 await reset(synchronous); await page.reload(); await until(async()=>await page.locator('#statusBadge').innerText()==='Paused','sync reset shown');
 await page.locator('#stepButton').click(); await until(async()=>(await state()).isWaitingForDecisions,'synchronous step wait');
 const sync=await state(); assert.equal(sync.tick,0); assert.equal(sync.stepPending,true); assert.ok(sync.animals.every(a=>a.decisionPending));
 await until(async()=>(await state()).tick===1,'synchronous computation resumes step');
 assert.equal((await state()).stepPending,false); assert.equal((await state()).isRunning,false);
 console.log('PASS synchronous concurrent decisions suspend at the boundary, then complete exactly one step');
 await page.setViewportSize({width:900,height:1000}); await page.waitForTimeout(150); assert.equal(await page.locator('#worldCanvas').isVisible(),true);
 assert.deepEqual(errors,[]); console.log('PASS responsive viewport and no browser exceptions');
} finally {
 await api.post('/api/control',{data:{command:'speed',speed:1}}); await reset(abundant); await browser?.close(); await api.dispose();
}
