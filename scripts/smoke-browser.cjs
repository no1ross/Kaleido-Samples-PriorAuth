const assert = require('node:assert/strict');
const { createServer } = require('node:http');
const { readFile } = require('node:fs/promises');
const { join, resolve, extname, sep } = require('node:path');
const { chromium } = require('../ui/node_modules/playwright');

const root = resolve(__dirname, '../ui/dist/priorauth-ui/browser');
const mime = { '.js': 'text/javascript', '.css': 'text/css', '.svg': 'image/svg+xml', '.ico': 'image/x-icon', '.html': 'text/html' };
const server = createServer(async (request, response) => {
  try {
    const pathname = new URL(request.url, 'http://localhost:4200').pathname;
    const file = resolve(root, `.${decodeURIComponent(pathname)}`);
    if (file !== root && !file.startsWith(root + sep)) {
      response.writeHead(403).end();
      return;
    }
    const target = extname(pathname) ? file : join(root, 'index.html');
    const body = await readFile(target);
    response.writeHead(200, { 'Content-Type': mime[extname(target)] ?? 'application/octet-stream', 'Cache-Control': 'no-store' }).end(body);
  } catch {
    response.writeHead(404).end();
  }
});

async function answerQuestions(page) {
  const form = page.locator('priorauth-information-request-form');
  const selected = {
    BodyPart: 'Knee', Laterality: 'Left', Contrast: 'WithoutContrast',
    ClinicalIndication: 'Other', XrayCompleted: 'Yes', RedFlags: 'None', Attested: 'Yes'
  };
  for (let pass = 0; pass < 8; pass++) {
    const count = await form.locator('.information-request__item').count();
    for (let index = 0; index < count; index++) {
      const item = form.locator('.information-request__item').nth(index);
      const radios = item.locator('input[type="radio"]');
      if (await radios.count() && !(await item.locator('input:checked').count())) {
        const name = await radios.first().getAttribute('name');
        const labels = item.locator('label.information-request__option');
        const wanted = selected[name];
        let chosen = labels.first();
        if (wanted) {
          for (let option = 0; option < await labels.count(); option++) {
            if ((await labels.nth(option).innerText()).toLowerCase().includes(wanted.toLowerCase())) {
              chosen = labels.nth(option);
              break;
            }
          }
        }
        await chosen.locator('input').click();
      } else if (await item.locator('input[type="checkbox"]').count() && !(await item.locator('input:checked').count())) {
        await item.locator('input[type="checkbox"]').first().click();
      } else if (await item.locator('textarea').count()) {
        await item.locator('textarea').fill('Sample clinical detail');
      } else if (await item.locator('input[type="date"]').count()) {
        await item.locator('input[type="date"]').fill(new Date(Date.now() - 7 * 86400000).toISOString().slice(0, 10));
      } else if (await item.locator('input[type="number"]').count()) {
        await item.locator('input[type="number"]').fill('6');
      } else if (await item.locator('input[type="text"]').count()) {
        await item.locator('input[type="text"]').fill('Sample answer');
      }
    }
    if (await form.locator('button.primary-button').isEnabled()) break;
  }
  if (!(await form.locator('button.primary-button').isEnabled())) {
    throw new Error('The questionnaire was not ready to submit.');
  }
  const result = page.waitForResponse(response =>
    response.request().method() === 'POST' && new URL(response.url()).pathname.startsWith('/processes/steps/'),
    { timeout: 30000 }
  );
  await form.locator('button.primary-button').click();
  await result;
  await page.waitForTimeout(100);
}

async function main() {
  const password = process.env.PRIORAUTH_DEMO_PASSWORD;
  if (!password) throw new Error('The local Keycloak demo-user password is required in the process environment.');
  await new Promise((resolveReady, reject) => server.once('error', reject).listen(4200, '127.0.0.1', resolveReady));
  const browser = await chromium.launch({ channel: 'msedge', headless: true });
  try {
    const page = await browser.newPage();
    const errors = [];
    let stage = 'loading the login page';
    page.on('pageerror', error => errors.push(error.message));
    page.on('requestfailed', request => {
      const url = new URL(request.url());
      if (url.hostname === 'localhost') console.error(`Browser request failed: ${request.method()} ${url.origin}${url.pathname} ${request.failure()?.errorText}`);
    });
    try {
      await page.goto('http://localhost:4200/', { waitUntil: 'domcontentloaded' });
      await page.getByRole('button', { name: 'Sign in' }).click();
      stage = 'redirecting to Keycloak';
      await page.waitForURL(/localhost:8180\/realms\/priorauth/, { timeout: 30000 });
      await page.locator('#username').fill('bob');
      await page.locator('#password').fill(password);
      await page.locator('#kc-login').click();
      stage = 'returning to the signed-in home page';
      await page.getByRole('heading', { name: 'The next step is always yours to discover.' }).waitFor({ timeout: 30000 });
      await page.getByRole('button', { name: 'Start prior authorization' }).click();
      stage = 'starting Intake and presenting the next action';
      await page.waitForURL(/\/process\/[0-9a-f-]{36}$/i, { timeout: 30000 });
      await page.getByRole('button', { name: /validate member/i }).waitFor({ timeout: 30000 });
      stage = 'searching and capturing a requested service';
      await page.getByRole('button', { name: /capture requested service/i }).click();
      await page.getByRole('searchbox', { name: 'Search procedure codes' }).fill('73721');
      await page.getByRole('button', { name: 'Search', exact: true }).click();
      await page.locator('.lookup .result').first().click({ timeout: 30000 });
      await page.locator('.step form button[type="submit"]').click();
      stage = 'following the Intake-to-Radiology handoff';
      await page.getByRole('heading', { name: /validate member/i }).waitFor({ timeout: 30000 });
      stage = 'searching for and validating a member';
      await page.getByRole('searchbox', { name: 'Search members' }).fill(process.env.PRIORAUTH_SMOKE_MEMBER_NUMBER);
      await page.getByRole('button', { name: 'Search', exact: true }).click();
      await page.locator('.lookup .result').filter({ hasText: process.env.PRIORAUTH_SMOKE_MEMBER_EFFECTIVE_DATE }).first().click({ timeout: 30000 });
      await page.locator('#dateOfService').fill(new Date(Date.now() + 14 * 24 * 60 * 60 * 1000).toISOString().slice(0, 10));
      await page.locator('.step form button[type="submit"]').click();
      stage = 'capturing the validated member';
      await page.getByRole('heading', { name: /capture member/i }).waitFor({ timeout: 30000 });
      await page.locator('.step form button[type="submit"]').click();
      stage = 'presenting the first Radiology questionnaire';
      await page.locator('priorauth-information-request-form').waitFor({ timeout: 30000 });
      await answerQuestions(page);
      stage = 'searching and capturing the requesting provider';
      await page.getByRole('button', { name: /capture requesting provider/i }).waitFor({ timeout: 30000 });
      await page.getByRole('button', { name: /capture requesting provider/i }).click();
      await page.getByRole('button', { name: 'Search', exact: true }).click();
      await page.locator('.lookup .result').first().click({ timeout: 30000 });
      await page.locator('.step form button[type="submit"]').click();
      await page.getByRole('button', { name: /capture servicing provider/i }).waitFor({ timeout: 30000 });
      stage = 'selecting the servicing facility';
      await page.getByRole('button', { name: /capture servicing provider/i }).click();
      await page.getByRole('button', { name: 'Search', exact: true }).click();
      const inNetwork = page.locator('.lookup .result').filter({ hasText: 'isInNetwork: true' });
      await page.locator('.lookup .result').first().waitFor({ timeout: 30000 });
      await (await inNetwork.count() ? inNetwork.first() : page.locator('.lookup .result').first()).click();
      await page.locator('.step form button[type="submit"]').click();
      stage = 'answering clinical questions and reviewing the request';
      await page.locator('priorauth-information-request-form').waitFor({ timeout: 30000 });
      for (let round = 0; round < 10; round++) {
        const form = page.locator('priorauth-information-request-form');
        if (!(await form.count())) break;
        await answerQuestions(page);
        await page.waitForTimeout(300);
      }
      await page.getByRole('button', { name: /review prior authorization/i }).waitFor({ timeout: 30000 });
      await page.getByRole('button', { name: /review prior authorization/i }).click();
      await page.locator('.step form button[type="submit"]').click();
      stage = 'attesting and submitting the request';
      await page.locator('priorauth-information-request-form').waitFor({ timeout: 30000 });
      await answerQuestions(page);
      await page.getByText('No further actions are available for this request.').waitFor({ timeout: 30000 });
      assert.deepEqual(errors, []);
      console.log('Browser PKCE smoke passed: Keycloak login, process-led Intake-to-Radiology flow, questions, providers, review and submission.');
    } catch (error) {
      const url = new URL(page.url());
      console.error(`Browser stage: ${stage}; origin/path: ${url.origin}${url.pathname}; page errors: ${errors.length}.`);
      if (stage === 'starting Intake and presenting the next action') {
        const alert = await page.locator('.home-hero__error').allTextContents();
        console.error(`Intake screen error: ${alert.map(text => text.slice(0, 180)).join(' | ') || 'none'}`);
        const button = await page.locator('.home-hero__actions button').first().textContent();
        console.error(`Intake button label: ${button?.trim()}`);
      }
      if (stage === 'answering clinical questions and reviewing the request') {
        const labels = await page.locator('.actions button').allTextContents();
        console.error(`Current actions: ${labels.map(text => text.trim()).join(' | ')}; errors: ${await page.locator('.workspace .error').count()}; questionnaire: ${await page.locator('priorauth-information-request-form').count()}`);
      }
      throw error;
    }
  } finally {
    await browser.close();
  }
}

main().catch(error => {
  console.error(error.message);
  process.exitCode = 1;
}).finally(() => server.close());
