// Requires playwright-core and a headless Chromium executable in CHROMIUM.
// Run from the project root after a Web release. Never start a desktop browser.
const { chromium } = require('playwright-core');
const { spawn } = require('node:child_process');
const { once } = require('node:events');
const { createInterface } = require('node:readline');

async function smoke() {
  const root = `Builds/${process.env.SILTLINE_RELEASE_FOLDER || 'Platforms'}`;
  const server = spawn('python3', [`${root}/Web/serve_web.py`, '--port', '0'],
    { stdio: ['ignore', 'pipe', 'inherit'] });
  let browser;
  try {
    const [url] = await Promise.race([
      once(createInterface({ input: server.stdout }), 'line'),
      once(server, 'exit').then(([code, signal]) => {
        throw Error(`serve_web.py exited before printing its URL (${signal ?? `code ${code}`})`);
      }),
    ]);
    if (!/^http:\/\/127\.0\.0\.1:\d+\/$/.test(url)) throw Error('Expected local Web release');
    browser = await chromium.launch({ executablePath: process.env.CHROMIUM, headless: true,
      args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--enable-webgl'] });
    const page = await browser.newPage({ viewport: { width: 1100, height: 750 } });
    await page.addInitScript(() => {
      // Observe browser playback without replacing any audio or changing the mix.
      window.playedClips = 0;
      window.fieldBlocks = 0;
      window.fieldPeak = 0;
      const start = AudioBufferSourceNode.prototype.start;
      AudioBufferSourceNode.prototype.start = function (...args) {
        const result = start.apply(this, args);
        if (this.buffer?.duration > 0 && this.context.state === 'running') window.playedClips++;
        if (this.buffer?.length === 1024 && this.buffer.numberOfChannels === 2 && this.context.state === 'running') {
          window.fieldBlocks++;
          for (let ch=0; ch<2; ++ch)
            for (const value of this.buffer.getChannelData(ch))
              window.fieldPeak = Math.max(window.fieldPeak, Math.abs(value));
        }
        return result;
      };
    });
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
    await page.waitForFunction(() => document.querySelector('#unity-loading-container')?.style.display === 'none',
      null, { timeout: 240000 });
    if (!await canvas.evaluate(c => !!c.getContext('webgl2'))) throw Error('WebGL 2 unavailable');
    // The Web loader finishes before the Unity splash and scene initialization.
    const ready = page.waitForEvent('console', { timeout: 120000,
      predicate: msg => /Siltline focus back|Siltline rendering: frame/.test(msg.text()) });
    await canvas.click({ position: { x: 12, y: 12 } });
    await ready;
    for (const phase of ['Menu', 'Setup', 'Match']) {
      if (phase !== 'Menu') await page.keyboard.press('Enter', { delay: 900 });
      await page.evaluate(n => new Promise(resolve => {
        function frame() { if (--n <= 0) resolve(); else requestAnimationFrame(frame); }
        requestAnimationFrame(frame);
      }), phase === 'Match' ? 60 : 20);
      await canvas.screenshot({ path: `${root}/Web${phase}.png`, timeout: 60000 });
    }
    const clips = await page.evaluate(() => window.playedClips);
    console.log('Browser audio buffer starts:', clips);
    const [blocks, peak] = await page.evaluate(() => [window.fieldBlocks, window.fieldPeak]);
    console.log('Stereo field blocks:', blocks, 'peak:', peak);
    if (!(blocks && peak > 0 && peak < 1)) throw Error('No valid field audio');
    if (errors.size) throw Error([...errors].join('\n').slice(0, 2000));
    console.log('WebGL 2 startup and input complete. Review WebMenu, WebSetup and WebMatch captures.');
  } finally {
    server.kill();
    await browser?.close();
  }
}
smoke().catch(error => { console.error(error); process.exitCode = 1; });
