function attachmentName(disposition) {
  const encoded = /(?:^|;)\s*filename\*=UTF-8'[^']*'([^;]+)/i.exec(disposition)?.[1];
  if (encoded) {
    try { return decodeURIComponent(encoded.trim()); } catch { /* Use the plain filename. */ }
  }
  const plain = /(?:^|;)\s*filename=(?:"([^"]+)"|([^;]+))/i.exec(disposition);
  return (plain?.[1] ?? plain?.[2])?.trim();
}

function download(file) {
  const link = document.createElement('a');
  link.href = URL.createObjectURL(file.blob);
  link.download = file.name;
  document.body.append(link);
  link.click();
  link.remove();
  setTimeout(() => URL.revokeObjectURL(link.href), 1000);
}

function fileSize(bytes) {
  if (bytes < 1024) return `${bytes} B`;
  const units = ['KiB', 'MiB', 'GiB'];
  let size = bytes / 1024;
  let unit = 0;
  while (size >= 1024 && unit < units.length - 1) {
    size /= 1024;
    unit++;
  }
  return `${size.toLocaleString(undefined, { maximumFractionDigits: 1 })} ${units[unit]}`;
}

export function exportBounds(fields) {
  const parameters = new URLSearchParams();
  for (const name of ['from', 'to']) {
    const value = fields.get(name);
    if (value) parameters.set(name, value);
  }
  if (parameters.has('from') && parameters.has('to') && Number(parameters.get('from')) >= Number(parameters.get('to'))) {
    throw Error('The end of the range must be after its start.');
  }
  return parameters;
}

export function bindExport(form, buildParameters, { extraFilters = [], onDownload } = {}) {
  const status = form.querySelector('[role=status]');
  const submitButtons = form.querySelectorAll('button[type=submit]');
  let prepared = null;
  let pending = null;

  function message(text, isError = false) {
    status.textContent = text;
    status.toggleAttribute('data-error', isError);
  }

  function invalidate() {
    prepared = null;
    pending?.abort();
    message('');
  }

  form.addEventListener('input', invalidate);
  for (const filter of extraFilters) filter.addEventListener('change', invalidate);

  form.addEventListener('submit', async event => {
    event.preventDefault();
    if (pending) return;
    const preview = event.submitter?.value === 'preview';
    const request = new AbortController();
    try {
      const parameters = buildParameters(new FormData(form));
      const url = new URL(form.action);
      url.search = parameters.toString();
      if (prepared?.url !== url.href) {
        pending = request;
        for (const button of submitButtons) button.disabled = true;
        message('Preparing export…');
        const response = await fetch(url, { cache: 'no-store', signal: request.signal });
        if (!response.ok) {
          const result = await response.json().catch(() => null);
          throw Error(result?.detail || result?.error || `Export failed (${response.status}).`);
        }
        const name = attachmentName(response.headers.get('Content-Disposition') || '');
        if (!name) throw Error('The export response did not include a filename.');
        const blob = await response.blob();
        if (request.signal.aborted) return;
        prepared = { url: url.href, name, blob, headers: response.headers };
      }

      if (preview) {
        message(`${prepared.name} · ${fileSize(prepared.blob.size)} ready to download.`);
      } else {
        download(prepared);
        onDownload?.(prepared.headers);
        message(`Downloaded ${prepared.name}.`);
        prepared = null;
      }
    } catch (failure) {
      if (!request.signal.aborted) message(failure.message, true);
    } finally {
      pending = null;
      for (const button of submitButtons) button.disabled = false;
    }
  });
  return invalidate;
}
