import { bindExport, exportBounds } from '../export.js';

'use strict';

const $ = id => document.getElementById(id);
const invalidateArchiveExport = bindExport($('chronicleExport'), fields => {
  const parameters = exportBounds(fields);
  if (fields.get('scope') === 'current') parameters.set('level', $('level').value);
  return parameters;
}, { extraFilters: [$('level')] });
const levelNames = { period: 'Period', daily: 'Daily', weekly: 'Weekly', monthly: 'Monthly' };
let status = null;
let reportList = [];
let selectedId = null;
let selectedRevision = null;
let listVersion = null;
let loading = false;
let busy = false;
let refreshTimer;

function element(tag, text, className) {
  const node = document.createElement(tag);
  if (text != null) node.textContent = text;
  if (className) node.className = className;
  return node;
}
function number(value) {
  return value == null ? '—' : Number(value).toLocaleString('en-GB', { maximumFractionDigits: 2 });
}
function utc(value) {
  if (!value) return '—';
  const date = new Date(value);
  return Number.isNaN(date.valueOf()) ? '—' : date.toISOString().replace('T', ' ').replace(/\.\d{3}Z$/, ' UTC');
}
function simulated(seconds) {
  if (seconds == null || !Number.isFinite(Number(seconds))) return '—';
  const length = status?.dayLengthSeconds || 86400;
  const day = Math.floor(seconds / length) + 1;
  const hour = (seconds % length) / length * 24;
  const hours = Math.floor(hour);
  const minutes = Math.floor((hour - hours) * 60 + .000001);
  return `Day ${number(day)} ${String(hours).padStart(2, '0')}:${String(minutes).padStart(2, '0')}`;
}
function period(start, end) {
  return `${simulated(start)} – ${simulated(end)}`;
}
function error(message) {
  $('error').textContent = message || '';
  $('error').hidden = !message;
}
async function api(path, body) {
  const response = await fetch('/api/chronicle' + path, {
    method: body === undefined ? 'GET' : 'POST',
    headers: body === undefined ? {} : { 'Content-Type': 'application/json' },
    body: body === undefined ? undefined : JSON.stringify(body)
  });
  const result = await response.json().catch(() => null);
  if (!response.ok) {
    const failure = Error(result?.error || result?.detail || 'Historian request failed (' + response.status + ').');
    failure.blockers = result?.blockers || [];
    throw failure;
  }
  return result;
}
function setBusy(value) {
  busy = value;
  for (const button of document.querySelectorAll('button[data-action], #previewBackfill, #startBackfill')) button.disabled = value || button.dataset.unavailable === 'true';
}
async function action(work) {
  if (busy) return;
  setBusy(true);
  error('');
  try {
    await work();
    await refresh();
    if (selectedId) await loadReport(selectedId, selectedRevision);
  } catch (failure) {
    error(failure.message);
    if (failure.blockers?.length) renderBlockers($('error'), failure.blockers);
  } finally { setBusy(false); }
}
function unavailableForAction(state) {
  return status?.credentialStatus !== 'ready' || status?.state === 'disabled' ||
    ['generating', 'queued', 'dependency_blocked', 'disabled', 'history_unavailable'].includes(state);
}
function generationButton(entry) {
  const regenerate = entry.state === 'needs_regeneration';
  const button = element('button', regenerate ? 'Regenerate' : ['failed', 'no_evidence'].includes(entry.state) ? 'Retry' : 'Generate');
  button.type = 'button';
  button.dataset.action = 'generate';
  button.dataset.unavailable = String(unavailableForAction(entry.state) || Boolean(entry.blockers?.length));
  button.disabled = busy || button.dataset.unavailable === 'true';
  button.addEventListener('click', () => action(async () => {
    if (regenerate) await api('/reports/' + encodeURIComponent(entry.id) + '/regenerate', {});
    else await api('/generate', { level: entry.level, start: entry.start });
    $('actionStatus').textContent = (levelNames[entry.level] || entry.level) + ' report queued for ' + period(entry.start, entry.end) + '.';
  }));
  return button;
}
function renderBlockers(container, blockers) {
  const details = element('details', null, 'dependency-details');
  details.open = true;
  details.append(element('summary', 'Blocking source reports (' + blockers.length + ')'));
  const list = element('ul', null, 'dependency-list');
  for (const blocker of blockers) {
    const item = element('li');
    const description = element('div');
    description.append(element('span', (levelNames[blocker.level] || blocker.level) + ' · ' + period(blocker.start, blocker.end)));
    description.append(element('small', (blocker.state || 'missing').replaceAll('_', ' ') +
      (blocker.retryAtUtc ? ' · Retry after ' + utc(blocker.retryAtUtc) : '') +
      (blocker.error ? ' · ' + blocker.error : '')));
    item.append(description);
    if (blocker.blockers?.length) renderBlockers(description, blocker.blockers);
    if (['missing', 'failed', 'retry_pending', 'no_evidence', 'needs_regeneration'].includes(blocker.state))
      item.append(generationButton(blocker));
    list.append(item);
  }
  details.append(list);
  container.append(details);
}
function renderRevisionControls(container, report, revisions) {
  const revision = report.revision || 1;
  const toolbar = element('div', null, 'revision-toolbar');
  const label = element('label', 'Revision');
  const select = element('select');
  select.setAttribute('aria-label', 'Report revision');
  for (const version of revisions.revisions || []) {
    const option = element('option', 'Revision ' + (version.revision || 1) + ' · ' + utc(version.generatedAtUtc));
    option.value = String(version.revision || 1);
    select.append(option);
  }
  select.value = String(revision);
  select.addEventListener('change', () => loadReport(report.id, Number(select.value)));
  label.append(select);
  toolbar.append(label);
  const revisionExport = element('form', null, 'export-form');
  revisionExport.action = '/api/export/chronicle';
  const download = element('button', 'Download this revision');
  download.type = 'submit';
  const exportStatus = element('p', null, 'export-status');
  exportStatus.setAttribute('role', 'status');
  revisionExport.append(download, exportStatus);
  bindExport(revisionExport, () => new URLSearchParams({ id: report.id, revision }));
  toolbar.append(revisionExport);
  if (revision !== revisions.latestRevision) {
    const latest = element('button', 'Read latest revision');
    latest.type = 'button';
    latest.addEventListener('click', () => loadReport(report.id));
    toolbar.append(latest);
  }
  if (revisions.affected) {
    const regenerate = element('button', 'Regenerate affected report');
    regenerate.type = 'button';
    regenerate.dataset.action = 'regenerate';
    regenerate.dataset.unavailable = String(!revisions.canRegenerate || unavailableForAction(''));
    regenerate.disabled = busy || regenerate.dataset.unavailable === 'true';
    regenerate.addEventListener('click', () => action(async () => {
      await api('/reports/' + encodeURIComponent(report.id) + '/regenerate', {});
      $('actionStatus').textContent = 'A new revision was queued. The existing revisions remain available.';
    }));
    toolbar.append(regenerate);
  }
  container.append(toolbar);
  if (revisions.affected) container.append(element('p', 'This report has incomplete or outdated source coverage. A new revision can be generated once its dependencies are complete.', 'muted'));
  if (revisions.blockers?.length) renderBlockers(container, revisions.blockers);
}

function renderStatus() {
  $('status').textContent = (status.state || 'Ready').replaceAll('_', ' ');
  $('credentials').textContent = status.credentialStatus === 'ready'
    ? 'Dedicated ProjectSim API credential configured.'
    : `API credential status · ${status.credentialStatus || 'Unavailable'}`;
  $('persisted').textContent = simulated(status.persistedSimulatedSeconds);
  $('lastSuccess').textContent = utc(status.lastSuccessfulAtUtc);
  $('latest').hidden = !status.latestReport;
  const usage = status.usage || {};
  $('requests').textContent = `${number(usage.requests)} total · ${number(usage.requestsToday)} / ${number(usage.dailyLimit)} today`;
  $('tokens').textContent = `${number(usage.inputTokens)} / ${number(usage.outputTokens)}${usage.unmeteredRequests ? ' · ' + number(usage.unmeteredRequests) + ' requests with unknown usage' : ''}`;
  $('costRow').hidden = usage.estimatedCost == null;
  $('cost').textContent = usage.estimatedCost == null ? '—' : `${Number(usage.estimatedCost).toLocaleString('en-GB', { maximumFractionDigits: 6 })} USD`;
  const schedules = $('schedules');
  schedules.replaceChildren();
  for (const level of status.levels || []) {
    const node = element('section', null, 'schedule');
    node.append(element('strong', levelNames[level.id] || level.id));
    node.append(element('p', `${level.enabled ? 'Enabled' : 'Disabled'} · Every ${number(level.intervalSimulatedSeconds / (status.dayLengthSeconds || 86400))} simulated days`, 'muted'));
    node.append(element('p', `Next period ends ${simulated(level.nextEnd)} · ${number(level.missingCount)} missing reports`, 'muted'));
    if (level.unavailableCount)
      node.append(element('p', number(level.unavailableCount) + ' completed periods have unavailable journal history.', 'muted'));
    const missing = element('ul', null, 'missing-periods');
    for (const entry of level.latestMissing || []) {
      const row = element('li');
      const details = element('span', period(entry.start, entry.end));
      details.append(element('small', `${(entry.state || 'Missing').replaceAll('_', ' ')}${entry.retryAtUtc ? ' · Retry after ' + utc(entry.retryAtUtc) : ''}${entry.error ? ' · ' + entry.error : ''}`));
      row.append(details);
      const content = element('div', null, 'period-details');
      content.append(details);
      row.replaceChildren(content);
      if (entry.blockers?.length) renderBlockers(content, entry.blockers);
      if (level.enabled) row.append(generationButton({ ...entry, level: level.id }));
      missing.append(row);
    }
    node.append(missing);
    schedules.append(node);
  }
  const affected = $('affectedReports');
  affected.replaceChildren();
  $('affectedPanel').hidden = !status.affectedReportCount;
  $('affectedCount').textContent = number(status.affectedReportCount) + ' existing reports need a new revision after their dependencies are complete.';
  for (const report of status.affectedReports || []) {
    const item = element('li');
    const button = element('button', (levelNames[report.level] || report.level) + ' · ' + period(report.start, report.end));
    button.type = 'button';
    button.addEventListener('click', () => loadReport(report.id));
    item.append(button);
    affected.append(item);
  }
  const backfill = status.backfill || {};
  $('backfillStatus').textContent = `${number(backfill.pending)} historical requests queued. ${number((status.levels || []).reduce((sum, level) => sum + (level.missingCount || 0), 0))} completed periods have missing reports. Requests run through the configured usage limits.`;
  const limit = Math.max(1, backfill.limit || 1);
  $('backfillLimit').max = String(limit);
  if (Number($('backfillLimit').value) > limit) $('backfillLimit').value = String(limit);
}
$('latest').addEventListener('click', async () => {
  const latest = status?.latestReport;
  if (!latest) return;
  if ($('level').value !== latest.level) {
    $('level').value = latest.level;
    invalidateArchiveExport();
  }
  try {
    await loadReport(latest.id);
    await loadReports();
  } catch (failure) { error(failure.message); }
});
function renderList() {
  $('reports').replaceChildren();
  $('emptyArchive').hidden = reportList.length > 0;
  for (const report of reportList) {
    const row = element('li');
    const button = element('button', null, 'report-choice');
    button.type = 'button';
    button.setAttribute('aria-current', String(report.id === selectedId));
    button.append(element('strong', report.title || `${levelNames[report.level] || report.level} report`));
    button.append(element('small', period(report.start, report.end)));
    button.addEventListener('click', () => loadReport(report.id));
    row.append(button);
    $('reports').append(row);
  }
}
async function loadReports(append = false) {
  const parameters = new URLSearchParams({ level: $('level').value, limit: '25' });
  if (append && reportList.length) parameters.set('before', String(reportList.at(-1).start));
  const reports = await api('/reports?' + parameters);
  reportList = append ? [...reportList, ...reports] : reports;
  $('older').hidden = reports.length < 25;
  if (!selectedId && reportList.length) await loadReport(reportList[0].id);
  renderList();
}
function observationList(container, title, observations) {
  if (!observations?.length) return;
  container.append(element('h3', title));
  const list = element('ul');
  for (const observation of observations) {
    const item = element('li');
    item.append(element('span', `${observation.classification || ''}${observation.significance && observation.significance !== 'ordinary' ? ' · ' + observation.significance : ''}`, 'classification'));
    item.append(document.createTextNode(observation.text || ''));
    const refs = [...(observation.metricIds || []), ...(observation.eventIds || []), ...(observation.periods || [])];
    if (refs.length) item.append(element('small', refs.join(' · '), 'references'));
    list.append(item);
  }
  container.append(list);
}
function textList(container, title, items) {
  if (!items?.length) return;
  container.append(element('h3', title));
  const list = element('ul');
  for (const text of items) list.append(element('li', text));
  container.append(list);
}
function renderStatistics(container, evidence) {
  const details = element('details');
  details.append(element('summary', 'Factual aggregate statistics'));
  const sampling = evidence.sampling || {};
  details.append(element('p', `${number(sampling.metricSamples)} metric samples · observed ${simulated(sampling.firstSampleSeconds)} – ${simulated(sampling.lastSampleSeconds)} · largest gap ${number(sampling.maximumGapSeconds)} simulated seconds`, 'muted'));
  if (evidence.statistics?.length) {
    const wrap = element('div', null, 'table-scroll');
    const table = element('table');
    const head = element('thead');
    const headings = element('tr');
    for (const label of ['Metric', 'Initial', 'Final', 'Min', 'Max', 'Sample average', 'Counter change', 'Samples / missing']) headings.append(element('th', label));
    head.append(headings);
    table.append(head);
    const body = element('tbody');
    for (const statistic of evidence.statistics) {
      const row = element('tr');
      const metric = element('td', statistic.metric);
      const dimensions = Object.entries(statistic.dimensions || {}).map(([key, value]) => `${key}=${value}`).join(', ');
      if (dimensions) metric.append(element('small', dimensions));
      metric.append(element('small', `${statistic.kind} · ${simulated(statistic.observedFromSeconds)} – ${simulated(statistic.observedToSeconds)}`));
      if (statistic.counterResets) metric.append(element('small', `${number(statistic.counterResets)} observed counter resets`));
      row.append(metric);
      for (const value of [statistic.initial, statistic.final, statistic.minimum, statistic.maximum, statistic.average, statistic.delta]) row.append(element('td', number(value)));
      row.append(element('td', `${number(statistic.sampleCount)} / ${number(statistic.missingSamples)}`));
      body.append(row);
    }
    table.append(body);
    wrap.append(table);
    details.append(wrap);
  } else details.append(element('p', 'No metric measurements available for this report.', 'muted'));
  textList(details, 'Sampling limitations', evidence.limitations);
  container.append(details);
}
function renderReport(report, revisions) {
  const article = $('report');
  const narrative = report.narrative || {};
  article.replaceChildren(element('h2', narrative.title || 'Report'));
  article.append(element('p', `${levelNames[report.level] || report.level} · ${period(report.start, report.end)}`, 'muted'));
  article.append(element('p', `Observed UTC coverage ${utc(report.atUtcStart)} – ${utc(report.atUtcEnd)} · Generated ${utc(report.generatedAtUtc)} · ${report.model || 'Unknown model'}`, 'muted'));
  if (revisions) renderRevisionControls(article, report, revisions);
  article.append(element('p', narrative.summary || '', 'summary'));
  observationList(article, 'Significant developments', narrative.significantDevelopments);
  observationList(article, 'Notable observations', narrative.notableObservations);
  observationList(article, 'Possible imbalances', narrative.possibleImbalances);
  observationList(article, 'Hypotheses', narrative.hypotheses);
  textList(article, 'Questions worth investigating', narrative.questionsWorthInvestigating);
  textList(article, 'Data limitations', narrative.dataLimitations);
  if (report.evidence) renderStatistics(article, report.evidence);
  const evidence = report.evidence || {};
  if (evidence.events?.length) {
    const events = element('details');
    events.append(element('summary', 'Referenced world events'));
    const list = element('ul');
    for (const event of evidence.events) {
      const item = element('li', event.type);
      item.append(element('small', `${simulated(event.simulatedSeconds)} · ${utc(event.atUtc)} · ${event.id}`));
      if (event.description) item.append(element('p', event.description));
      list.append(item);
    }
    events.append(list);
    article.append(events);
  }
  if (report.coverage?.length || report.sources?.length) {
    const details = element('details');
    details.append(element('summary', 'Source reports and interval coverage'));
    const sources = element('ul');
    for (const source of report.sources || []) {
      const item = element('li');
      const button = element('button', `${levelNames[source.level] || source.level} · ${period(source.start, source.end)}`);
      button.type = 'button';
      button.append(document.createTextNode(' · revision ' + (source.revision || 1)));
      button.addEventListener('click', () => loadReport(source.id, source.revision || 1));
      item.append(button);
      sources.append(item);
    }
    details.append(sources);
    const table = element('table');
    const head = element('thead');
    const headings = element('tr');
    for (const label of ['Interval', 'Source level', 'Coverage']) headings.append(element('th', label));
    head.append(headings);
    table.append(head);
    const body = element('tbody');
    for (const coverage of report.coverage || []) {
      const row = element('tr');
      row.append(element('td', period(coverage.start, coverage.end)), element('td', levelNames[coverage.level] || coverage.level || 'Factual history'), element('td', (coverage.state || '').replaceAll('_', ' ')));
      body.append(row);
    }
    table.append(body);
    const wrap = element('div', null, 'table-scroll');
    wrap.append(table);
    details.append(wrap);
    article.append(details);
  }
  article.append(element('p', `World ${report.worldId || '—'} · Timeline ${report.timelineId || '—'}`, 'muted references'));
}
async function loadReport(id, revision = null) {
  error('');
  try {
    const path = '/reports/' + encodeURIComponent(id);
    const [report, revisions] = await Promise.all([
      api(path + (revision ? '?revision=' + encodeURIComponent(revision) : '')),
      api(path + '/revisions')
    ]);
    selectedId = id;
    selectedRevision = revision;
    renderList();
    renderReport(report, revisions);
  } catch (failure) { error(failure.message); }
}
async function refresh() {
  if (loading) return;
  loading = true;
  try {
    const result = await api('');
    const version = result.lastSuccessfulAtUtc || '';
    const changed = listVersion !== version;
    status = result;
    renderStatus();
    if (changed || listVersion === null) {
      await loadReports();
      listVersion = version || '';
      if (selectedId) await loadReport(selectedId, selectedRevision);
    }
    error('');
  } catch (failure) { error(failure.message); }
  finally { loading = false; }
}
$('level').addEventListener('change', async () => {
  selectedId = null;
  selectedRevision = null;
  $('report').replaceChildren(element('p', 'Select a report to read its observations and factual statistics.', 'muted'));
  try { await loadReports(); } catch (failure) { error(failure.message); }
});
$('older').addEventListener('click', async () => {
  $('older').disabled = true;
  try { await loadReports(true); } catch (failure) { error(failure.message); }
  finally { $('older').disabled = false; }
});
$('backfillLimit').addEventListener('input', () => {
  $('startBackfill').hidden = true;
  $('backfillPreview').textContent = '';
});
$('previewBackfill').addEventListener('click', () => action(async () => {
  const limit = Number($('backfillLimit').value);
  if (!Number.isInteger(limit) || limit < 1 || limit > Number($('backfillLimit').max)) throw Error('Choose a batch size within the configured limit.');
  const result = await api('/backfill', { limit, preview: true });
  $('backfillPreview').textContent = `${number(result.requestCount)} requests in the proposed batch, from ${number(result.missingCount)} missing periods. ${result.message || ''}`;
  $('startBackfill').hidden = !result.requestCount || status.credentialStatus !== 'ready' || status.state === 'disabled';
}));
$('startBackfill').addEventListener('click', () => action(async () => {
  const result = await api('/backfill', { limit: Number($('backfillLimit').value), preview: false });
  $('backfillPreview').textContent = result.message || `${number(result.requestCount)} historical requests queued.`;
  $('startBackfill').hidden = true;
}));
await refresh();
refreshTimer = setInterval(refresh, 20000);
window.addEventListener('pagehide', () => clearInterval(refreshTimer));
