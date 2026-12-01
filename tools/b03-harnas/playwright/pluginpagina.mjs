// S-G3-29: pluginpagina "Metadata-suggesties" in Chromium, Firefox en WebKit (Playwright 1.63) tegen een wegwerp-Jellyfin met de plugin.
//
//   node pluginpagina.mjs '<json>'   (of '-' voor stdin)
//
// Invoer: {browser, url, gebruiker, wachtwoord, pagina ('JellyLeonMetadata'), acties?:[{kaart:'<begin van het item-ID>', knop:'Aannemen'|'Afwijzen'|'Bevestig'}],
//          schermfoto?:'<pad>', breedte?:1440}
// Uitvoer: één JSON-object: toestand, tekst, kaarten (tekst per kaart), verzoeken naar /media/v1/ en hun status, paginastatus,
// en per actie de overgebleven kaarten. Alleen voor ontwikkeling en CI, nooit tegen een echte server.
import { chromium, firefox, webkit } from 'playwright';
import fs from 'node:fs';

const BROWSERS = { chromium, firefox, webkit };
const [, , invoer] = process.argv;
const cfg = JSON.parse(invoer && invoer.trim().startsWith('{') ? invoer : fs.readFileSync(invoer === '-' ? 0 : invoer, 'utf8'));
const base = cfg.url.replace(/\/$/, '');

async function login(page) {
  await page.goto(base + '/web/', { waitUntil: 'domcontentloaded' });
  await page.waitForFunction(() => {
    const zichtbaar = (e) => !!e && e.offsetParent !== null;
    return zichtbaar(document.querySelector('#txtManualName')) || [...document.querySelectorAll('.btnManual')].some(zichtbaar);
  }, null, { timeout: 60000 });
  if (!(await page.locator('#txtManualName').isVisible().catch(() => false))) {
    await page.locator('.btnManual').filter({ visible: true }).first().click({ timeout: 8000 }).catch(() =>
      page.evaluate(() => [...document.querySelectorAll('.btnManual')].find((e) => e.offsetParent !== null)?.click()));
  }
  await page.locator('#txtManualName').waitFor({ state: 'visible', timeout: 20000 });
  await page.locator('#txtManualName').fill(cfg.gebruiker);
  await page.locator('#txtManualPassword').fill(cfg.wachtwoord);
  const verstuur = page.locator('.manualLoginForm button[type=submit]').filter({ visible: true }).first();
  if (await verstuur.count()) await verstuur.click({ timeout: 10000 }).catch(() => page.locator('#txtManualPassword').press('Enter'));
  else await page.locator('#txtManualPassword').press('Enter');
  await page.waitForFunction(() => {
    try { return JSON.parse(localStorage.getItem('jellyfin_credentials') || '{}').Servers?.some((s) => s.AccessToken); } catch { return false; }
  }, null, { timeout: 30000 });
}

const stand = (page) => page.evaluate(() => {
  const s = document.querySelector('#jlmStatus');
  return s ? { toestand: s.getAttribute('data-toestand'), tekst: s.textContent, melding: document.querySelector('#jlmMelding')?.textContent ?? '' } : null;
});
const kaarten = (page) => page.evaluate(() => [...document.querySelectorAll('#jlmLijst [data-conflict]')].map((k) => k.textContent));

const browser = await BROWSERS[cfg.browser].launch({ headless: true });
try {
  const context = await browser.newContext({ viewport: { width: cfg.breedte || 1440, height: 1000 }, locale: 'nl-NL' });
  const page = await context.newPage();
  const verzoeken = [];
  let paginaStatus = null;
  page.on('response', (r) => {
    const u = new URL(r.url());
    if (u.pathname.toLowerCase().startsWith('/media/v1/')) verzoeken.push({ methode: r.request().method(), pad: u.pathname, status: r.status() });
    if (u.pathname.toLowerCase() === '/web/configurationpage') paginaStatus = r.status();
  });
  await login(page);
  // Wacht tot de webclient na het aanmelden zelf naar het startscherm is gegaan; een eerdere navigatie wordt overschreven.
  await page.waitForFunction(() => /#\/home/.test(document.location.hash), null, { timeout: 30000 }).catch(() => {});
  verzoeken.length = 0;
  await page.goto(`${base}/web/#/configurationpage?name=${cfg.pagina || 'JellyLeonMetadata'}`, { waitUntil: 'domcontentloaded' });
  const uit = { browser: cfg.browser, acties: [] };
  try {
    await page.waitForFunction(() => {
      const s = document.querySelector('#jlmStatus');
      return !!s && s.getAttribute('data-toestand') && s.getAttribute('data-toestand') !== 'laden';
    }, null, { timeout: 30000 });
  } catch { /* de pagina kwam niet tot een toestand: dat is zelf de uitkomst */ }
  uit.stand = await stand(page);
  uit.kaarten = await kaarten(page);
  uit.pagina_status = paginaStatus;
  uit.adres_na_laden = await page.evaluate(() => document.location.hash);
  for (const actie of cfg.acties || []) {
    const kaart = page.locator('#jlmLijst [data-conflict]').filter({ hasText: actie.kaart }).first();
    const voor = (await kaarten(page)).length;
    await kaart.getByRole('button', { name: actie.knop, exact: false }).click({ timeout: 10000 });
    let weg = true;
    if (actie.knop !== 'Aannemen' || !actie.bevestig) {
      try { await page.waitForFunction((n) => document.querySelector('#jlmStatus').getAttribute('data-toestand') !== 'laden' && document.querySelectorAll('#jlmLijst [data-conflict]').length < n, voor, { timeout: 15000 }); } catch { weg = false; }
    }
    uit.acties.push({ ...actie, kaarten_over: (await kaarten(page)).length, kaart_weg: weg, stand: await stand(page) });
  }
  if (cfg.schermfoto) await page.screenshot({ path: cfg.schermfoto, fullPage: true });
  uit.verzoeken = verzoeken;
  console.log(JSON.stringify(uit));
} finally {
  await browser.close();
}
