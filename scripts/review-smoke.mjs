import { chromium } from 'playwright';
import { readFile } from 'node:fs/promises';
import assert from 'node:assert/strict';

const origin = process.env.PROJECTSIM_URL || 'http://127.0.0.1:5272';
const browser = await chromium.launch({ channel: 'msedge', headless: true });
try {
  const page = await browser.newPage();
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  page.setDefaultTimeout(90000);
  async function markdown(button) {
    const [download] = await Promise.all([page.waitForEvent('download'), button.click()]);
    const text = await readFile(await download.path(), 'utf8');
    assert.match(text, /^# ProjectSim/);
    assert.doesNotMatch(text, /sk-[a-zA-Z0-9_-]{16,}|Bearer [^ ]+|[A-Z]:\\Users\\/);
    return text;
  }
  await page.goto(origin);
  const review = page.locator('#reviewExport');
  await review.waitFor();
  assert.equal(await review.locator('[name=range]').inputValue(), '7');
  await review.getByText('Preview size').click();
  await review.getByText(/ready to download/).waitFor();
  const output = await markdown(review.getByText('Download review'));
  for (const heading of ['Nuläge', 'Konfiguration', 'Uppmätt utveckling', 'Individuella höjdpunkter', 'Krönika'])
    assert.ok(output.includes('## ' + heading), heading);
  assert.equal(await review.locator('option[value=previous]').isDisabled(), false);
  await page.goto(origin + '/chronicle/');
  const report = await markdown(page.getByText('Download this revision'));
  assert.match(report, /revision=\d+/);
  assert.match(report, /#### Underlag/);
  assert.deepEqual(errors, []);
  console.log('PASS World Review preview, download, section headings, previous marker and individual Chronicle download');
} finally {
  await browser.close();
}
