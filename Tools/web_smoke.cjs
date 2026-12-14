// Requires playwright-core and a headless Chromium executable in CHROMIUM.
// Run from the project root after a Web release. Never start a desktop browser.
const { chromium } = require('playwright-core');
const { spawn } = require('node:child_process');
const { once } = require('node:events');

async function smoke() {
  const root = 'Builds/Platforms';
  const server = spawn('python3', [`${root}/Web/serve_web.py`, '--port', '0'],
    { stdio: ['ignore', 'pipe', 'inherit'] });
  let browser;
  try {
    const [line] = await once(server.stdout, 'data');
    const url = line.toString().trim();
    if (!/^http:\/\/127\.0\.0\.1:\d+\/$/.test(url)) throw Error('Expected local Web release');
    browser = await chromium.launch({ executablePath: process.env.CHROMIUM, headless: true,
      args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--enable-webgl'] });
    const page = await browser.newPage({ viewport: { width: 1100, height: 750 } });
    const errors = new Set();
    page.on('pageerror', error => errors.add(String(error)));
    page.on('console', msg => {
      const text = msg.text();
      if (msg.type() === 'error' || /(?:Exception:|RuntimeError|abort\()/i.test(text)) errors.add(text);
      console.log(msg.type(), text.slice(0, 600));
    });
    page.on('dialog', async dialog => { errors.add(dialog.message()); await dialog.dismiss(); });
    await page.goto(url);
    const canvas = page.locator('#unity-canvas');
    await page.waitForFunction(() => document.querySelector('#unity-loading-bar')?.style.display === 'none',
      null, { timeout: 240000 });
    if (!await canvas.evaluate(c => !!c.getContext('webgl2'))) throw Error('WebGL 2 unavailable');
    await canvas.focus();
    for (const phase of ['Menu', 'Setup', 'Match']) {
      if (phase !== 'Menu') await page.keyboard.press('Enter', { delay: 250 });
      await page.evaluate(n => new Promise(resolve => {
        function frame() { if (--n <= 0) resolve(); else requestAnimationFrame(frame); }
        requestAnimationFrame(frame);
      }), phase === 'Match' ? 120 : 35);
      await canvas.screenshot({ path: `${root}/Web${phase}.png`, timeout: 60000 });
    }
    if (errors.size) throw Error([...errors].join('\n').slice(0, 2000));
    console.log('WebGL 2 startup and input complete. Review WebMenu, WebSetup and WebMatch captures.');
  } finally {
    server.kill();
    await browser?.close();
  }
}
smoke().catch(error => { console.error(error); process.exitCode = 1; });
