// S-G3-29: pluginpagina "Metadata-suggesties" in Chromium, Firefox en WebKit (Playwright 1.63) tegen een wegwerp-Jellyfin met de plugin.
//
//   node pluginpagina.mjs '<json>'   (of '-' voor stdin)
//
// S-G3-16: voor de pagina Mediakwaliteit (pagina 'JellyLeonQuality') geeft u ook mee: tabs:['overzicht',…] (elk tabblad wordt geopend en
// uitgelezen: toestand, tekst, verzoeken en of de pagina horizontaal scrolt), layout:'modern'|'desktop-legacy' (de weergave van de
// webclient) en acties:[{tab, knop, waarde?}] (klik op een knop in het tabblad; waarde vult het eerste invoerveld).
// Invoer: {browser, url, gebruiker, wachtwoord, pagina ('JellyLeonMetadata'), acties?:[{kaart:'<begin van het item-ID>', knop:'Aannemen'|'Afwijzen'|'Bevestig'}],
//          schermfoto?:'<pad>', breedte?:1440}
// S-G4-16: pagina 'JellyLeonSegments' (Intro's en aftiteling): zelfde velden; een actie mag 'knoppen':[…] hebben en 'waarde' vult het eerste invoerveld en 'keuzes':{<id>:<waarde>} kiest in een keuzelijst.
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

// Tabbladpagina's: Mediakwaliteit (jlq, S-G3-16) en Intro's en aftiteling (jls, S-G4-16) delen de uitleesroutine.
const QUALITY = cfg.pagina === 'JellyLeonQuality' || cfg.pagina === 'JellyLeonSegments';
const VOORVOEGSEL = cfg.pagina === 'JellyLeonSegments' ? 'jls' : 'jlq';
const STATUS = QUALITY ? `#${VOORVOEGSEL}Status` : '#jlmStatus';
const stand = (page) => page.evaluate(([st, me]) => {
  const s = document.querySelector(st);
  return s ? { toestand: s.getAttribute('data-toestand'), tekst: s.textContent, melding: document.querySelector(me)?.textContent ?? '' } : null;
}, [STATUS, QUALITY ? `#${VOORVOEGSEL}Melding` : '#jlmMelding']);
const klaarMet = (page) => page.waitForFunction((st) => {
  const s = document.querySelector(st);
  return !!s && s.getAttribute('data-toestand') && s.getAttribute('data-toestand') !== 'laden';
}, STATUS, { timeout: 30000 }).catch(() => {});
const inhoud = (page) => page.evaluate((v) => ({
  tekst: document.querySelector(`#${v}Inhoud`)?.textContent ?? '',
  blokken: [...document.querySelectorAll(`#${v}Inhoud [data-blok]`)].map((b) => b.getAttribute('data-blok')),
  dekking: [...document.querySelectorAll(`#${v}Inhoud [data-dekking]`)].map((b) => b.getAttribute('data-dekking')),
  mediaguard: document.querySelector(`#${v}Inhoud [data-mediaguard]`)?.getAttribute('data-mediaguard') ?? null,
  zichtbare_tabs: [...document.querySelectorAll(`#${v}Tabs [data-tab]`)].filter((t) => t.offsetParent !== null).map((t) => t.getAttribute('data-tab')),
  scrollt_horizontaal: document.documentElement.scrollWidth > window.innerWidth + 1,
}), VOORVOEGSEL);
const kaarten = (page) => page.evaluate(() => [...document.querySelectorAll('#jlmLijst [data-conflict]')].map((k) => k.textContent));

const browser = await BROWSERS[cfg.browser].launch({ headless: true });
try {
  const context = await browser.newContext({ viewport: { width: cfg.breedte || 1440, height: 1000 }, locale: 'nl-NL' });
  if (cfg.layout) await context.addInitScript((l) => { try { localStorage.setItem('layout', l); } catch { /* geen opslag */ } }, cfg.layout);
  const page = await context.newPage();
  const paginafouten = [];
  page.on('pageerror', (f) => paginafouten.push(String(f.message).slice(0, 200)));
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
  const fouten_voor = [...paginafouten];
  if (QUALITY) { // ijkpunt: dezelfde navigatie naar een gewone pagina van de webclient; fouten die daar ook optreden zijn van de webclient zelf
    await page.goto(`${base}/web/#/mypreferencesmenu`, { waitUntil: 'domcontentloaded' });
    await page.waitForTimeout(3000);
  }
  const fouten_stock = [...paginafouten];
  await page.goto(`${base}/web/#/configurationpage?name=${cfg.pagina || 'JellyLeonMetadata'}`, { waitUntil: 'domcontentloaded' });
  const uit = { browser: cfg.browser, acties: [] };
  await klaarMet(page); // geen toestand binnen de tijd: dat is zelf de uitkomst
  uit.stand = await stand(page);
  uit.kaarten = QUALITY ? [] : await kaarten(page);
  kwaliteit: if (QUALITY) {
    uit.pagina_status = paginaStatus;
    uit.adres_na_laden = await page.evaluate(() => document.location.hash);
    uit.layout = await page.evaluate(() => localStorage.getItem('layout'));
    uit.start = { ...(await inhoud(page)), verzoeken: [...verzoeken] };
    uit.tabs = {};
    for (const naam of cfg.tabs || []) {
      verzoeken.length = 0;
      await page.locator(`#${VOORVOEGSEL}Tabs [data-tab="${naam}"]`).click({ timeout: 10000 });
      await klaarMet(page);
      uit.tabs[naam] = { stand: await stand(page), ...(await inhoud(page)), verzoeken: [...verzoeken] };
    }
    for (const actie of cfg.acties || []) {
      verzoeken.length = 0;
      await page.locator(`#${VOORVOEGSEL}Tabs [data-tab="${actie.tab}"]`).click({ timeout: 10000 });
      await klaarMet(page);
      if (actie.waarde !== undefined) await page.locator(`#${VOORVOEGSEL}Inhoud input`).first().fill(String(actie.waarde));
      for (const [id, waarde] of Object.entries(actie.keuzes || {})) await page.locator(`#${id}`).selectOption(waarde);
      // 'knoppen' klikt meerdere knoppen na elkaar zonder het tabblad te herladen (proefrun, dan bevestigen).
      for (const knop of actie.knoppen || [actie.knop]) {
        await page.locator(`#${VOORVOEGSEL}Inhoud button`).filter({ hasText: knop }).first().click({ timeout: 10000 });
        await page.waitForTimeout(1500);
      }
      await klaarMet(page);
      uit.acties.push({ ...actie, stand: await stand(page), tekst: (await inhoud(page)).tekst, verzoeken: [...verzoeken] });
    }
    uit.paginafouten = paginafouten;
    uit.paginafouten_voor = fouten_voor;
    uit.paginafouten_stock = fouten_stock.slice(fouten_voor.length);
    if (cfg.schermfoto) await page.screenshot({ path: cfg.schermfoto, fullPage: true });
    console.log(JSON.stringify(uit));
    break kwaliteit;
  }
  uit.pagina_status = paginaStatus;
  uit.adres_na_laden = await page.evaluate(() => document.location.hash);
  if (!QUALITY) for (const actie of cfg.acties || []) {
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
  if (!QUALITY) { uit.verzoeken = verzoeken; console.log(JSON.stringify(uit)); }
} finally {
  await browser.close();
}
